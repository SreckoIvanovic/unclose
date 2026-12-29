"""Draws the app icon, a green enamel sign with a "back again" arrow, and the same picture for the Microsoft Store.

Run from the repository root: python tools/make_icon.py"""
from pathlib import Path
from PIL import Image, ImageDraw

GREEN, WHITE, CORD = (23, 104, 74, 255), (255, 255, 255, 255), (122, 136, 139, 255)


def draw(size: int, room: float = 0) -> Image.Image:
    """room: how much stays empty around it, as a part of the size"""
    scale = 8 if size <= 256 else 3  # drawn big, then made smaller, for smooth edges
    n = size * scale
    icon = Image.new("RGBA", (n, n), (0, 0, 0, 0))
    d = ImageDraw.Draw(icon)
    small = size <= 24  # no room for cords or a rim there
    u = n * (1 - 2 * room)
    o = n * room

    def box(l, t, r, b):
        return tuple(o + v * u for v in (l, t, r, b))

    if small:
        plate = (0, 0.03, 1, 0.97)
        d.rounded_rectangle(box(*plate), radius=u * 0.2, fill=GREEN)
        left, right, top, bottom, width = 0.15, 0.82, 0.36, 0.76, 0.125
    else:
        for x in (0.17, 0.83):
            d.line((o + 0.5 * u, o + 0.05 * u, o + x * u, o + 0.36 * u), fill=CORD, width=round(u * 0.035))
        d.ellipse(box(0.455, 0.0, 0.545, 0.09), fill=CORD)
        plate = (0.02, 0.29, 0.98, 0.97)
        d.rounded_rectangle(box(*plate), radius=u * 0.1, fill=GREEN)
        d.rounded_rectangle(box(0.055, 0.325, 0.945, 0.935), radius=u * 0.07, outline=WHITE, width=round(u * 0.032))
        left, right, top, bottom, width = 0.24, 0.76, 0.535, 0.785, 0.075

    # The arrow: to the right, around, and back to the left at the top
    w = u * width
    head = width * 1.9
    y1, y2 = o + top * u, o + bottom * u
    r = (y2 - y1) / 2
    x2 = o + right * u - r
    d.line((o + (left + head * 0.7) * u, y1, x2, y1), fill=WHITE, width=round(w))
    d.arc((x2 - r - w / 2, y1 - w / 2, x2 + r + w / 2, y2 + w / 2), -90, 90, fill=WHITE, width=round(w))
    x0 = o + (left + 0.12) * u
    d.line((x0, y2, x2, y2), fill=WHITE, width=round(w))
    d.ellipse((x0 - w / 2, y2 - w / 2, x0 + w / 2, y2 + w / 2), fill=WHITE)
    d.polygon([(o + left * u, y1), (o + (left + head) * u, y1 - head * 0.92 * u), (o + (left + head) * u, y1 + head * 0.92 * u)], fill=WHITE)
    return icon.resize((size, size), Image.BOX if small else Image.LANCZOS)


if __name__ == "__main__":
    assets, store = Path("src/Unclose/Assets"), Path("store")
    sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
    images = [draw(s) for s in sizes]
    images[-1].save(assets / "Unclose.ico", sizes=[(s, s) for s in sizes], append_images=images[:-1])
    images[-1].save(assets / "Unclose.png")
    images[-1].save("docs/icon.png")
    store.mkdir(exist_ok=True)
    draw(1024).save(store / "Logo.png")

    # The tile in the Store stands on a background of its own
    tile = Image.new("RGBA", (300, 300), (201, 211, 211, 255))
    logo = draw(220)
    tile.alpha_composite(logo, (40, 36))
    tile.convert("RGB").save(store / "Tile.png")
