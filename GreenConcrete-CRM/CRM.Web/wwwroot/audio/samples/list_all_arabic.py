import asyncio
import edge_tts

async def main():
    voices = await edge_tts.list_voices()
    ar = [v for v in voices if v["Locale"].startswith("ar-")]
    print(f"Total Arabic Voices Available: {len(ar)}")
    print("=" * 60)
    for v in sorted(ar, key=lambda x: (x["Locale"], x["Gender"])):
        print(f"{v['Locale']:<8} | {v['Gender']:<6} | {v['ShortName']}")

if __name__ == "__main__":
    asyncio.run(main())
