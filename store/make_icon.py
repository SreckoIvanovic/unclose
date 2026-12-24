"""Draws the app icon: a white "bring it back" arrow on blue. Run from the repository root: python store/make_icon.py"""
import math
from pathlib import Path
from PIL import Image, ImageDraw

SCALE = 8  # drawn big, then made smaller, for smooth edges


def draw(size: int) -> Image.Image:
    n = size * SCALE
    icon = Image.new("RGBA", (n, n), (0, 0, 0, 0))

    # Blue, a little lighter at the top
    top, bottom = (56, 156, 255), (0, 102, 224)
    shade = Image.new("RGBA", (1, n))
    for y in range(n):
        t = y / (n - 1)
        shade.putpixel((0, y), tuple(round(a + (b - a) * t) for a, b in zip(top, bottom)) + (255,))
    mask = Image.new("L", (n, n), 0)
    pad = 0 if size <= 24 else n * 0.04
    ImageDraw.Draw(mask).rounded_rectangle((pad, pad, n - 1 - pad, n - 1 - pad), radius=n * 0.23, fill=255)
    icon.paste(shade.resize((n, n)), (0, 0), mask)

    # Three quarters of a circle, turning back to the left
    d = ImageDraw.Draw(icon)
    cx, cy, r = n * 0.52, n * 0.54, n * 0.225
    width = n * (0.115 if size <= 24 else 0.095)
    white = (255, 255, 255, 255)
    start, end = -140, 130  # degrees, clockwise from the right
    d.arc((cx - r - width / 2, cy - r - width / 2, cx + r + width / 2, cy + r + width / 2), start, end, fill=white, width=round(width))
    x, y = cx + r * math.cos(math.radians(end)), cy + r * math.sin(math.radians(end))
    d.ellipse((x - width / 2, y - width / 2, x + width / 2, y + width / 2), fill=white)

    # The arrow head, pointing back along the circle
    a = math.radians(start)
    x, y = cx + r * math.cos(a), cy + r * math.sin(a)
    along, out = (math.sin(a), -math.cos(a)), (math.cos(a), math.sin(a))
    long, half = width * 1.75, width * 1.55
    d.polygon([(x + along[0] * long, y + along[1] * long)] + [(x + s * out[0] * half - along[0] * width * 0.25, y + s * out[1] * half - along[1] * width * 0.25) for s in (1, -1)], fill=white)
    return icon.resize((size, size), Image.LANCZOS)


if __name__ == "__main__":
    assets = Path("src/Unclose/Assets")
    assets.mkdir(parents=True, exist_ok=True)
    sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
    images = [draw(s) for s in sizes]
    images[-1].save(assets / "Unclose.ico", sizes=[(s, s) for s in sizes], append_images=images[:-1])
    images[-1].save(assets / "Unclose.png")
