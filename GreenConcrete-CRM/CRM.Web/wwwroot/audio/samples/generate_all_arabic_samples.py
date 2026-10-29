import asyncio
import os
import json
import edge_tts

SAMPLES_DIR = r"d:\ERP\Multi Soruce Lead\CRM.Web\wwwroot\audio\samples"
os.makedirs(SAMPLES_DIR, exist_ok=True)

AR_TEXT = "مرحباً بكم في جرين كونكريت. نتواصل معكم بخصوص توريد الخرسانة الجاهزة وتصاميم الخلطات الفنية لمشاريعكم. اضغط 1 للتحدث مباشرة مع مهندس المبيعات، أو اضغط 2 لاستلام الكتالوج عبر واتساب."
EN_TEXT = "Welcome to Green Concrete. We are reaching out regarding concrete supply and technical mix designs for your active projects. Press 1 to connect directly to our sales engineering consultant, or press 2 to receive our catalog on WhatsApp."

# All Arabic voices to generate
AR_VOICES = [
    # Saudi Arabia
    {"id": "ar-SA-ZariyahNeural", "name": "Zariyah (Saudi)", "gender": "Female", "country": "Saudi Arabia", "flag": "🇸🇦", "region": "Gulf & GCC", "desc": "Authentic Saudi Arabian female accent, clear and polite.", "recommended": True},
    {"id": "ar-SA-HamedNeural", "name": "Hamed (Saudi)", "gender": "Male", "country": "Saudi Arabia", "flag": "🇸🇦", "region": "Gulf & GCC", "desc": "Official Saudi Arabian male voice, authoritative and formal.", "recommended": False},

    # Gulf & GCC
    {"id": "ar-AE-FatimaNeural", "name": "Fatima (UAE)", "gender": "Female", "country": "UAE", "flag": "🇦🇪", "region": "Gulf & GCC", "desc": "Gentle Emirati Gulf dialect, courteous and modern.", "recommended": True},
    {"id": "ar-AE-HamdanNeural", "name": "Hamdan (UAE)", "gender": "Male", "country": "UAE", "flag": "🇦🇪", "region": "Gulf & GCC", "desc": "Prestigious UAE Gulf male corporate delivery.", "recommended": False},
    {"id": "ar-KW-NouraNeural", "name": "Noura (Kuwait)", "gender": "Female", "country": "Kuwait", "flag": "🇰🇼", "region": "Gulf & GCC", "desc": "Authentic Kuwaiti female voice, friendly and clear.", "recommended": False},
    {"id": "ar-KW-FahedNeural", "name": "Fahed (Kuwait)", "gender": "Male", "country": "Kuwait", "flag": "🇰🇼", "region": "Gulf & GCC", "desc": "Warm Kuwaiti male voice, confident and direct.", "recommended": False},
    {"id": "ar-QA-AmalNeural", "name": "Amal (Qatar)", "gender": "Female", "country": "Qatar", "flag": "🇶🇦", "region": "Gulf & GCC", "desc": "Refined Qatari female accent, professional cadence.", "recommended": False},
    {"id": "ar-QA-MoazNeural", "name": "Moaz (Qatar)", "gender": "Male", "country": "Qatar", "flag": "🇶🇦", "region": "Gulf & GCC", "desc": "Authoritative Qatari male tone, clear diction.", "recommended": False},
    {"id": "ar-BH-LailaNeural", "name": "Laila (Bahrain)", "gender": "Female", "country": "Bahrain", "flag": "🇧🇭", "region": "Gulf & GCC", "desc": "Natural Bahraini female dialect, pleasant and polite.", "recommended": False},
    {"id": "ar-BH-AliNeural", "name": "Ali (Bahrain)", "gender": "Male", "country": "Bahrain", "flag": "🇧🇭", "region": "Gulf & GCC", "desc": "Engaging Bahraini male voice, courteous business tone.", "recommended": False},
    {"id": "ar-OM-AyshaNeural", "name": "Aysha (Oman)", "gender": "Female", "country": "Oman", "flag": "🇴🇲", "region": "Gulf & GCC", "desc": "Distinct Omani female dialect, gentle and formal.", "recommended": False},
    {"id": "ar-OM-AbdullahNeural", "name": "Abdullah (Oman)", "gender": "Male", "country": "Oman", "flag": "🇴🇲", "region": "Gulf & GCC", "desc": "Official Omani male voice, deep and articulate.", "recommended": False},

    # Egypt & Levant
    {"id": "ar-EG-SalmaNeural", "name": "Salma (Egypt)", "gender": "Female", "country": "Egypt", "flag": "🇪🇬", "region": "Egypt & Levant", "desc": "Widely understood Egyptian female accent, lively and warm.", "recommended": True},
    {"id": "ar-EG-ShakirNeural", "name": "Shakir (Egypt)", "gender": "Male", "country": "Egypt", "flag": "🇪🇬", "region": "Egypt & Levant", "desc": "Broadcasting-grade Egyptian male tone, expressive and clear.", "recommended": False},
    {"id": "ar-JO-SanaNeural", "name": "Sana (Jordan)", "gender": "Female", "country": "Jordan", "flag": "🇯🇴", "region": "Egypt & Levant", "desc": "Standard Jordanian Levantine female accent, crisp and clear.", "recommended": False},
    {"id": "ar-JO-TaimNeural", "name": "Taim (Jordan)", "gender": "Male", "country": "Jordan", "flag": "🇯🇴", "region": "Egypt & Levant", "desc": "Professional Jordanian male voice with balanced pacing.", "recommended": False},
    {"id": "ar-LB-LaylaNeural", "name": "Layla (Lebanon)", "gender": "Female", "country": "Lebanon", "flag": "🇱🇧", "region": "Egypt & Levant", "desc": "Elegant Lebanese Levantine female dialect, soft and musical.", "recommended": False},
    {"id": "ar-LB-RamiNeural", "name": "Rami (Lebanon)", "gender": "Male", "country": "Lebanon", "flag": "🇱🇧", "region": "Egypt & Levant", "desc": "Modern Lebanese commercial male voice, friendly delivery.", "recommended": False},
    {"id": "ar-IQ-RanaNeural", "name": "Rana (Iraq)", "gender": "Female", "country": "Iraq", "flag": "🇮🇶", "region": "Egypt & Levant", "desc": "Traditional Iraqi female dialect, dignified and clear.", "recommended": False},
    {"id": "ar-IQ-BasselNeural", "name": "Bassel (Iraq)", "gender": "Male", "country": "Iraq", "flag": "🇮🇶", "region": "Egypt & Levant", "desc": "Resonant Iraqi male voice, strong and trustworthy.", "recommended": False},
    {"id": "ar-SY-AmanyNeural", "name": "Amany (Syria)", "gender": "Female", "country": "Syria", "flag": "🇸🇾", "region": "Egypt & Levant", "desc": "Articulate Syrian Levantine female accent, graceful delivery.", "recommended": False},
    {"id": "ar-SY-LaithNeural", "name": "Laith (Syria)", "gender": "Male", "country": "Syria", "flag": "🇸🇾", "region": "Egypt & Levant", "desc": "Polished Syrian male narrator tone, formal Arabic.", "recommended": False},

    # North Africa & Yemen
    {"id": "ar-MA-MounaNeural", "name": "Mouna (Morocco)", "gender": "Female", "country": "Morocco", "flag": "🇲🇦", "region": "North Africa & Yemen", "desc": "Modern Moroccan Maghrebi female accent with clear enunciation.", "recommended": False},
    {"id": "ar-MA-JamalNeural", "name": "Jamal (Morocco)", "gender": "Male", "country": "Morocco", "flag": "🇲🇦", "region": "North Africa & Yemen", "desc": "Cultured Moroccan male voice, balanced and clear.", "recommended": False},
    {"id": "ar-DZ-AminaNeural", "name": "Amina (Algeria)", "gender": "Female", "country": "Algeria", "flag": "🇩🇿", "region": "North Africa & Yemen", "desc": "Algerian female voice, natural and formal Arabic tone.", "recommended": False},
    {"id": "ar-DZ-IsmaelNeural", "name": "Ismael (Algeria)", "gender": "Male", "country": "Algeria", "flag": "🇩🇿", "region": "North Africa & Yemen", "desc": "Deep Algerian male cadence, official and clear.", "recommended": False},
    {"id": "ar-TN-ReemNeural", "name": "Reem (Tunisia)", "gender": "Female", "country": "Tunisia", "flag": "🇹🇳", "region": "North Africa & Yemen", "desc": "Tunisian female voice with melodious Maghrebi inflection.", "recommended": False},
    {"id": "ar-TN-HediNeural", "name": "Hedi (Tunisia)", "gender": "Male", "country": "Tunisia", "flag": "🇹🇳", "region": "North Africa & Yemen", "desc": "Expressive Tunisian male voice, warm and professional.", "recommended": False},
    {"id": "ar-LY-ImanNeural", "name": "Iman (Libya)", "gender": "Female", "country": "Libya", "flag": "🇱🇾", "region": "North Africa & Yemen", "desc": "Libyan female accent, traditional and pleasant.", "recommended": False},
    {"id": "ar-LY-OmarNeural", "name": "Omar (Libya)", "gender": "Male", "country": "Libya", "flag": "🇱🇾", "region": "North Africa & Yemen", "desc": "Solid Libyan male corporate voice, calm and assertive.", "recommended": False},
    {"id": "ar-YE-MaryamNeural", "name": "Maryam (Yemen)", "gender": "Female", "country": "Yemen", "flag": "🇾🇪", "region": "North Africa & Yemen", "desc": "Classical Yemeni female Arabic dialect, polite and clear.", "recommended": False},
    {"id": "ar-YE-SalehNeural", "name": "Saleh (Yemen)", "gender": "Male", "country": "Yemen", "flag": "🇾🇪", "region": "North Africa & Yemen", "desc": "Authentic Yemeni male voice, dignified and formal.", "recommended": False},
]

# Top English voices to keep alongside Arabic
EN_VOICES = [
    {"id": "en-US-JennyNeural", "name": "Jenny (US)", "gender": "Female", "country": "United States", "flag": "🇺🇸", "region": "English (US)", "desc": "Warm, trustworthy corporate tone. Recommended for lead outreach.", "recommended": True},
    {"id": "en-US-AriaNeural", "name": "Aria (US)", "gender": "Female", "country": "United States", "flag": "🇺🇸", "region": "English (US)", "desc": "Crisp, dynamic executive tone. Great for technical pitches.", "recommended": True},
    {"id": "en-US-AvaNeural", "name": "Ava (US)", "gender": "Female", "country": "United States", "flag": "🇺🇸", "region": "English (US)", "desc": "Soft, calm, and natural pacing with zero robotic tone.", "recommended": False},
    {"id": "en-US-EmmaNeural", "name": "Emma (US)", "gender": "Female", "country": "United States", "flag": "🇺🇸", "region": "English (US)", "desc": "Conversational, approachable, and cheerful.", "recommended": False},
    {"id": "en-US-MichelleNeural", "name": "Michelle (US)", "gender": "Female", "country": "United States", "flag": "🇺🇸", "region": "English (US)", "desc": "Direct, authoritative, and formal business tone.", "recommended": False},
    {"id": "en-GB-SoniaNeural", "name": "Sonia (UK)", "gender": "Female", "country": "United Kingdom", "flag": "🇬🇧", "region": "English (UK)", "desc": "Sophisticated British accent, refined and prestigious.", "recommended": True},
    {"id": "en-GB-LibbyNeural", "name": "Libby (UK)", "gender": "Female", "country": "United Kingdom", "flag": "🇬🇧", "region": "English (UK)", "desc": "Bright, modern British corporate cadence.", "recommended": False},
    {"id": "en-US-ChristopherNeural", "name": "Christopher (US)", "gender": "Male", "country": "United States", "flag": "🇺🇸", "region": "English (US)", "desc": "Deep, confident, radio-style broadcast resonance.", "recommended": False},
    {"id": "en-US-GuyNeural", "name": "Guy (US)", "gender": "Male", "country": "United States", "flag": "🇺🇸", "region": "English (US)", "desc": "Approachable, conversational male voice with warm delivery.", "recommended": False},
    {"id": "en-US-BrianNeural", "name": "Brian (US)", "gender": "Male", "country": "United States", "flag": "🇺🇸", "region": "English (US)", "desc": "Modern tech-company style, crisp and energetic.", "recommended": False},
    {"id": "en-GB-RyanNeural", "name": "Ryan (UK)", "gender": "Male", "country": "United Kingdom", "flag": "🇬🇧", "region": "English (UK)", "desc": "Distinguished British male voice, commanding and calm.", "recommended": False},
]

sem = asyncio.Semaphore(4)

async def generate_single(v, text, lang):
    clean_id = v["id"].replace("-", "_").lower()
    filename = f"sample_{clean_id}.mp3"
    filepath = os.path.join(SAMPLES_DIR, filename)
    v["filename"] = filename
    v["audio_url"] = f"/audio/samples/{filename}"
    v["lang"] = lang
    v["accent"] = f"{v['flag']} {v['country']}"
    v["sample_text"] = text

    # If file already exists and is non-empty, skip re-generating to be fast
    if os.path.exists(filepath) and os.path.getsize(filepath) > 5000:
        print(f"⏩ Exists: {v['name']}")
        return

    async with sem:
        for attempt in range(3):
            try:
                comm = edge_tts.Communicate(text, v["id"])
                await comm.save(filepath)
                print(f"✅ Generated {v['name']} ({filename}): {os.path.getsize(filepath)} bytes")
                return
            except Exception as e:
                print(f"⚠️ Retry {attempt+1} for {v['name']}: {e}")
                await asyncio.sleep(1)

async def main():
    tasks = []
    for v in AR_VOICES:
        tasks.append(generate_single(v, AR_TEXT, "Arabic"))
    for v in EN_VOICES:
        tasks.append(generate_single(v, EN_TEXT, "English"))
        
    await asyncio.gather(*tasks)
    
    # Save unified index
    all_voices = AR_VOICES + EN_VOICES
    index_path = os.path.join(SAMPLES_DIR, "samples_index.json")
    with open(index_path, "w", encoding="utf-8") as f:
        json.dump(all_voices, f, indent=2, ensure_ascii=False)
    print(f"\n🎉 Unified catalog saved with {len(all_voices)} voices (Arabic: {len(AR_VOICES)}, English: {len(EN_VOICES)})")

if __name__ == "__main__":
    asyncio.run(main())
