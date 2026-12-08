"""Generates the Windows tray icons in Platforms/Windows/Tray. Needs Pillow (see tools/store/requirements.txt)."""
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[1]
FONT = ROOT / "src" / "SyntaxKeyboard.App" / "Resources" / "Fonts" / "OpenSans-Regular.ttf"
OUT = ROOT / "src" / "SyntaxKeyboard.App" / "Platforms" / "Windows" / "Tray"
SIZES = [16, 20, 24, 32, 40, 48, 64]
SCALE = 8
YELLOW, GRAY, OUTLINE, INK = "#ffc600", "#a3a5aa", "#86888d", "#181818"


def render(size, fill, label):
    big = size * SCALE
    image = Image.new("RGBA", (big, big), (0, 0, 0, 0))
    draw = ImageDraw.Draw(image)
    inset = max(1, round(size * 0.04)) * SCALE
    box = (inset, inset, big - inset - 1, big - inset - 1)
    radius = round(big * 0.22)
    if label is None:
        width = max(2, round(size * 0.1)) * SCALE
        draw.rounded_rectangle(box, radius, outline=OUTLINE, width=width)
        dash = round(big * 0.22)
        draw.rounded_rectangle((big / 2 - dash, big / 2 - width / 2, big / 2 + dash, big / 2 + width / 2), width / 2, fill=OUTLINE)
    else:
        draw.rounded_rectangle(box, radius, fill=fill)
        font = ImageFont.truetype(str(FONT), round(big * 0.8))
        draw.text((big / 2, big / 2 + big * 0.02), label, font=font, fill=INK, anchor="mm",
                  stroke_width=round(big * 0.045), stroke_fill=INK)
    return image.resize((size, size), Image.Resampling.LANCZOS)


def save(name, fill, label):
    images = [render(size, fill, label) for size in SIZES]
    images[-1].save(OUT / f"{name}.ico", sizes=[(s, s) for s in SIZES], append_images=images[:-1])


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    for slot in ("1", "2"):
        save(f"slot{slot}", YELLOW, slot)
        save(f"slot{slot}-paused", GRAY, slot)
    save("offline", None, None)


if __name__ == "__main__":
    main()
