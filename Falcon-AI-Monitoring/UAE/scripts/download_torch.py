import urllib.request
import sys

url = "https://download.pytorch.org/whl/nightly/cu126/torch-2.15.0.dev20260819%2Bcu126-cp311-cp311-win_amd64.whl"
file_name = "torch_nightly.whl"

def progress(count, block_size, total_size):
    percent = int(count * block_size * 100 / total_size)
    if percent % 10 == 0:
        sys.stdout.write(f"\rDownloading: {percent}%")
        sys.stdout.flush()

print("Starting download...")
urllib.request.urlretrieve(url, file_name, reporthook=progress)
print("\nDownload complete!")
