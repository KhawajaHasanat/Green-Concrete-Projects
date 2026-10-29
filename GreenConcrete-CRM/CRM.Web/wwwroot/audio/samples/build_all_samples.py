import asyncio
import os
import json
import edge_tts

SAMPLES_DIR = r"d:\ERP\Multi Soruce Lead\CRM.Web\wwwroot\audio\samples"
os.makedirs(SAMPLES_DIR, exist_ok=True)

VOICES = [
    {
        "id": "en-US-JennyNeural",
        "name": "Jenny (US)",
        "gender": "Female",
        "lang": "English",
        "accent": "US Corporate",
        "desc": "Warm, trustworthy, and clear corporate tone. Highly recommended for lead outreach.",
        "recommended": True,
        "filename": "sample_en_us_jenny.mp3"
    },
    {
        "id": "en-US-AriaNeural",
        "name": "Aria (US)",
        "gender": "Female",
        "lang": "English",
        "accent": "US Executive",
        "desc": "Crisp, dynamic, and engaging. Great for premium technical pitches.",
        "recommended": True,
        "filename": "sample_en_us_aria.mp3"
    },
    {
        "id": "en-US-AvaNeural",
        "name": "Ava (US)",
        "gender": "Female",
        "lang": "English",
        "accent": "US Natural",
        "desc": "Soft, calm, and natural pacing with zero robotic tone.",
        "recommended": False,
        "filename": "sample_en_us_ava.mp3"
    },
    {
        "id": "en-US-EmmaNeural",
        "name": "Emma (US)",
        "gender": "Female",
        "lang": "English",
        "accent": "US Friendly",
        "desc": "Conversational, approachable, and cheerful.",
        "recommended": False,
        "filename": "sample_en_us_emma.mp3"
    },
    {
        "id": "en-US-MichelleNeural",
        "name": "Michelle (US)",
        "gender": "Female",
        "lang": "English",
        "accent": "US Professional",
        "desc": "Direct, authoritative, and formal business tone.",
        "recommended": False,
        "filename": "sample_en_us_michelle.mp3"
    },
    {
        "id": "en-GB-SoniaNeural",
        "name": "Sonia (UK)",
        "gender": "Female",
        "lang": "English",
        "accent": "UK Elegant",
        "desc": "Sophisticated British accent, refined and prestigious.",
        "recommended": True,
        "filename": "sample_en_gb_sonia.mp3"
    },
    {
        "id": "en-GB-LibbyNeural",
        "name": "Libby (UK)",
        "gender": "Female",
        "lang": "English",
        "accent": "UK Modern",
        "desc": "Bright, modern British corporate cadence.",
        "recommended": False,
        "filename": "sample_en_gb_libby.mp3"
    },
    {
        "id": "en-US-ChristopherNeural",
        "name": "Christopher (US)",
        "gender": "Male",
        "lang": "English",
        "accent": "US Standard",
        "desc": "Deep, confident, radio-style broadcast resonance (Previous default).",
        "recommended": False,
        "filename": "sample_en_us_christopher.mp3"
    },
    {
        "id": "en-US-GuyNeural",
        "name": "Guy (US)",
        "gender": "Male",
        "lang": "English",
        "accent": "US Casual Pro",
        "desc": "Approachable, conversational male voice with warm delivery.",
        "recommended": False,
        "filename": "sample_en_us_guy.mp3"
    },
    {
        "id": "en-US-BrianNeural",
        "name": "Brian (US)",
        "gender": "Male",
        "lang": "English",
        "accent": "US Commercial",
        "desc": "Modern tech-company style, crisp and energetic.",
        "recommended": False,
        "filename": "sample_en_us_brian.mp3"
    },
    {
        "id": "en-GB-RyanNeural",
        "name": "Ryan (UK)",
        "gender": "Male",
        "lang": "English",
        "accent": "UK Executive",
        "desc": "Distinguished British male voice, commanding and calm.",
        "recommended": False,
        "filename": "sample_en_gb_ryan.mp3"
    },
    {
        "id": "ar-SA-ZariyahNeural",
        "name": "Zariyah (Saudi)",
        "gender": "Female",
        "lang": "Arabic",
        "accent": "Saudi Formal",
        "desc": "Authentic Saudi Arabian female accent, clear and polite.",
        "recommended": True,
        "filename": "sample_ar_sa_zariyah.mp3"
    },
    {
        "id": "ar-SA-HamedNeural",
        "name": "Hamed (Saudi)",
        "gender": "Male",
        "lang": "Arabic",
        "accent": "Saudi Formal",
        "desc": "Official Saudi Arabian male voice, authoritative and professional.",
        "recommended": False,
        "filename": "sample_ar_sa_hamed.mp3"
    },
    {
        "id": "ar-AE-FatimaNeural",
        "name": "Fatima (UAE)",
        "gender": "Female",
        "lang": "Arabic",
        "accent": "Gulf Modern",
        "desc": "Gentle Gulf/Emirati dialect, courteous and modern.",
        "recommended": False,
        "filename": "sample_ar_ae_fatima.mp3"
    }
]

EN_TEXT = "Welcome to Green Concrete. We are reaching out regarding concrete supply and technical mix designs for your active projects. Press 1 to connect directly to our sales engineering consultant, or press 2 to receive our catalog on WhatsApp."
AR_TEXT = "مرحباً بكم في جرين كونكريت. نتواصل معكم بخصوص توريد الخرسانة الجاهزة وتصاميم الخلطات الفنية لمشاريعكم. اضغط 1 للتحدث مباشرة مع مهندس المبيعات، أو اضغط 2 لاستلام الكتالوج عبر واتساب."

async def build_samples():
    for v in VOICES:
        filepath = os.path.join(SAMPLES_DIR, v["filename"])
        text = AR_TEXT if v["lang"] == "Arabic" else EN_TEXT
        v["sample_text"] = text
        v["audio_url"] = f"/audio/samples/{v['filename']}"
        
        try:
            communicate = edge_tts.Communicate(text, v["id"])
            await communicate.save(filepath)
            print(f"✅ Generated {v['name']} ({v['filename']}) - {os.path.getsize(filepath)} bytes")
        except Exception as e:
            print(f"❌ Failed for {v['name']}: {e}")

    # Write samples_index.json
    index_path = os.path.join(SAMPLES_DIR, "samples_index.json")
    with open(index_path, "w", encoding="utf-8") as f:
        json.dump(VOICES, f, indent=2, ensure_ascii=False)
    print(f"Catalog saved to {index_path}")

if __name__ == "__main__":
    asyncio.run(build_samples())
