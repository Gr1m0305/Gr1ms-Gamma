"""Draws the app icon.

    python tools/make_assets.py        (needs Pillow: pip install pillow)

Writes src/Gr1msGamma.App/Assets/app.ico. The preview's sample photos are in Assets/Samples (see CREDITS.md there).
"""
import math
from pathlib import Path

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent.parent
ASSETS = ROOT / "src" / "Gr1msGamma.App" / "Assets"


def vgradient(size, top, bottom):
    w, h = size
    img = Image.new("RGB", size)
    d = ImageDraw.Draw(img)
    for y in range(h):
        t = y / max(1, h - 1)
        d.line([(0, y), (w, y)], fill=tuple(round(a + (b - a) * t) for a, b in zip(top, bottom)))
    return img


def icon():
    s = 256
    img = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    grad = vgradient((s, s), (124, 92, 255), (255, 181, 71)).convert("RGBA")
    mask = Image.new("L", (s, s), 0)
    ImageDraw.Draw(mask).rounded_rectangle((8, 8, s - 8, s - 8), radius=56, fill=255)
    img.paste(grad, (0, 0), mask)
    d = ImageDraw.Draw(img)
    # A half-lit circle: gamma lifting the dark half.
    d.ellipse((58, 58, 198, 198), outline=(255, 255, 255, 255), width=16)
    d.pieslice((58, 58, 198, 198), 90, 270, fill=(255, 255, 255, 255))
    for a in range(-60, 61, 30):  # rays on the bright side
        r = math.radians(a)
        x1, y1 = 128 + 88 * math.cos(r), 128 + 88 * math.sin(r)
        x2, y2 = 128 + 112 * math.cos(r), 128 + 112 * math.sin(r)
        d.line([(x1, y1), (x2, y2)], fill=(255, 255, 255, 255), width=12)
    return img


if __name__ == "__main__":
    icon().save(ASSETS / "app.ico", sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
    print("assets written to", ASSETS)
