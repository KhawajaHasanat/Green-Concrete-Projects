import sys
import os
import json
import asyncio
import edge_tts

AUDIO_DIR = r"d:\ERP\Multi Soruce Lead\CRM.Web\wwwroot\audio"

DEFAULT_PROMPTS_EN = {
    "ivr_welcome.mp3": "Hello, this is Green Concrete Saudi Arabia. We provide ready-mix concrete for construction projects across the Kingdom. Press 1 to speak with our sales engineer. Press 2 to receive our company profile and product catalogue on WhatsApp. Press 3 to request a callback.",
    "ivr_transfer.mp3": "Connecting you right now to our sales engineering consultant. Please hold.",
    "ivr_whatsapp.mp3": "Thank you! Our company profile and product catalogue have been sent to your WhatsApp number. Have a wonderful day!",
    "ivr_callback.mp3": "Thank you! We have logged your callback request. Our sales engineer will contact you shortly. Have a wonderful day!"
}

DEFAULT_PROMPTS_AR = {
    "ivr_welcome.mp3": "مرحباً بكم في جرين كونكريت السعودية. نوفر الخرسانة الجاهزة لمشاريع البناء في جميع أنحاء المملكة. اضغط 1 للتحدث مع مهندس المبيعات. اضغط 2 لاستلام الملف التعريفي وكتالوج المنتجات عبر واتساب. اضغط 3 لطلب معاودة الاتصال.",
    "ivr_transfer.mp3": "جاري تحويل مكالمتكم مباشرة إلى استشاري المبيعات الهندسية. يرجى الانتظار لحظات.",
    "ivr_whatsapp.mp3": "شكراً لكم! تم إرسال الملف التعريفي وكتالوج المنتجات إلى رقمكم على واتساب. نتمنى لكم يوماً سعيداً!",
    "ivr_callback.mp3": "شكراً لكم! تم تسجيل طلب معاودة الاتصال بنجاح. سيتواصل معكم مهندس المبيعات في أقرب وقت. نتمنى لكم يوماً سعيداً!"
}

async def apply_voice(voice_id, custom_welcome=None):
    is_arabic = voice_id.startswith("ar-")
    active_prompts = dict(DEFAULT_PROMPTS_AR if is_arabic else DEFAULT_PROMPTS_EN)
    
    if custom_welcome and custom_welcome.strip():
        active_prompts["ivr_welcome.mp3"] = custom_welcome.strip()
    
    for filename, text in active_prompts.items():
        filepath = os.path.join(AUDIO_DIR, filename)
        comm = edge_tts.Communicate(text, voice_id)
        await comm.save(filepath)
        print(f"Updated {filename} with voice {voice_id} ({os.path.getsize(filepath)} bytes)")
    
    # Save active_voice.json with voice_id and current welcome text
    active_info_path = os.path.join(AUDIO_DIR, "active_voice.json")
    with open(active_info_path, "w", encoding="utf-8") as f:
        data = {
            "voice_id": voice_id,
            "welcome_text": active_prompts["ivr_welcome.mp3"]
        }
        json.dump(data, f, ensure_ascii=False, indent=2)
    print(f"Active IVR voice updated to: {voice_id}")

if __name__ == "__main__":
    voice = sys.argv[1] if len(sys.argv) > 1 else "ar-SA-ZariyahNeural"
    custom_text = None
    if len(sys.argv) > 2:
        arg2 = sys.argv[2]
        if os.path.exists(arg2):
            with open(arg2, "r", encoding="utf-8") as f:
                custom_text = f.read().strip()
        else:
            custom_text = arg2
    asyncio.run(apply_voice(voice, custom_text))
