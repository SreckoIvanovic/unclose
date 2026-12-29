"""Makes the pictures for the README out of what tools/Pictures draws. Needs Pillow.

    dotnet run -c Release --project tools/Pictures -- pictures store/screenshots
    dotnet run -c Release --project tools/Pictures -- short <frames>
    python tools/pictures.py <frames>
"""
import shutil
import sys
from pathlib import Path

from PIL import Image

root = Path(__file__).resolve().parent.parent
shots, docs = root / "store" / "screenshots", root / "docs" / "screenshots"
(docs / "themes").mkdir(parents=True, exist_ok=True)

for picture in (shots / "themes").glob("*.png"):
    Image.open(picture).convert("RGB").resize((640, 360), Image.LANCZOS).save(docs / "themes" / f"{picture.stem}.webp", quality=86, method=6)
shutil.rmtree(shots / "themes")

frames = [Image.open(f).convert("RGB").resize((800, 450), Image.LANCZOS) for f in sorted(Path(sys.argv[1]).glob("*.png"))]
# A frame that is the same as the one before only makes that one stay longer
kept, times = [], []
for frame in frames:
    if kept and frame.tobytes() == kept[-1].tobytes():
        times[-1] += 50
    else:
        kept.append(frame)
        times.append(50)
times[-1] += 1200
kept[0].save(docs / "reopen.webp", save_all=True, append_images=kept[1:], duration=times, loop=0, quality=80, method=4)
for f in [docs / "reopen.webp", *sorted((docs / "themes").glob("*.webp"))]:
    print(f.relative_to(root), f.stat().st_size // 1024, "KB")
print(len(kept), "of", len(frames), "frames")
