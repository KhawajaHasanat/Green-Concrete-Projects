import asyncio
import os
import edge_tts

text = "Welcome to Green Concrete. We are reaching out regarding concrete supply and technical mix designs for your active projects. Press 1 to connect directly to our sales engineering consultant, or press 2 to receive our catalog on WhatsApp."

out_dir = r"d:\ERP\Multi Soruce Lead\CRM.Web\wwwroot\audio\samples"
os.makedirs(out_dir, exist_ok=True)

voices = [
    ("en-US-JennyNeural", "female_sample_1_jenny.mp3"),
    ("en-US-AriaNeural", "female_sample_2_aria.mp3"),
    ("en-GB-SoniaNeural", "female_sample_3_sonia.mp3"),
]

async def main():
    for voice, filename in voices:
        filepath = os.path.join(out_dir, filename)
        communicate = edge_tts.Communicate(text, voice)
        await communicate.save(filepath)
        size = os.path.getsize(filepath)
        print(f"Generated {filename} ({voice}): {size} bytes")

if __name__ == "__main__":
    asyncio.run(main())
