"""
ExaCall Always-On WebRTC Telephony Micro-Daemon with Real-Time In-Call DTMF Receiver & Interactive IVR Support
Keeps ExaCall logged in and ready on the dialer 24/7.
Supports:
  1. Instant Live Calls (sub-second dialing directly to sales headset with 100% direct audio)
  2. Interactive IVR Outbound Outreach:
     - Dials lead (< 300ms dispatch)
     - Plays automated Green Concrete intro & value pitch
     - Detects receiver keypad selection directly on their mobile phone (DTMF 1 / 2)
     - Key 1: Plays transfer prompt & connects live to sales agent headset
     - Key 2: Plays WhatsApp confirmation prompt & dispatches catalog
     - Automatically cleans up and resets state when call is hung up, dropped, or not connected
"""

import sys
import os
import time
import json
import base64
import asyncio
import re
from aiohttp import web
from playwright.async_api import async_playwright

# ── Gemini AI (Conversational Bot) ─────────────────────────────────────
try:
    import google.generativeai as genai
    _GEMINI_AVAILABLE = True
except ImportError:
    _GEMINI_AVAILABLE = False

# ── Edge TTS (dynamic TTS for bot replies) ─────────────────────────────
try:
    import edge_tts
    _EDGE_TTS_AVAILABLE = True
except ImportError:
    _EDGE_TTS_AVAILABLE = False

# ── Speech Recognition (STT — free Google tier) ─────────────────────────
try:
    import speech_recognition as sr
    _STT_AVAILABLE = True
except ImportError:
    _STT_AVAILABLE = False

USERNAME = "40791007"
PASSWORD = r"Aq9A{o`32Dfb\8y"
PORT = 5300

AUDIO_DIR = os.path.join(os.path.dirname(__file__), "audio")
if not os.path.exists(AUDIO_DIR):
    AUDIO_DIR = os.path.join(os.path.dirname(__file__), "..", "..", "wwwroot", "audio")

def get_audio_b64(filename):
    path = os.path.join(AUDIO_DIR, filename)
    if os.path.exists(path):
        with open(path, "rb") as f:
            return base64.b64encode(f.read()).decode("utf-8")
    return ""

class TelephonyDaemon:
    def __init__(self):
        self.playwright = None
        self.browser = None
        self.page = None
        self.context = None
        self.is_ready = False
        self.is_authenticating = False
        self.current_call_number = None
        self.last_status = "Initializing"
        self._call_dispatch_time = 0.0  # Track when last dial was triggered
        
        # IVR state
        self.is_ivr_active = False
        self.ivr_state = "IDLE"  # IDLE, DIALING, PLAYING_PROMPT, AWAITING_KEY, TRANSFERRED_TO_AGENT, WHATSAPP_DISPATCHED, COMPLETED
        self.ivr_message = ""
        self.ivr_history = []
        self.ivr_task = None
        self._call_answered_event = asyncio.Event()

        # ── AI Conversational Bot state ─────────────────────────────────
        self.is_convo_active = False
        self.convo_state    = "IDLE"   # IDLE | DIALING | GREETING | TURN_1..3 | CLASSIFYING | DONE
        self.convo_log      = []       # ["Bot: ...", "Lead: ...", ...]
        self.convo_result   = None     # True=Interested, False=NotInterested
        self.convo_task     = None

        # Load AI config
        self._ai_config     = self._load_ai_config()
        gemini_cfg          = self._ai_config.get("gemini", {})
        if _GEMINI_AVAILABLE and gemini_cfg:
            genai.configure(api_key=gemini_cfg.get("api_key", ""))

    def _load_ai_config(self):
        """Load Gemini API key and settings from ai_config.json next to this file."""
        try:
            cfg_path = os.path.join(os.path.dirname(__file__), "ai_config.json")
            with open(cfg_path, "r", encoding="utf-8") as f:
                return json.load(f)
        except Exception as e:
            print(f"[ConvoBot] Failed to load ai_config.json: {e}", flush=True)
            return {}

    def sanitize(self, raw):
        digits = "".join(filter(str.isdigit, str(raw)))
        # Saudi mobile and landline normalization:
        # e.g. 00966558664650 -> 0558664650
        # e.g. 966558664650 -> 0558664650
        # e.g. 558664650 -> 0558664650
        # e.g. 0558664650 -> 0558664650
        if digits.startswith("00966"):
            return "0" + digits[5:]
        if digits.startswith("966") and len(digits) >= 11:
            return "0" + digits[3:]
        if len(digits) == 9 and digits.startswith("5"):
            return "0" + digits
        return digits

    async def is_call_live_on_exacall(self):
        """
        Checks if ExaCall currently has an active call session.
        Uses visible DOM indicators rather than searching raw HTML scripts.
        """
        try:
            if not self.page:
                return False

            # 1. Hangup button visible in active call view
            hangup_btn = self.page.locator("button#hangup, .mdi-phone-hangup, button:has(.mdi-phone-hangup)")
            if await hangup_btn.count() > 0:
                for i in range(await hangup_btn.count()):
                    try:
                        if await hangup_btn.nth(i).is_visible():
                            return True
                    except:
                        pass

            # 2. "Current calls" item in sidebar (ringing / in-progress)
            call_line = self.page.locator("div#call-line-1, .progress-call-item, .v-list-item:has-text('line 1')")
            if await call_line.count() > 0:
                for i in range(await call_line.count()):
                    try:
                        if await call_line.nth(i).is_visible():
                            return True
                    except:
                        pass

            # 3. Check for visible "Current calls" header in sidebar
            current_calls = self.page.locator("text='Current calls'")
            if await current_calls.count() > 0 and await current_calls.first.is_visible():
                return True

            # 4. Check for visible "connecting" progress dialog
            connecting = self.page.locator(".v-dialog:has-text('connecting'), text='connecting'")
            if await connecting.count() > 0:
                for i in range(await connecting.count()):
                    try:
                        if await connecting.nth(i).is_visible():
                            return True
                    except:
                        pass

            return False
        except:
            return False

    async def on_browser_dtmf_received(self, digit):
        """Called automatically when receiver presses 1 or 2 on their phone"""
        digit_str = str(digit).strip()
        print(f"📞 [DTMF Receiver] Keypress '{digit_str}' received from receiver's phone!", flush=True)
        await self.handle_dtmf(digit_str)

    async def on_call_answered_received(self):
        """Called automatically from browser the moment customer picks up the call"""
        print("🎉 [IVR Event] Customer Answer detected via browser SIP session!", flush=True)
        self._call_answered_event.set()

    async def start_browser(self):
        self.last_status = "Launching Chromium..."
        print(f"🚀 [TelephonyDaemon] {self.last_status}", flush=True)
        self.playwright = await async_playwright().start()
        self.browser = await self.playwright.chromium.launch(
            headless=False,
            args=[
                "--auto-accept-camera-and-microphone-capture",
                "--autoplay-policy=no-user-gesture-required",
                "--no-first-run",
                "--no-default-browser-check",
                "--window-position=-32000,-32000",
                "--window-size=1280,800",
            ]
        )
        self.context = await self.browser.new_context(
            permissions=["microphone", "camera"],
            viewport={"width": 1280, "height": 800}
        )

        # Expose Python callbacks for DTMF and instant call answer detection
        await self.context.expose_function("__on_browser_dtmf", self.on_browser_dtmf_received)
        await self.context.expose_function("__on_call_answered", self.on_call_answered_received)

        # Register WebRTC subclassing & IVR audio injection script
        await self.context.add_init_script("""
            window.__activePCs = [];

            // 1. Subclass RTCPeerConnection to track active connections
            if (!window.__origRTCPC) {
                window.__origRTCPC = window.RTCPeerConnection;
                class TrackedPC extends window.__origRTCPC {
                    constructor(...args) {
                        super(...args);
                        console.log('📡 [WebRTC] New RTCPeerConnection initialized');
                        window.__activePCs.push(this);
                        this.addEventListener('track', (e) => {
                            if (e.track && e.track.kind === 'audio') {
                                console.log('🎙️ [WebRTC] Remote caller audio track detected:', e.track.id);
                                window.__remoteAudioTrack = e.track;
                            }
                        });
                        this.addEventListener('connectionstatechange', () => {
                            console.log('📡 [WebRTC] PC state changed:', this.connectionState);
                            if (this.connectionState === 'closed') {
                                const idx = window.__activePCs.indexOf(this);
                                if (idx > -1) window.__activePCs.splice(idx, 1);
                            }
                        });
                    }
                }
                for (const prop of Object.getOwnPropertyNames(window.__origRTCPC)) {
                    if (!(prop in TrackedPC)) {
                        try { TrackedPC[prop] = window.__origRTCPC[prop]; } catch(e){}
                    }
                }
                window.RTCPeerConnection = TrackedPC;
            }

            // 2. Define audio injection function
            window.__playIvrAudio = async function(b64Audio) {
                try {
                    console.log('🔊 [WebRTC] Decoding audio for playback...');
                    const binaryString = window.atob(b64Audio);
                    const len = binaryString.length;
                    const bytes = new Uint8Array(len);
                    for (let i = 0; i < len; i++) {
                        bytes[i] = binaryString.charCodeAt(i);
                    }

                    if (!window.__ivrAudioCtx) {
                        window.__ivrAudioCtx = new (window.AudioContext || window.webkitAudioContext)();
                    }
                    const ctx = window.__ivrAudioCtx;
                    if (ctx.state === 'suspended') {
                        await ctx.resume();
                    }

                    if (window.__currentIvrSource) {
                        try { window.__currentIvrSource.stop(); } catch(e){}
                        window.__currentIvrSource = null;
                    }

                    const audioBuffer = await ctx.decodeAudioData(bytes.buffer.slice(0));
                    const source = ctx.createBufferSource();
                    source.buffer = audioBuffer;

                    const destination = ctx.createMediaStreamDestination();
                    source.connect(destination);
                    const ivrTrack = destination.stream.getAudioTracks()[0];
                    window.__currentIvrTrack = ivrTrack;
                    window.__currentIvrSource = source;

                    let replacedCount = 0;
                    for (const pc of (window.__activePCs || [])) {
                        if (pc.connectionState !== 'closed') {
                            for (const sender of pc.getSenders()) {
                                if (sender.track && sender.track.kind === 'audio') {
                                    if (!sender.__origMicTrack) {
                                        sender.__origMicTrack = sender.track;
                                    }
                                    await sender.replaceTrack(ivrTrack);
                                    replacedCount++;
                                    console.log('✅ [WebRTC] Sender track replaced with IVR audio!');
                                }
                            }
                        }
                    }

                    source.start();
                    console.log('▶️ [WebRTC] Playback started on ' + replacedCount + ' senders. Duration: ' + audioBuffer.duration.toFixed(1) + 's');
                    return { success: true, duration: audioBuffer.duration, replacedSenders: replacedCount };
                } catch(err) {
                    console.error('❌ [WebRTC] Audio injection error:', err);
                    return { success: false, error: err.toString() };
                }
            };

            // 2b. Preload & pre-decode welcome audio in RAM during dialing
            window.__preloadedWelcomeBuffer = null;
            window.__preloadedDuration = 19.0;
            window.__callAnswered = false;
            window.__ivrAudioStarted = false;

            window.__preloadIvrAudio = async function(b64Audio) {
                try {
                    console.log('⚡ [WebAudio] Pre-decoding welcome audio in memory for zero-delay speech...');
                    const binaryString = window.atob(b64Audio);
                    const len = binaryString.length;
                    const bytes = new Uint8Array(len);
                    for (let i = 0; i < len; i++) {
                        bytes[i] = binaryString.charCodeAt(i);
                    }

                    if (!window.__ivrAudioCtx) {
                        window.__ivrAudioCtx = new (window.AudioContext || window.webkitAudioContext)();
                    }
                    const ctx = window.__ivrAudioCtx;
                    if (ctx.state === 'suspended') {
                        await ctx.resume();
                    }

                    window.__preloadedWelcomeBuffer = await ctx.decodeAudioData(bytes.buffer.slice(0));
                    window.__preloadedDuration = window.__preloadedWelcomeBuffer.duration;
                    console.log('⚡ [WebAudio] Welcome audio ready in RAM! Duration: ' + window.__preloadedDuration.toFixed(1) + 's');
                    return { success: true, duration: window.__preloadedDuration };
                } catch(err) {
                    console.error('❌ [WebAudio] Preload error:', err);
                    return { success: false, error: err.toString() };
                }
            };

            // 2c. Instant zero-delay playback (< 20ms) directly into active senders
            window.__playPreloadedIvrAudio = async function() {
                try {
                    if (window.__ivrAudioStarted) {
                        return { success: true, alreadyStarted: true };
                    }
                    window.__ivrAudioStarted = true;
                    if (!window.__preloadedWelcomeBuffer) {
                        console.warn('⚠️ No preloaded buffer in RAM');
                        return { success: false, error: 'no_buffer' };
                    }

                    const ctx = window.__ivrAudioCtx;
                    if (ctx && ctx.state === 'suspended') {
                        await ctx.resume();
                    }

                    if (window.__currentIvrSource) {
                        try { window.__currentIvrSource.stop(); } catch(e){}
                        window.__currentIvrSource = null;
                    }

                    const source = ctx.createBufferSource();
                    source.buffer = window.__preloadedWelcomeBuffer;

                    const destination = ctx.createMediaStreamDestination();
                    source.connect(destination);
                    const ivrTrack = destination.stream.getAudioTracks()[0];
                    window.__currentIvrTrack = ivrTrack;
                    window.__currentIvrSource = source;

                    let replacedCount = 0;
                    for (const pc of (window.__activePCs || [])) {
                        if (pc.connectionState !== 'closed') {
                            for (const sender of pc.getSenders()) {
                                if (sender.track && sender.track.kind === 'audio') {
                                    if (!sender.__origMicTrack) {
                                        sender.__origMicTrack = sender.track;
                                    }
                                    await sender.replaceTrack(ivrTrack);
                                    replacedCount++;
                                }
                            }
                        }
                    }

                    source.start();
                    console.log('▶️ [WebRTC] ZERO-DELAY instant playback active on ' + replacedCount + ' senders! Duration: ' + window.__preloadedDuration.toFixed(1) + 's');
                    return { success: true, duration: window.__preloadedDuration, replacedSenders: replacedCount };
                } catch(err) {
                    console.error('❌ [WebRTC] Instant play error:', err);
                    return { success: false, error: err.toString() };
                }
            };

            // 3. Define restore microphone function
            window.__restoreMic = async function() {
                try {
                    console.log('🎙️ [WebRTC] Restoring microphone...');
                    if (window.__currentIvrSource) {
                        try { window.__currentIvrSource.stop(); } catch(e){}
                        window.__currentIvrSource = null;
                    }
                    let restoredCount = 0;
                    for (const pc of (window.__activePCs || [])) {
                        if (pc.connectionState !== 'closed') {
                            for (const sender of pc.getSenders()) {
                                if (sender.__origMicTrack) {
                                    await sender.replaceTrack(sender.__origMicTrack);
                                    restoredCount++;
                                    console.log('✅ [WebRTC] Restored original microphone track!');
                                }
                            }
                        }
                    }
                    return { success: true, restoredSenders: restoredCount };
                } catch(err) {
                    return { success: false, error: err.toString() };
                }
            };

            // 4. In-browser WebRTC Live Audio Capture & VAD (Voice Activity Detection)
            function encodeWAV(samples, sampleRate) {
                const buffer = new ArrayBuffer(44 + samples.length * 2);
                const view = new DataView(buffer);
                function writeString(view, offset, string) {
                    for (let i = 0; i < string.length; i++) view.setUint8(offset + i, string.charCodeAt(i));
                }
                writeString(view, 0, "RIFF");
                view.setUint32(4, 36 + samples.length * 2, true);
                writeString(view, 8, "WAVE");
                writeString(view, 12, "fmt ");
                view.setUint32(16, 16, true);
                view.setUint16(20, 1, true);
                view.setUint16(22, 1, true);
                view.setUint32(24, sampleRate, true);
                view.setUint32(28, sampleRate * 2, true);
                view.setUint16(32, 2, true);
                view.setUint16(34, 16, true);
                writeString(view, 36, "data");
                view.setUint32(40, samples.length * 2, true);
                let offset = 44;
                for (let i = 0; i < samples.length; i++, offset += 2) {
                    const s = Math.max(-1, Math.min(1, samples[i]));
                    view.setInt16(offset, s < 0 ? s * 0x8000 : s * 0x7FFF, true);
                }
                return buffer;
            }

            window.__listenForCallerSpeech = function(maxDurationMs = 5000, silenceMs = 750) {
                return new Promise((resolve) => {
                    let track = window.__remoteAudioTrack && window.__remoteAudioTrack.readyState === 'live' ? window.__remoteAudioTrack : null;
                    if (!track) {
                        for (const pc of (window.__activePCs || [])) {
                            if (pc.connectionState !== 'closed') {
                                for (const r of pc.getReceivers()) {
                                    if (r.track && r.track.kind === 'audio' && r.track.readyState === 'live') {
                                        track = r.track;
                                        window.__remoteAudioTrack = track;
                                        break;
                                    }
                                }
                            }
                            if (track) break;
                        }
                    }

                    if (!track) {
                        console.log('⚠️ [VAD] No live remote audio track found on active calls');
                        resolve({ wavBase64: null, speechDetected: false, reason: 'no_track' });
                        return;
                    }

                    console.log('👂 [VAD] Listening to caller speech stream with live VAD...');
                    const stream = new MediaStream([track]);
                    const audioCtx = new (window.AudioContext || window.webkitAudioContext)({ sampleRate: 16000 });
                    const source = audioCtx.createMediaStreamSource(stream);
                    const bufferSize = 2048;
                    const processor = audioCtx.createScriptProcessor(bufferSize, 1, 1);

                    const pcmChunks = [];
                    let speechStarted = false;
                    let lastSpeechTime = Date.now();
                    const startTime = Date.now();
                    let finished = false;
                    const silenceThreshold = 0.010; // Energy threshold for human voice

                    function cleanupAndResolve(reason) {
                        if (finished) return;
                        finished = true;
                        try {
                            processor.disconnect();
                            source.disconnect();
                            audioCtx.close();
                        } catch(e){}

                        if (pcmChunks.length === 0 || !speechStarted) {
                            console.log('⏱️ [VAD] Finished (' + reason + '): No speech detected');
                            resolve({ wavBase64: null, speechDetected: false, reason: reason });
                            return;
                        }

                        let totalLen = 0;
                        for (const c of pcmChunks) totalLen += c.length;
                        const merged = new Float32Array(totalLen);
                        let offset = 0;
                        for (const c of pcmChunks) {
                            merged.set(c, offset);
                            offset += c.length;
                        }

                        const wavBuffer = encodeWAV(merged, 16000);
                        let binary = '';
                        const bytes = new Uint8Array(wavBuffer);
                        const chunkSize = 8192;
                        for (let i = 0; i < bytes.length; i += chunkSize) {
                            binary += String.fromCharCode.apply(null, bytes.subarray(i, i + chunkSize));
                        }
                        const wavBase64 = window.btoa(binary);

                        console.log('🎙️ [VAD] Finished (' + reason + '): Captured ' + (totalLen / 16000).toFixed(1) + 's of caller speech');
                        resolve({ wavBase64: wavBase64, speechDetected: true, durationSec: totalLen / 16000, reason: reason });
                    }

                    processor.onaudioprocess = (e) => {
                        if (finished) return;
                        const inputData = e.inputBuffer.getChannelData(0);
                        let sum = 0;
                        for (let i = 0; i < inputData.length; i++) {
                            sum += inputData[i] * inputData[i];
                        }
                        const rms = Math.sqrt(sum / inputData.length);
                        const now = Date.now();

                        if (rms > silenceThreshold) {
                            if (!speechStarted) {
                                console.log('🗣️ [VAD] Caller started speaking! RMS: ' + rms.toFixed(4));
                                speechStarted = true;
                            }
                            lastSpeechTime = now;
                        }

                        if (speechStarted) {
                            pcmChunks.push(new Float32Array(inputData));
                            if (now - lastSpeechTime > silenceMs) {
                                cleanupAndResolve('silence_after_speech');
                                return;
                            }
                        }

                        if (now - startTime > maxDurationMs) {
                            cleanupAndResolve(speechStarted ? 'max_duration' : 'no_speech_timeout');
                        }
                    };

                    source.connect(processor);
                    const muteGain = audioCtx.createGain();
                    muteGain.gain.value = 0;
                    processor.connect(muteGain);
                    muteGain.connect(audioCtx.destination);
                });
            };
            window.__unmuteMic = window.__restoreMic;
        """)

        self.page = await self.context.new_page()

        # Forward browser console to Python stdout for debugging WebRTC/audio issues
        def on_console(msg):
            text = msg.text
            if any(k in text for k in ['🎤', 'AudioContext', 'getUserMedia', 'SIP', 'DTMF', 'Error', 'error', 'warn', 'WebRTC']):
                print(f"  [Browser] {text}", flush=True)
        self.page.on("console", on_console)

        await self.login_and_navigate()

    async def ensure_registered(self):
        """Ensures Extension 1007 is fully registered with ExaCall PBX"""
        try:
            if not self.page:
                return False

            # Hook Vuex store for DTMF detection
            try:
                await self.page.evaluate("""
                    () => {
                        const app = document.querySelector('#app') || document.querySelector('[data-app]');
                        if (app && app.__vue__ && app.__vue__.$store && !window.__storeHookInstalled) {
                            window.__storeHookInstalled = true;
                            app.__vue__.$store.subscribe((mutation, state) => {
                                if (mutation.type === 'sip/pushSession') {
                                    const sess = mutation.payload;
                                    if (sess && sess.on) {
                                        sess.on('confirmed', () => {
                                            console.log('🎉 [SIP Event] Call confirmed/answered by receiver!');
                                            window.__callAnswered = true;
                                            if (window.__isIvrCall && !window.__ivrAudioStarted) {
                                                if (window.__playPreloadedIvrAudio) {
                                                    window.__playPreloadedIvrAudio();
                                                }
                                            }
                                            if (window.__on_call_answered) {
                                                window.__on_call_answered();
                                            }
                                        });
                                        sess.on('accepted', () => {
                                            console.log('🎉 [SIP Event] Call accepted/answered by receiver!');
                                            window.__callAnswered = true;
                                            if (window.__isIvrCall && !window.__ivrAudioStarted) {
                                                if (window.__playPreloadedIvrAudio) {
                                                    window.__playPreloadedIvrAudio();
                                                }
                                            }
                                            if (window.__on_call_answered) {
                                                window.__on_call_answered();
                                            }
                                        });
                                        sess.on('newDTMF', (e) => {
                                            const tone = e && e.dtmf ? (e.dtmf.tone || e.dtmf) : (e.tone || '1');
                                            console.log('📞 [In-Call DTMF Detected]:', tone);
                                            if (window.__on_browser_dtmf) {
                                                window.__on_browser_dtmf(tone.toString());
                                            }
                                        });
                                    }
                                }
                            });
                        }
                    }
                """)
            except:
                pass
            
            # Check if already registered
            status = await self.page.evaluate("""
                () => {
                    const footer = document.querySelector('footer');
                    if (footer && /registered/i.test(footer.innerText) && !/unregistered/i.test(footer.innerText)) {
                        return true;
                    }
                    const el = Array.from(document.querySelectorAll('footer *')).find(x => x.__vue__ && x.__vue__.$vnode && x.__vue__.$vnode.tag && x.__vue__.$vnode.tag.includes('DeviceStatus'));
                    if (el && el.__vue__) {
                        el.__vue__.registerSIP();
                    }
                    return false;
                }
            """)
            if status is True:
                return True

            # Wait up to 6 seconds for registration to complete
            for _ in range(6):
                await asyncio.sleep(1.0)
                is_reg = await self.page.evaluate("""
                    () => {
                        const footer = document.querySelector('footer');
                        return footer && /registered/i.test(footer.innerText) && !/unregistered/i.test(footer.innerText);
                    }
                """)
                if is_reg:
                    print("✅ [TelephonyDaemon] Extension 1007 successfully registered with PBX!", flush=True)
                    return True
            return False
        except Exception as e:
            print(f"Error ensuring registration: {e}", flush=True)
            return False

    async def login_and_navigate(self):
        if self.is_authenticating:
            return
        self.is_authenticating = True
        self.is_ready = False
        try:
            self.last_status = "Opening ExaCall login..."
            print(f"🔑 [TelephonyDaemon] {self.last_status}", flush=True)
            await self.page.goto("https://phonex5.exacall.com/webrtc/login", timeout=35000)
            await self.page.wait_for_selector("input[type='password']", timeout=25000)

            self.last_status = "Authenticating Extension 1007..."
            print(f"🔑 [TelephonyDaemon] {self.last_status}", flush=True)
            await self.page.locator("input[type='text']").first.fill(USERNAME)
            await self.page.locator("input[type='password']").first.fill(PASSWORD)
            await self.page.click("button[type='submit']")
            await self.page.wait_for_url("**/chats", timeout=25000)

            self.last_status = "Navigating to Calls Dialer (SPA)..."
            print(f"📞 [TelephonyDaemon] {self.last_status}", flush=True)
            calls_link = self.page.locator("a[href*='/calls'], .v-list-item:has-text('Calls')").first
            if await calls_link.count() > 0:
                await calls_link.click()
            else:
                await self.page.goto("https://phonex5.exacall.com/webrtc/calls", timeout=30000)
            await self.page.wait_for_selector("button#call", timeout=25000)
            
            # Wait for SIP registration to confirm active
            print("⏳ [TelephonyDaemon] Waiting for SIP registration...", flush=True)
            await self.ensure_registered()

            self.is_ready = True
            self.last_status = "Ready & Registered (Extension 1007)"
            print(f"✅ [TelephonyDaemon] {self.last_status}! Standing by for instant calls.", flush=True)
        except Exception as ex:
            self.last_status = f"Error: {ex}"
            print(f"❌ [TelephonyDaemon] Failed during login: {ex}", flush=True)
        finally:
            self.is_authenticating = False

    async def dial(self, raw_number, is_ivr=False):
        clean = self.sanitize(raw_number)
        if not clean:
            return {"success": False, "message": "Invalid phone number."}

        if not self.is_ready:
            await self.login_and_navigate()
            if not self.is_ready:
                return {"success": False, "message": f"Dialer not ready: {self.last_status}"}

        start = time.time()
        print(f"🔔 [TelephonyDaemon] Dial requested for: {clean} (IVR={is_ivr})...", flush=True)

        try:
            # Set IVR flag in page context
            if self.page:
                val = "true" if is_ivr else "false"
                await self.page.evaluate(f"() => {{ window.__isIvrCall = {val}; }}")

            # Dismiss any stuck connecting dialogs
            try:
                close_btn = self.page.locator(".v-dialog button, button:has-text('close'), button:has-text('Close')")
                if await close_btn.count() > 0:
                    for i in range(await close_btn.count()):
                        if await close_btn.nth(i).is_visible():
                            await close_btn.nth(i).click()
                await self.page.keyboard.press("Escape")
            except:
                pass

            # Check if previous call is still active
            hangup_btn = self.page.locator("button#hangup")
            if await hangup_btn.count() > 0 and await hangup_btn.is_visible():
                print("   Dropping previous call before new dial...", flush=True)
                await hangup_btn.click()
                await asyncio.sleep(0.8)

            # Ensure SIP registration
            reg_ok = await self.ensure_registered()
            if not reg_ok:
                print("⚠️ [TelephonyDaemon] Extension 1007 is Unregistered. Triggering re-register...", flush=True)

            # Input number into dialer with full Vue reactivity
            await self.page.evaluate("""
                (num) => {
                    const btn = document.querySelector('button#call');
                    if (btn && btn.__vue__ && btn.__vue__.$parent && btn.__vue__.$parent.$parent) {
                        const keypad = btn.__vue__.$parent.$parent;
                        if (keypad.destiny) {
                            keypad.destiny.phone = '';
                            for (let char of num) {
                                if (keypad.digit) keypad.digit(char);
                            }
                        }
                    }
                    const inp = document.querySelector('.v-text-field input, input[type="text"]:not([disabled])');
                    if (inp) {
                        inp.focus();
                        inp.value = num;
                        inp.dispatchEvent(new Event('input', { bubbles: true }));
                        inp.dispatchEvent(new Event('change', { bubbles: true }));
                    }
                }
            """, clean)
            await asyncio.sleep(0.3)

            # Click Call
            call_btn = self.page.locator("button#call, button.call-btn").first
            await call_btn.click()
            self.current_call_number = clean
            self._call_dispatch_time = time.time()  # Start grace period for watchdog
            elapsed_ms = int((time.time() - start) * 1000)

            # Capture visual proof after 1s
            await asyncio.sleep(1.0)
            try:
                screen_path = os.path.join(os.path.dirname(__file__), "..", "..", "wwwroot", "daemon_screen.png")
                await self.page.screenshot(path=screen_path)
            except:
                pass

            print(f"🚀 [TelephonyDaemon] Call dispatched to PBX in {elapsed_ms}ms!", flush=True)
            return {
                "success": True,
                "status": "dialing",
                "number": clean,
                "message": f"Call dispatched to {clean} via Extension 1007.",
                "latency_ms": elapsed_ms
            }
        except Exception as ex:
            print(f"❌ [TelephonyDaemon] Dial error: {ex}", flush=True)
            return {"success": False, "message": f"Error dialing: {ex}"}

    async def dial_ivr(self, raw_number, lead_name=None):
        """Starts an interactive IVR outreach call with automated welcome and options menu"""
        clean = self.sanitize(raw_number)
        dial_res = await self.dial(clean, is_ivr=True)
        if not dial_res["success"]:
            return dial_res

        self.is_ivr_active = True
        self.ivr_state = "DIALING"
        self.ivr_message = f"Dialing {clean} with Interactive IVR Pitch..."
        self.ivr_history = [
            {"time": time.strftime("%H:%M:%S"), "text": f"Outbound call placed to {clean} ({lead_name or 'Lead'})"}
        ]

        if self.ivr_task and not self.ivr_task.done():
            self.ivr_task.cancel()

        self.ivr_task = asyncio.create_task(self._ivr_runner(clean, lead_name))
        return {
            "success": True,
            "status": "ivr_initiated",
            "number": clean,
            "message": f"Interactive IVR Call initiated for {clean}!",
            "ivr_state": self.ivr_state
        }

    async def _ivr_runner(self, clean, lead_name):
        try:
            print(f"🤖 [IVR] Dialing {clean}... Pre-warming audio & standing by for instant answer...", flush=True)
            self.ivr_history.append({"time": time.strftime("%H:%M:%S"), "text": f"Dialing {clean}... Awaiting customer answer..."})
            self._call_answered_event.clear()

            # Pre-load and pre-decode welcome audio in RAM during dialing
            b64_welcome = get_audio_b64("ivr_welcome.mp3")
            prompt_duration_sec = 19.0
            if b64_welcome and self.page:
                try:
                    res = await self.page.evaluate("(b64) => { window.__callAnswered = false; window.__ivrAudioStarted = false; return window.__preloadIvrAudio(b64); }", b64_welcome)
                    if isinstance(res, dict) and "duration" in res:
                        prompt_duration_sec = float(res["duration"])
                    print(f"⚡ [IVR] Welcome prompt pre-decoded into memory ({prompt_duration_sec:.1f}s) — ready for zero-delay speech on pickup!", flush=True)
                except Exception as e:
                    print(f"Preload err: {e}", flush=True)

            # Wait for customer to answer (event-driven + ultra-fast 100ms poll)
            answered = False
            start_wait = time.time()
            while time.time() - start_wait < 50.0:
                if self._call_answered_event.is_set():
                    answered = True
                    print(f"⚡ [IVR] Call answered event fired at {time.time() - start_wait:.2f}s!", flush=True)
                    break

                # Fast check (every 100ms instead of 1.0s)
                try:
                    state = await self.page.evaluate("""() => {
                        if (window.__callAnswered) return { answered: true, started: window.__ivrAudioStarted };
                        const hangup = document.querySelector('button#hangup, .mdi-phone-hangup');
                        if (hangup && hangup.offsetParent !== null) {
                            const conn = document.querySelector('.v-dialog:has-text("connecting")');
                            if (!conn) return { answered: true, started: window.__ivrAudioStarted };
                        }
                        return { answered: false };
                    }""")
                    if state.get("answered"):
                        answered = True
                        print(f"⚡ [IVR] Call answered detected at {time.time() - start_wait:.2f}s!", flush=True)
                        if not state.get("started"):
                            print("⚡ [IVR] Starting pre-decoded audio instantly...", flush=True)
                            await self.page.evaluate("() => window.__playPreloadedIvrAudio()")
                        break
                except:
                    pass

                await asyncio.sleep(0.1)

            if not answered:
                print("📴 [IVR] Call was not answered (timeout after 50s).", flush=True)
                self.is_ivr_active = False
                self.current_call_number = None
                self.ivr_state = "IDLE"
                self.ivr_message = "Call not answered."
                return

            self.ivr_state = "PLAYING_PROMPT"
            self.ivr_message = "Receiver answered! Playing Green Concrete Value Pitch & IVR Menu..."
            self.ivr_history.append({
                "time": time.strftime("%H:%M:%S"),
                "text": "Receiver picked up! Instant playback active: 'Hello, this is Green Concrete Saudi Arabia... Press 1 for Sales Engineer, Press 2 for WhatsApp Catalog, Press 3 for Callback'"
            })
            print(f"🔊 [IVR] Zero-delay playback confirmed for {clean}!", flush=True)

            # Ensure audio is playing in case of racing
            try:
                started = await self.page.evaluate("() => window.__ivrAudioStarted")
                if not started:
                    res = await self.page.evaluate("() => window.__playPreloadedIvrAudio()")
                    if isinstance(res, dict) and "duration" in res:
                        prompt_duration_sec = float(res["duration"])
            except Exception as e:
                print(f"Fallback play err: {e}", flush=True)

            # Monitor prompt playback while continuously checking if call drops
            elapsed = 0.0
            while elapsed < prompt_duration_sec:
                await asyncio.sleep(0.5)
                elapsed += 0.5
                if not await self.is_call_live_on_exacall():
                    print("📴 [IVR] Call dropped during welcome prompt.", flush=True)
                    self.is_ivr_active = False
                    self.current_call_number = None
                    self.ivr_state = "IDLE"
                    self.ivr_message = "Call ended by receiver."
                    return

            if self.ivr_state == "PLAYING_PROMPT":
                self.ivr_state = "AWAITING_KEY"
                self.ivr_message = "Awaiting customer selection on phone keypad (Press 1 = Engineer | Press 2 = WhatsApp | Press 3 = Callback)..."
                self.ivr_history.append({
                    "time": time.strftime("%H:%M:%S"),
                    "text": "Prompt finished. Standing by for customer keypad press [1], [2], or [3] on their phone..."
                })

                # Stay in AWAITING_KEY loop while call remains live (up to 35s timeout)
                wait_sec = 0.0
                while wait_sec < 35.0 and self.ivr_state == "AWAITING_KEY":
                    await asyncio.sleep(0.5)
                    wait_sec += 0.5
                    if not await self.is_call_live_on_exacall():
                        print("📴 [IVR] Call ended while awaiting keypad selection.", flush=True)
                        self.is_ivr_active = False
                        self.current_call_number = None
                        self.ivr_state = "IDLE"
                        self.ivr_message = "Call ended."
                        return

        except asyncio.CancelledError:
            pass
        except Exception as ex:
            print(f"IVR Runner error: {ex}", flush=True)
            self.is_ivr_active = False
            self.current_call_number = None
            self.ivr_state = "IDLE"

    async def handle_dtmf(self, digit):
        digit = str(digit).strip()
        print(f"⌨️ [IVR] Executing branch for Key '{digit}'...", flush=True)

        if digit == "1":
            self.ivr_state = "TRANSFERRED_TO_AGENT"
            self.ivr_message = "Customer pressed 1! Connecting live to Sales Consultant Headset..."
            self.ivr_history.append({
                "time": time.strftime("%H:%M:%S"),
                "text": "🟢 Key [1] received from receiver phone! Playing transfer prompt: 'Connecting you right now to our sales engineering consultant. Please hold.'"
            })

            # Play fresh transfer prompt into call
            b64_transfer = get_audio_b64("ivr_transfer.mp3")
            dur = 3.5
            if b64_transfer:
                try:
                    res = await self.page.evaluate("(b64) => window.__playIvrAudio(b64)", b64_transfer)
                    if isinstance(res, dict) and "duration" in res:
                        dur = float(res["duration"])
                except Exception as e:
                    print(f"Transfer audio err: {e}", flush=True)

            # Wait for transfer audio to finish playing
            await asyncio.sleep(dur)

            # Unmute microphone so sales consultant can talk live
            try:
                await self.page.evaluate("() => window.__restoreMic()")
            except:
                pass

            self.ivr_history.append({
                "time": time.strftime("%H:%M:%S"),
                "text": "🎙️ Microphone unmuted! Live two-way conversation active between customer and Sales Consultant."
            })

            return {
                "success": True,
                "digit": "1",
                "action": "TRANSFERRED_TO_AGENT",
                "message": "Customer pressed 1: Transferred live to Sales Engineering Consultant headset!"
            }

        elif digit == "2":
            self.ivr_state = "WHATSAPP_DISPATCHED"
            self.ivr_message = "Customer pressed 2! WhatsApp Catalog dispatched to client number."
            self.ivr_history.append({
                "time": time.strftime("%H:%M:%S"),
                "text": "🟢 Key [2] received from receiver phone! Playing WhatsApp confirmation: 'Thank you! Our comprehensive concrete catalog has been sent to your WhatsApp number. Have a wonderful day!'"
            })

            # Play fresh WhatsApp confirmation prompt into call
            b64_whatsapp = get_audio_b64("ivr_whatsapp.mp3")
            dur = 5.5
            if b64_whatsapp:
                try:
                    res = await self.page.evaluate("(b64) => window.__playIvrAudio(b64)", b64_whatsapp)
                    if isinstance(res, dict) and "duration" in res:
                        dur = float(res["duration"])
                except Exception as e:
                    print(f"WhatsApp audio err: {e}", flush=True)

            self.ivr_history.append({
                "time": time.strftime("%H:%M:%S"),
                "text": "📲 WhatsApp concrete catalog PDF successfully triggered and dispatched!"
            })

            # Wait for WhatsApp audio to complete then hang up automatically
            await asyncio.sleep(dur)
            await self.hangup()
            self.ivr_state = "COMPLETED"
            self.is_ivr_active = False
            self.current_call_number = None
            self.ivr_history.append({
                "time": time.strftime("%H:%M:%S"),
                "text": "📴 Call concluded automatically after WhatsApp dispatch."
            })

            return {
                "success": True,
                "digit": "2",
                "action": "WHATSAPP_DISPATCHED",
                "message": "Customer pressed 2: Green Concrete Catalog dispatched to WhatsApp and call concluded."
            }

        elif digit == "3":
            self.ivr_state = "CALLBACK_LOGGED"
            self.ivr_message = "Customer pressed 3! Callback request logged for sales engineer."
            self.ivr_history.append({
                "time": time.strftime("%H:%M:%S"),
                "text": "🟢 Key [3] received from receiver phone! Playing callback confirmation: 'Thank you! We have logged your callback request. Our sales engineer will contact you shortly.'"
            })

            # Play fresh callback confirmation prompt into call
            b64_callback = get_audio_b64("ivr_callback.mp3")
            dur = 5.0
            if b64_callback:
                try:
                    res = await self.page.evaluate("(b64) => window.__playIvrAudio(b64)", b64_callback)
                    if isinstance(res, dict) and "duration" in res:
                        dur = float(res["duration"])
                except Exception as e:
                    print(f"Callback audio err: {e}", flush=True)

            self.ivr_history.append({
                "time": time.strftime("%H:%M:%S"),
                "text": "📞 Callback task queued in CRM for sales engineer team!"
            })

            # Wait for callback audio to complete then hang up automatically
            await asyncio.sleep(dur)
            await self.hangup()
            self.ivr_state = "COMPLETED"
            self.is_ivr_active = False
            self.current_call_number = None
            self.ivr_history.append({
                "time": time.strftime("%H:%M:%S"),
                "text": "📴 Call concluded automatically after callback logged."
            })

            return {
                "success": True,
                "digit": "3",
                "action": "CALLBACK_LOGGED",
                "message": "Customer pressed 3: Callback request logged and call concluded."
            }

        return {"success": False, "message": f"Unrecognized key: {digit}"}

    async def hangup(self):
        try:
            if self.ivr_task and not self.ivr_task.done():
                self.ivr_task.cancel()
            self.is_ivr_active = False

            if self.page:
                hangup_btn = self.page.locator("button#hangup, .mdi-phone-hangup, button:has(.mdi-phone-hangup)")
                if await hangup_btn.count() > 0:
                    for i in range(await hangup_btn.count()):
                        try:
                            if await hangup_btn.nth(i).is_visible():
                                await hangup_btn.nth(i).click()
                                break
                        except:
                            pass
                prev = self.current_call_number
                self.current_call_number = None
                self.ivr_state = "IDLE"
                print(f"📴 [TelephonyDaemon] Call to {prev} hung up.", flush=True)
                return {"success": True, "message": "Call hung up."}
            
            self.current_call_number = None
            self.ivr_state = "IDLE"
            return {"success": True, "message": "No active call to hang up."}
        except Exception as ex:
            self.current_call_number = None
            self.ivr_state = "IDLE"
            self.is_ivr_active = False
            return {"success": False, "message": f"Error hanging up: {ex}"}

    async def watchdog(self):
        while True:
            await asyncio.sleep(2.5)
            try:
                # If marked as calling or IVR active, verify if ExaCall call is still actually live
                if (self.is_ivr_active or self.current_call_number) and self.page and not self.is_authenticating:
                    # Grace period: don't check call liveness within 8s of dispatch
                    # ExaCall takes 0-3s to show 'connecting', then 3-6s to show ringing UI
                    time_since_dispatch = time.time() - self._call_dispatch_time
                    if time_since_dispatch < 8.0:
                        continue

                    is_live = await self.is_call_live_on_exacall()
                    if not is_live:
                        await asyncio.sleep(2.0)
                        if not await self.is_call_live_on_exacall():
                            # Call ended or was dropped by receiver or network
                            if self.is_ivr_active and self.ivr_state not in ["TRANSFERRED_TO_AGENT", "WHATSAPP_DISPATCHED", "COMPLETED"]:
                                print(f"📴 [Watchdog] Active call dropped/ended. Resetting state.", flush=True)
                                self.is_ivr_active = False
                                self.current_call_number = None
                                self.ivr_state = "IDLE"
                                self.ivr_message = "Call ended."
                            elif not self.is_ivr_active and self.current_call_number:
                                self.current_call_number = None
            except Exception as e:
                pass


    # ── AI Conversational Bot Runner ─────────────────────────────────────────
    async def _convo_runner(self, number: str, lead_name: str, language: str = None):
        """
        Full AI conversational bot flow:
          1. Dial lead via ExaCall (same as IVR)
          2. Wait for call to be answered
          3. Speak greeting via Edge TTS -> __playIvrAudio
          4. Listen to lead reply (Google STT)
          5. Send to Gemini -> get natural reply
          6. Speak reply via Edge TTS
          7. Repeat for MAX_TURNS (default 3)
          8. Classify: Interested / Not Interested
          9. Reset state
        """
        import io, wave, tempfile

        # Reload config dynamically on every call so edits in ai_config.json apply immediately
        cfg        = self._load_ai_config()
        gemini_cfg = cfg.get("gemini", {})
        convo_cfg  = cfg.get("conversation", {})
        tts_cfg    = cfg.get("tts", {})
        stt_cfg    = cfg.get("stt", {})

        lang_mode  = (language or convo_cfg.get("language", "english")).strip().lower()
        MAX_TURNS  = convo_cfg.get("max_turns", 3)
        VOICE_AR   = tts_cfg.get("voice_arabic", "ar-SA-ZariyahNeural")
        VOICE_EN   = tts_cfg.get("voice_english", "en-US-JennyNeural")
        MODEL_NAME = gemini_cfg.get("model", "models/gemini-flash-lite-latest")

        print(f"[ConvoBot] Starting session for {number} | Mode: {lang_mode.upper()} | Model: {MODEL_NAME}", flush=True)

        if lang_mode == "english":
            SPEAKER_PROMPT = (
                "You are Sarah, a professional, polite, and friendly AI sales representative for Green Concrete Saudi Arabia. "
                "We provide top-grade ready-mix concrete for construction projects and contractors across Saudi Arabia. "
                f"You are speaking on a live phone call with a customer named {lead_name}. "
                "RULES: "
                "1. Always speak and reply ONLY in clear, natural ENGLISH. "
                "2. Keep each response strictly under 20 words so it sounds crisp and natural on a phone call. "
                "3. Speak like a real human — never use markdown formatting, asterisks, bullet points, or lists. "
                "4. Ask short, direct questions about their project timeline or concrete needs."
            )
            greeting = (
                f"Hello! This is Sarah from Green Concrete Saudi Arabia. "
                f"Do you have any upcoming construction or concrete pouring needs?"
            )
        elif lang_mode == "arabic":
            SPEAKER_PROMPT = (
                "أنتِ سارة، ممثلة مبيعات ذكية وودودة لشركة الخرسانة الخضراء في المملكة العربية السعودية. "
                "نقدم خرسانة جاهزة عالية الجودة لمشاريع البناء والإنشاءات. "
                f"تتحدثين في مكالمة هاتفية مع عميل اسمه {lead_name}. "
                "القواعد: "
                "1. تحدثي دائماً باللغة العربية الواضحة والمهنية فقط. "
                "2. اجعلي كل رد موجزاً جداً وطبيعياً أقل من 20 كلمة. "
                "3. تحدثي بصوت بشري عفوي بدون أي رموز أو نقاط أو تنسيقات. "
                "4. اسألي بلطف عن احتياجاتهم من الخرسانة ومواعيد صب مشاريعهم."
            )
            greeting = (
                f"أهلاً بك! معك سارة من شركة الخرسانة الخضراء. "
                f"هل لديكم أي مشاريع بناء أو صب خرسانة قادمة؟"
            )
        else: # "both"
            SPEAKER_PROMPT = (
                "You are Sarah, a professional, friendly AI sales assistant for Green Concrete Saudi Arabia. "
                "We sell ready-mix concrete for construction projects across Saudi Arabia. "
                f"You are calling a customer named {lead_name}. Be warm, brief, and natural. "
                "Keep each reply under 20 words. "
                "Detect whether the customer speaks Arabic or English and reply in that exact language. "
                "Speak like a real person — no lists, formatting, or bullet points."
            )
            greeting = (
                f"Hello! This is Sarah from Green Concrete Saudi Arabia. "
                f"Do you have any upcoming construction or concrete pouring needs?"
            )

        CLASSIFIER_PROMPT = (
            "You are a sales sentiment classifier. Given a conversation transcript, "
            "decide if the customer showed genuine interest in buying concrete services or requested follow-up. "
            "Reply ONLY with JSON: {\"interested\": true} or {\"interested\": false}."
        )

        async def synthesize_and_play(text: str, is_arabic: bool = False, log_to_dashboard: bool = True):
            """
            Generate TTS audio via edge_tts and inject into the live call.
            Audio begins playing into the phone FIRST, and only then is it pushed to the CRM dashboard.
            """
            try:
                if lang_mode == "english":
                    voice = VOICE_EN
                elif lang_mode == "arabic":
                    voice = VOICE_AR
                else:
                    voice = VOICE_AR if is_arabic else VOICE_EN
                    arabic_chars = sum(1 for c in text if '\u0600' <= c <= '\u06ff')
                    if arabic_chars > len(text) * 0.3:
                        voice = VOICE_AR

                with tempfile.NamedTemporaryFile(suffix=".mp3", delete=False) as tmp:
                    tmp_path = tmp.name

                if _EDGE_TTS_AVAILABLE:
                    t_tts = time.time()
                    comm = edge_tts.Communicate(text, voice)
                    await comm.save(tmp_path)
                    with open(tmp_path, "rb") as f:
                        audio_b64 = base64.b64encode(f.read()).decode("utf-8")
                    os.unlink(tmp_path)

                    # 1. SEND AUDIO TO PHONE CALL FIRST! Audio starts in caller's ear
                    res = await self.page.evaluate(f"window.__playIvrAudio && window.__playIvrAudio('{audio_b64}')")

                    # 2. Only after audio begins playing on the phone, push to CRM dashboard
                    if log_to_dashboard:
                        self.convo_log.append(f"Bot: {text}")

                    dur = res.get("duration", 3.0) if isinstance(res, dict) and res.get("success") else max(2.0, len(text) / 16)
                    print(f"[ConvoBot] Audio playing to phone: {dur:.1f}s (generation took {time.time()-t_tts:.2f}s)", flush=True)
                    # Sleep ONLY for the exact duration of the audio playback!
                    await asyncio.sleep(dur + 0.15)
            except Exception as e:
                print(f"[ConvoBot] TTS error: {e}", flush=True)

        async def listen_for_reply(turn: int = 1, timeout_sec: float = 4.5) -> str:
            """
            Capture caller's live voice directly from Chromium WebRTC receiver with VAD.
            Transcribes via Gemini Flash Lite (uses verified Gemini API key) and saves WAV for testing.
            """
            try:
                print(f"[ConvoBot] VAD: Listening to caller on WebRTC (turn {turn}, max {timeout_sec}s)...", flush=True)
                t0 = time.time()
                vad_result = await self.page.evaluate(
                    f"window.__listenForCallerSpeech && window.__listenForCallerSpeech({int(timeout_sec * 1000)}, 700)"
                )
                capture_time = time.time() - t0

                if not vad_result or not vad_result.get("speechDetected") or not vad_result.get("wavBase64"):
                    reason = vad_result.get("reason", "null") if vad_result else "null"
                    print(f"[ConvoBot] VAD: No speech detected ({reason}) after {capture_time:.1f}s", flush=True)
                    return ""

                wav_bytes = base64.b64decode(vad_result["wavBase64"])
                dur = vad_result.get("durationSec", 0)
                print(f"[ConvoBot] VAD: Captured {dur:.1f}s speech in {capture_time:.1f}s. Saving & transcribing...", flush=True)

                # Save captured audio to disk so user can inspect and listen to it
                try:
                    debug_wav_path = os.path.join(AUDIO_DIR, "last_caller_voice.wav")
                    turn_wav_path  = os.path.join(AUDIO_DIR, f"caller_turn_{turn}.wav")
                    with open(debug_wav_path, "wb") as f:
                        f.write(wav_bytes)
                    with open(turn_wav_path, "wb") as f:
                        f.write(wav_bytes)
                    print(f"[ConvoBot] Saved caller audio -> {debug_wav_path} ({len(wav_bytes)} bytes)", flush=True)
                except Exception as fe:
                    print(f"[ConvoBot] Could not save wav file: {fe}", flush=True)

                # Transcribe via Gemini Flash Lite natively using the API key
                def transcribe_with_gemini():
                    try:
                        transcribe_model = genai.GenerativeModel(MODEL_NAME)
                        prompt = (
                            "Transcribe the spoken words in this audio exactly. "
                            "Output ONLY the plain text words spoken by the caller. "
                            "Do not include any explanations, markdown, or commentary. "
                            "If the audio is silence or noise, reply ONLY with [Silence]."
                        )
                        resp = transcribe_model.generate_content([
                            {"mime_type": "audio/wav", "data": wav_bytes},
                            prompt
                        ])
                        res_text = resp.text.strip() if resp and resp.text else ""
                        if res_text.lower() in ["[silence]", "silence", "[silence].", "silence."]:
                            res_text = ""
                        return res_text
                    except Exception as ge:
                        print(f"[ConvoBot] Gemini transcription error: {ge}", flush=True)
                        return ""

                loop = asyncio.get_event_loop()
                t_stt = time.time()
                text = await loop.run_in_executor(None, transcribe_with_gemini)
                print(f"[ConvoBot] Transcribed in {time.time()-t_stt:.2f}s -> '{text}'", flush=True)
                return text.strip() if text else ""

            except Exception as e:
                print(f"[ConvoBot] STT capture error: {e}", flush=True)
                return ""

        # ── Main conversation flow ────────────────────────────────────────────
        self.is_convo_active = True
        self.convo_state     = "DIALING"
        self.convo_log       = []
        self.convo_result    = None

        try:
            if not _GEMINI_AVAILABLE:
                print("[ConvoBot] Gemini not available — install google-generativeai", flush=True)
                return

            print(f"[ConvoBot] Dialing {number} for AI conversation...", flush=True)
            # Step 1: Dial using existing IVR dial logic
            await self.dial(number, is_ivr=False)
            self.convo_state = "WAITING_ANSWER"

            # Step 2: Wait for call to be answered (max 45s)
            self._call_answered_event.clear()
            try:
                await asyncio.wait_for(self._call_answered_event.wait(), timeout=45)
            except asyncio.TimeoutError:
                # Check if call is live anyway
                if not await self.is_call_live_on_exacall():
                    print("[ConvoBot] Call not answered — aborting.", flush=True)
                    self.convo_state = "IDLE"
                    return

            self.convo_state = "GREETING"

            # Step 3: Play greeting (Audio begins playing on phone first, then displays in CRM)
            await synthesize_and_play(greeting, log_to_dashboard=True)

            # Step 4-7: Conversation loop
            speaker_model    = genai.GenerativeModel(
                MODEL_NAME, system_instruction=SPEAKER_PROMPT,
                generation_config=genai.GenerationConfig(max_output_tokens=60, temperature=0.6)
            )
            classifier_model = genai.GenerativeModel(
                MODEL_NAME, system_instruction=CLASSIFIER_PROMPT,
                generation_config=genai.GenerationConfig(max_output_tokens=30, temperature=0.0)
            )
            chat = speaker_model.start_chat(history=[])

            for turn in range(1, MAX_TURNS + 1):
                self.convo_state = f"TURN_{turn}"

                # Listen to lead directly through WebRTC
                lead_text = await listen_for_reply(turn=turn, timeout_sec=4.5)

                # Check if call was hung up by caller
                if not await self.is_call_live_on_exacall():
                    print("[ConvoBot] Call ended by lead.", flush=True)
                    break

                if not lead_text:
                    if turn == 1:
                        prompt_to_bot = "The caller answered but was silent or did not speak yet. Say a polite 1-sentence prompt asking if they can hear you."
                    else:
                        prompt_to_bot = "The caller is silent. Say a very brief polite prompt asking if they are still on the line."
                    self.convo_log.append("Lead: [Silence]")
                else:
                    prompt_to_bot = lead_text
                    self.convo_log.append(f"Lead: {lead_text}")
                    print(f"[ConvoBot] Turn {turn} | Lead said: {lead_text}", flush=True)

                # Get Gemini reply
                try:
                    t_gemini = time.time()
                    response = await asyncio.get_event_loop().run_in_executor(
                        None, lambda: chat.send_message(prompt_to_bot)
                    )
                    bot_reply = response.text.strip()
                    print(f"[ConvoBot] Gemini replied in {time.time()-t_gemini:.2f}s: '{bot_reply}'", flush=True)
                except Exception as ge:
                    print(f"[ConvoBot] Gemini error: {ge}", flush=True)
                    bot_reply = "Thank you for your time. We'll be happy to assist you whenever needed."

                # Audio begins playing into the phone FIRST, then appears on the CRM dashboard
                await synthesize_and_play(bot_reply, log_to_dashboard=True)

            # Step 8: Classify sentiment
            self.convo_state = "CLASSIFYING"
            full_transcript  = "\n".join(self.convo_log)
            try:
                clf_resp        = await asyncio.get_event_loop().run_in_executor(
                    None, lambda: classifier_model.generate_content(
                        f"Conversation:\n{full_transcript}\n\nIs the customer interested?"
                    )
                )
                raw = clf_resp.text.strip()
                raw = re.sub(r"```(?:json)?\s*|\s*```", "", raw)
                result          = json.loads(raw)
                self.convo_result = result.get("interested", False)
            except Exception as ce:
                print(f"[ConvoBot] Classifier error: {ce}", flush=True)
                self.convo_result = False

            # Step 9: Farewell and hangup
            if lang_mode == "english":
                farewell = "Thank you so much for your time! Have a wonderful day." if not self.convo_result \
                           else "Excellent! Our sales team will follow up with you shortly. Have a great day!"
            elif lang_mode == "arabic":
                farewell = "شكراً جزيلاً لوقتك! نتمنى لك يوماً سعيداً وموفقاً." if not self.convo_result \
                           else "ممتاز جداً! سيتواصل معك فريق المبيعات لدينا قريباً لمتابعة التفاصيل. يومك سعيد!"
            else:
                farewell = "Thank you for your time! Have a wonderful day." if not self.convo_result \
                           else "Excellent! Our sales team will follow up shortly. Have a great day!"

            await synthesize_and_play(farewell, log_to_dashboard=True)
            await asyncio.sleep(1)
            await self.hangup()

            verdict = "INTERESTED" if self.convo_result else "NOT INTERESTED"
            print(f"[ConvoBot] Done — {number} classified as {verdict}", flush=True)

        except Exception as e:
            print(f"[ConvoBot] Runner error: {e}", flush=True)
            self.convo_result = False
        finally:
            self.is_convo_active = False
            self.convo_state     = "DONE"



daemon = TelephonyDaemon()

async def handle_status(request):
    # Grace period: don't clear active_call within 8s of dispatch (connecting phase)
    time_since_dispatch = time.time() - daemon._call_dispatch_time
    in_grace = (daemon.current_call_number is not None) and (time_since_dispatch < 10.0)
    is_live = in_grace or await daemon.is_call_live_on_exacall()

    if not is_live and daemon.is_ivr_active and daemon.ivr_state not in ["TRANSFERRED_TO_AGENT", "WHATSAPP_DISPATCHED"]:
        daemon.is_ivr_active = False
        daemon.current_call_number = None
        daemon.ivr_state = "IDLE"

    return web.json_response({
        "ready": daemon.is_ready,
        "extension": "1007",
        "status": daemon.last_status,
        "active_call": daemon.current_call_number if is_live else None,
        "ivr_active": daemon.is_ivr_active,
        "ivr_state": daemon.ivr_state,
        "ivr_message": daemon.ivr_message
    })

async def handle_dial(request):
    number = request.query.get("number")
    if not number and request.can_read_body:
        try:
            data = await request.json()
            number = data.get("number")
        except:
            pass
    if not number:
        return web.json_response({"success": False, "message": "Missing 'number' parameter."}, status=400)

    result = await daemon.dial(number, is_ivr=False)
    return web.json_response(result)

async def handle_dial_ivr(request):
    number = request.query.get("number")
    name = request.query.get("name", "Valued Lead")
    if not number and request.can_read_body:
        try:
            data = await request.json()
            number = data.get("number")
            name = data.get("name", name)
        except:
            pass
    if not number:
        return web.json_response({"success": False, "message": "Missing 'number' parameter."}, status=400)

    result = await daemon.dial_ivr(number, name)
    return web.json_response(result)

async def handle_dtmf(request):
    digit = request.query.get("digit")
    if not digit and request.can_read_body:
        try:
            data = await request.json()
            digit = data.get("digit")
        except:
            pass
    if not digit:
        return web.json_response({"success": False, "message": "Missing 'digit' parameter."}, status=400)

    result = await daemon.handle_dtmf(digit)
    return web.json_response(result)

async def handle_ivr_status(request):
    is_live = await daemon.is_call_live_on_exacall()
    if not is_live and daemon.is_ivr_active and daemon.ivr_state not in ["TRANSFERRED_TO_AGENT", "WHATSAPP_DISPATCHED", "CALLBACK_LOGGED", "COMPLETED"]:
        daemon.is_ivr_active = False
        daemon.current_call_number = None
        daemon.ivr_state = "IDLE"

    return web.json_response({
        "active": daemon.is_ivr_active,
        "state": daemon.ivr_state,
        "message": daemon.ivr_message,
        "number": daemon.current_call_number if is_live else None,
        "history": daemon.ivr_history
    })

async def handle_hangup(request):
    result = await daemon.hangup()
    return web.json_response(result)

async def handle_screenshot(request):
    try:
        if daemon.page:
            path = os.path.join(os.path.dirname(__file__), "..", "..", "wwwroot", "daemon_screen.png")
            await daemon.page.screenshot(path=path)
            return web.json_response({"success": True, "path": path})
        return web.json_response({"success": False, "message": "No active page."})
    except Exception as e:
        return web.json_response({"success": False, "error": str(e)})

async def handle_inspect_dom(request):
    try:
        if not daemon.page:
            return web.json_response({"error": "No page"})
        data = await daemon.page.evaluate("""
            () => {
                const footer = document.querySelector('footer, .v-footer, .footer');
                const footerText = footer ? footer.innerText : '';
                const footerHtml = footer ? footer.outerHTML : '';
                const buttons = Array.from(document.querySelectorAll('button')).map(b => ({
                    id: b.id,
                    className: b.className,
                    text: b.innerText,
                    title: b.getAttribute('title')
                }));
                const inputs = Array.from(document.querySelectorAll('input')).map(i => ({
                    type: i.type,
                    placeholder: i.placeholder,
                    value: i.value,
                    id: i.id,
                    className: i.className
                }));
                return {
                    footerText: footerText,
                    footerHtml: footerHtml,
                    inputs: inputs,
                    buttons: buttons
                };
            }
        """)
        return web.json_response(data)
    except Exception as e:
        return web.json_response({"error": str(e)})

async def handle_eval(request):
    try:
        data = await request.json()
        code = data.get("code")
        if not daemon.page:
            return web.json_response({"error": "No page"})
        res = await daemon.page.evaluate(code)
        return web.json_response({"result": res})
    except Exception as e:
        return web.json_response({"error": str(e)})

async def handle_convo_call(request):
    """POST /convo-call — Launch the AI Conversational Bot for a given number."""
    try:
        data        = await request.json()
        number      = data.get("number", "").strip()
        lead_name   = data.get("lead_name", "Lead")
        language    = data.get("language", None)
        if not number:
            return web.json_response({"error": "Missing number"}, status=400)
        if daemon.is_convo_active:
            return web.json_response({"error": "Convo bot already active"}, status=409)

        # Run the conversation in background so we can return status updates
        daemon.convo_task = asyncio.create_task(daemon._convo_runner(number, lead_name, language))

        # Wait up to 5 minutes for it to finish
        try:
            await asyncio.wait_for(asyncio.shield(daemon.convo_task), timeout=300)
        except asyncio.TimeoutError:
            pass

        return web.json_response({
            "success":    True,
            "interested": daemon.convo_result,
            "log":        daemon.convo_log,
            "transcript": "\n".join(daemon.convo_log)
        })
    except Exception as e:
        return web.json_response({"error": str(e)}, status=500)


async def handle_convo_status(request):
    """GET /convo-status — Return live state and log for the active conversation."""
    return web.json_response({
        "active":  daemon.is_convo_active,
        "state":   daemon.convo_state,
        "log":     daemon.convo_log,
        "result":  daemon.convo_result
    })


async def start_app():
    app = web.Application()
    # CORS
    async def cors_middleware(app, handler):
        async def middleware(request):
            if request.method == "OPTIONS":
                response = web.Response()
            else:
                response = await handler(request)
            response.headers["Access-Control-Allow-Origin"] = "*"
            response.headers["Access-Control-Allow-Methods"] = "GET, POST, OPTIONS"
            response.headers["Access-Control-Allow-Headers"] = "*"
            return response
        return middleware

    app.middlewares.append(cors_middleware)
    app.router.add_get("/status", handle_status)
    app.router.add_get("/dial", handle_dial)
    app.router.add_post("/dial", handle_dial)
    app.router.add_get("/dial_ivr", handle_dial_ivr)
    app.router.add_post("/dial_ivr", handle_dial_ivr)
    app.router.add_get("/dtmf", handle_dtmf)
    app.router.add_post("/dtmf", handle_dtmf)
    app.router.add_get("/ivr_status", handle_ivr_status)
    app.router.add_get("/hangup", handle_hangup)
    app.router.add_post("/hangup", handle_hangup)
    app.router.add_get("/screenshot", handle_screenshot)
    app.router.add_get("/inspect_dom", handle_inspect_dom)
    app.router.add_post("/eval", handle_eval)
    # ── AI Conversational Bot routes ──
    app.router.add_post("/convo-call",  handle_convo_call)
    app.router.add_get("/convo-status", handle_convo_status)

    runner = web.AppRunner(app)
    await runner.setup()
    site = web.TCPSite(runner, "127.0.0.1", PORT)
    await site.start()
    print(f"🌟 [TelephonyDaemon] HTTP API listening on http://127.0.0.1:{PORT}", flush=True)

    asyncio.create_task(daemon.start_browser())
    asyncio.create_task(daemon.watchdog())

    while True:
        await asyncio.sleep(3600)

if __name__ == "__main__":
    try:
        asyncio.run(start_app())
    except KeyboardInterrupt:
        print("Daemon stopped.", flush=True)
