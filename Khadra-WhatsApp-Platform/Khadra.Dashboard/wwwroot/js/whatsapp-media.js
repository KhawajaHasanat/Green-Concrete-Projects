// ══════════════════════════════════════════════════════════════════
// Khadra WhatsApp Hub — Media & Voice Message Helper
// ══════════════════════════════════════════════════════════════════
(function () {
    window.whatsappMedia = {
        mediaRecorder: null,
        audioChunks: [],
        recordStartTime: 0,
        recordTimerInterval: null,
        currentStream: null,

        // Trigger hidden file picker
        triggerFileInput: function (elementId) {
            const input = document.getElementById(elementId);
            if (input) {
                input.click();
            }
        },

        // Start live voice recording from microphone
        startVoiceRecording: async function () {
            try {
                if (!navigator.mediaDevices || !navigator.mediaDevices.getUserMedia) {
                    alert('Audio recording is not supported in this browser.');
                    return { success: false, error: 'Not supported' };
                }

                const stream = await navigator.mediaDevices.getUserMedia({ audio: true });
                this.currentStream = stream;
                this.audioChunks = [];

                // Choose supported MIME type
                let mimeType = 'audio/webm;codecs=opus';
                if (!MediaRecorder.isTypeSupported(mimeType)) {
                    mimeType = 'audio/ogg;codecs=opus';
                    if (!MediaRecorder.isTypeSupported(mimeType)) {
                        mimeType = 'audio/mp4';
                        if (!MediaRecorder.isTypeSupported(mimeType)) {
                            mimeType = '';
                        }
                    }
                }

                const options = mimeType ? { mimeType: mimeType } : {};
                this.mediaRecorder = new MediaRecorder(stream, options);

                this.mediaRecorder.ondataavailable = (e) => {
                    if (e.data && e.data.size > 0) {
                        this.audioChunks.push(e.data);
                    }
                };

                this.mediaRecorder.start(200); // 200ms slices
                this.recordStartTime = Date.now();

                return { success: true };
            } catch (err) {
                console.error('Error starting audio recording:', err);
                return { success: false, error: err.message || 'Permission denied' };
            }
        },

        // Stop recording and return base64 data
        stopVoiceRecording: function () {
            return new Promise((resolve) => {
                if (!this.mediaRecorder || this.mediaRecorder.state === 'inactive') {
                    resolve({ success: false, error: 'No active recording' });
                    return;
                }

                const mimeType = this.mediaRecorder.mimeType || 'audio/ogg';
                const durationSeconds = Math.round((Date.now() - this.recordStartTime) / 1000);

                this.mediaRecorder.onstop = () => {
                    const audioBlob = new Blob(this.audioChunks, { type: mimeType });

                    // Stop all audio tracks
                    if (this.currentStream) {
                        this.currentStream.getTracks().forEach(track => track.stop());
                        this.currentStream = null;
                    }

                    // Convert to base64
                    const reader = new FileReader();
                    reader.onloadend = () => {
                        const base64Data = reader.result.split(',')[1];
                        resolve({
                            success: true,
                            base64: base64Data,
                            mimeType: mimeType,
                            durationSeconds: durationSeconds,
                            sizeBytes: audioBlob.size
                        });
                    };
                    reader.readAsDataURL(audioBlob);
                };

                this.mediaRecorder.stop();
            });
        },

        // Cancel and discard recording
        cancelVoiceRecording: function () {
            if (this.mediaRecorder && this.mediaRecorder.state !== 'inactive') {
                this.mediaRecorder.stop();
            }
            if (this.currentStream) {
                this.currentStream.getTracks().forEach(track => track.stop());
                this.currentStream = null;
            }
            this.audioChunks = [];
        },

        // Reliable scroll to bottom with requestAnimationFrame
        scrollToBottom: function (containerId) {
            const el = document.getElementById(containerId || 'chatMessagesContainer');
            if (el) {
                requestAnimationFrame(() => {
                    el.scrollTop = el.scrollHeight;
                    setTimeout(() => { if (el) el.scrollTop = el.scrollHeight; }, 60);
                });
            }
        },

        // Play subtle WhatsApp-style incoming chime using Web Audio API
        playIncomingChime: function () {
            try {
                const ctx = new (window.AudioContext || window.webkitAudioContext)();
                const now = ctx.currentTime;
                const osc = ctx.createOscillator();
                const gain = ctx.createGain();
                osc.type = 'sine';
                osc.frequency.setValueAtTime(987.77, now);
                osc.frequency.setValueAtTime(1318.51, now + 0.08);
                gain.gain.setValueAtTime(0.12, now);
                gain.gain.exponentialRampToValueAtTime(0.001, now + 0.35);
                osc.connect(gain);
                gain.connect(ctx.destination);
                osc.start(now);
                osc.stop(now + 0.35);
            } catch (e) { }
        },
        // Auto-grow textarea like WhatsApp Web (min 44px up to 160px)
        autoGrowTextarea: function (elementOrId) {
            const el = typeof elementOrId === 'string' ? document.getElementById(elementOrId) : elementOrId;
            if (!el) return;
            el.style.height = 'auto';
            const minH = 44;
            const maxH = 160;
            const scrollH = el.scrollHeight;
            if (scrollH <= minH) {
                el.style.height = minH + 'px';
                el.style.overflowY = 'hidden';
            } else if (scrollH >= maxH) {
                el.style.height = maxH + 'px';
                el.style.overflowY = 'auto';
            } else {
                el.style.height = scrollH + 'px';
                el.style.overflowY = 'hidden';
            }
        }
    };

    // Auto-attach input listener for #whatsappComposerTextarea or .composer-textarea
    document.addEventListener('input', function (e) {
        if (e.target && (e.target.id === 'whatsappComposerTextarea' || (e.target.classList && e.target.classList.contains('composer-textarea')))) {
            window.whatsappMedia.autoGrowTextarea(e.target);
        }
    });
})();
