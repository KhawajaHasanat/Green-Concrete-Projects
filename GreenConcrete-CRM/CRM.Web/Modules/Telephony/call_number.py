"""
ExaCall WebRTC Automated Calling Tool
Usage:
    python call_number.py <phone_number> [duration_seconds]

Example:
    python call_number.py 966558664650 45
"""

import sys
import time
from playwright.sync_api import sync_playwright

USERNAME = "40791007"
PASSWORD = r"Aq9A{o`32Dfb\8y"

def call_phone(target_number, duration_seconds=45):
    clean_number = "".join(filter(str.isdigit, target_number))
    if clean_number.startswith("05") and len(clean_number) == 10:
        clean_number = "966" + clean_number[1:]
    elif clean_number.startswith("00"):
        clean_number = clean_number[2:]

    print(f"📞 [ExaCall WebRTC] Initiating call to: {clean_number} (Extension 1007)...", flush=True)

    with sync_playwright() as p:
        browser = p.chromium.launch(
            headless=True,
            args=[
                "--use-fake-ui-for-media-stream",
                "--use-fake-device-for-media-stream",
                "--autoplay-policy=no-user-gesture-required",
            ]
        )
        context = browser.new_context(
            permissions=["microphone"],
            viewport={"width": 1280, "height": 800}
        )
        page = context.new_page()

        try:
            # Step 1: Open login portal
            print("1. Opening ExaCall portal...", flush=True)
            page.goto("https://phonex5.exacall.com/webrtc/login", timeout=35000)
            
            # Reliable Vue detection: wait for password input
            page.wait_for_selector("input[type='password']", timeout=25000)

            # Step 2: Authenticate extension
            print(f"2. Authenticating as {USERNAME}...", flush=True)
            page.locator("input[type='text']").first.fill(USERNAME)
            page.locator("input[type='password']").first.fill(PASSWORD)
            page.click("button[type='submit']")
            page.wait_for_url("**/chats", timeout=25000)
            print("✅ Extension 1007 authenticated successfully!", flush=True)

            # Step 3: Open dialer
            print("3. Navigating to dialer...", flush=True)
            page.goto("https://phonex5.exacall.com/webrtc/calls", timeout=30000)
            page.wait_for_selector("button#call", timeout=25000)

            # Step 4: Input number into dialer keypad
            dialer_input = page.locator("input[type='text']")
            dialer_input.click()
            dialer_input.fill("")
            dialer_input.fill(clean_number)
            page.wait_for_timeout(800)

            # Step 5: Dispatch call
            print(f"🔔 Dialing {clean_number} through PBX...", flush=True)
            call_btn = page.locator("button#call")
            call_btn.click()
            print(f"🚀 Call command dispatched to PBX! Holding line for {duration_seconds}s for phone to ring...", flush=True)

            # Step 6: Keep call session alive on PBX so phone rings and call connects
            start_time = time.time()
            while time.time() - start_time < duration_seconds:
                time.sleep(2)
                elapsed = int(time.time() - start_time)
                content = page.content().lower()
                status = "Connecting"
                if "talking" in content or "in progress" in content:
                    status = "CONNECTED / IN PROGRESS 📞"
                elif "ringing" in content:
                    status = "RINGING 🔔"
                elif "busy" in content:
                    status = "BUSY ⚠️"
                    print(f"   [{elapsed}s] Call status: {status}", flush=True)
                    break
                elif "failed" in content or "no answer" in content:
                    status = "ENDED"
                    print(f"   [{elapsed}s] Call status: {status}", flush=True)
                    break
                print(f"   [{elapsed}s] PBX Call status: {status}", flush=True)

            print(f"✅ Call session of {duration_seconds}s finished for {clean_number}.", flush=True)
            return True

        except Exception as ex:
            print(f"❌ Error during call: {ex}", flush=True)
            return False
        finally:
            browser.close()

if __name__ == "__main__":
    number = sys.argv[1] if len(sys.argv) > 1 else "966558664650"
    duration = int(sys.argv[2]) if len(sys.argv) > 2 else 45
    success = call_phone(number, duration)
    sys.exit(0 if success else 1)
