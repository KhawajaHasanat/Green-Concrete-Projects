import asyncio
import json
import edge_tts

async def list_voices():
    voices = await edge_tts.list_voices()
    filtered = []
    
    # We want top high quality voices for English (US, UK) and Arabic (Saudi, UAE, Egypt)
    target_locales = ['en-US', 'en-GB', 'ar-SA', 'ar-AE', 'ar-EG']
    
    for v in voices:
        locale = v.get('Locale', '')
        if any(locale == t or locale.startswith(t) for t in target_locales):
            filtered.append({
                'id': v['ShortName'],
                'name': v.get('FriendlyName', v['ShortName']),
                'gender': v.get('Gender', 'Female'),
                'locale': locale,
                'lang': 'Arabic' if locale.startswith('ar') else 'English',
                'accent': 'US' if 'en-US' in locale else ('UK' if 'en-GB' in locale else ('Saudi' if 'ar-SA' in locale else ('UAE' if 'ar-AE' in locale else 'Arab'))),
            })
            
    with open(r"d:\ERP\Multi Soruce Lead\CRM.Web\wwwroot\audio\samples\voices_catalog.json", "w", encoding="utf-8") as f:
        json.dump(filtered, f, indent=2)
    print(f"Exported {len(filtered)} voices.")

if __name__ == "__main__":
    asyncio.run(list_voices())
