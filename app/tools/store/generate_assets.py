"""Rasterize the existing original app glyph and generate listing-only artwork."""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess
import xml.etree.ElementTree as ET

from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[2]
ASSETS = ROOT / "store" / "assets"
ICON = ROOT / "src" / "SyntaxKeyboard.App" / "Resources" / "AppIcon"
FONT = ROOT / "src" / "SyntaxKeyboard.App" / "Resources" / "Fonts" / "OpenSans-Regular.ttf"
WORDMARK_SVG = ROOT / "src" / "SyntaxKeyboard.App" / "wwwroot" / "syntax-wordmark.svg"
GROUND, TEXT, MUTED, YELLOW = "#101113", "#f4f1e9", "#b6b5b3", "#ffc600"


def icon(size):
    scale = size * 4 / 456
    image = Image.new("RGB", (size * 4, size * 4), "#181818")
    draw = ImageDraw.Draw(image)

    def render(element, inherited=None):
        fill = element.get("fill", inherited)
        tag = element.tag.rsplit("}", 1)[-1]
        if tag in ("svg", "g"):
            for child in element:
                render(child, fill)
        elif tag == "rect":
            x, y = (float(element.get(key, 0)) * scale for key in ("x", "y"))
            width, height = (float(element.get(key, 0)) * scale for key in ("width", "height"))
            radius = float(element.get("rx", 0)) * scale
            draw.rounded_rectangle((x, y, x + width, y + height), radius, fill=fill)
        else:
            raise ValueError(f"Unsupported SVG element: {tag}. Update the renderer instead of silently omitting artwork.")
    for source in ("appicon.svg", "appiconfg.svg"):
        render(ET.parse(ICON / source).getroot())
    return image.resize((size, size), Image.Resampling.LANCZOS)


def text(draw, position, content, size, fill=TEXT):
    draw.multiline_text(position, content, font=ImageFont.truetype(str(FONT), size), fill=fill, spacing=12)


def wordmark_input(render):
    # Browser rasterization differs slightly between Edge versions, so the committed PNG is the
    # reproducible input; re-render it only when the SVG changes.
    path = ASSETS / "syntax-wordmark.png"
    source_hash = hashlib.sha256(WORDMARK_SVG.read_bytes().replace(b"\r\n", b"\n")).hexdigest()
    if render or not path.exists():
        subprocess.run(["node", str(Path(__file__).with_name("render_wordmark.mjs")), str(path)], check=True)
    else:
        manifest = ASSETS / "manifest.json"
        recorded = json.loads(manifest.read_text(encoding="utf-8")).get("brandWordmarkSourceSha256") if manifest.exists() else None
        if recorded != source_hash:
            raise ValueError(f"{WORDMARK_SVG.name} changed since {path.name} was rendered; rerun with --render-wordmark.")
    return path, source_hash


def generate(render_wordmark=False):
    outputs = {}
    ASSETS.mkdir(parents=True, exist_ok=True)
    wordmark_path, wordmark_hash = wordmark_input(render_wordmark)
    for name, size in [
        ("macos/app-icon-1024.png", 1024),
        ("macos/app-icon-512.png", 512),
        ("windows/app-tile-300.png", 300),
    ]:
        path = ASSETS / name
        path.parent.mkdir(parents=True, exist_ok=True)
        icon(size).save(path)
        outputs[name] = [size, size]
    hero = Image.new("RGB", (1920, 1080), GROUND)
    draw = ImageDraw.Draw(hero)
    with Image.open(wordmark_path) as source:
        wordmark = source.convert("RGBA")
        wordmark.thumbnail((400, 117), Image.Resampling.LANCZOS)
        hero.paste(wordmark, (112, 82), wordmark)
    text(draw, (540, 102), "Keyboard", 48)
    text(draw, (120, 254), "Your pad.\nYour shortcuts.", 104)
    text(draw, (125, 568), "Local profiles. Starter layouts. RGB lighting.", 32, MUTED)
    text(draw, (125, 634), "A local desktop companion for the Syntax W909.", 27, MUTED)
    hero.paste(icon(640), (1170, 95))
    hero.save(ASSETS / "windows" / "hero-1920x1080.png")
    outputs["windows/hero-1920x1080.png"] = [1920, 1080]
    # This optional promotional square has no title, as required by Store guidance.
    square = Image.new("RGB", (1080, 1080), GROUND)
    square.paste(icon(900), (90, 90))
    square.save(ASSETS / "windows" / "promotional-square-1080.png")
    outputs["windows/promotional-square-1080.png"] = [1080, 1080]
    for name, dimensions in outputs.items():
        with Image.open(ASSETS / name) as image:
            if list(image.size) != dimensions or image.mode != "RGB":
                raise ValueError(f"Invalid asset dimensions or color format: {name}")
    (ASSETS / "manifest.json").write_text(json.dumps({
        "artwork": outputs,
        "brandWordmark": "syntax-wordmark.png",
        "brandWordmarkSourceSha256": wordmark_hash,
        "source": "Existing original Resources/AppIcon SVGs; bundled Open Sans font. Official Syntax wordmark from the app's bundled SVG, used with the Syntax team's permission.",
        "screenshots": "Native Windows: windows/screenshots/provenance.json. Native Mac captures must be made on a Mac. shared-ui-previews are not Store screenshots.",
    }, indent=2) + "\n", encoding="utf-8")
    print(f"Generated and verified {len(outputs)} RGB listing assets in {ASSETS}")


def import_native(platform, directory):
    names = ["01-keyboard", "02-profiles", "03-gallery", "04-lighting", "05-app-switching"]
    output = ASSETS / platform / "screenshots"
    output.mkdir(parents=True, exist_ok=True)
    for name in names:
        source = directory / f"{name}.png"
        with Image.open(source) as image:
            width, height = image.size
            if platform == "macos":
                if (width, height) not in [(1280, 800), (1440, 900), (2560, 1600), (2880, 1800)]:
                    raise ValueError(f"{source}: capture at one of Apple's exact 16:10 Mac sizes; do not distort or pad it.")
            elif width < 1366 or height < 768 or width > 3840 or height > 2160:
                raise ValueError(f"{source}: Windows desktop captures must be between 1366x768 and 3840x2160.")
            image.convert("RGB").save(output / source.name)
    print(f"Imported {len(names)} native {platform} screenshots without cropping, overlays or resizing.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--native-platform", choices=["windows", "macos"])
    parser.add_argument("--native-directory", type=Path)
    parser.add_argument("--render-wordmark", action="store_true", help="re-rasterize syntax-wordmark.png with Edge after the SVG changes")
    args = parser.parse_args()
    if bool(args.native_platform) != bool(args.native_directory):
        parser.error("--native-platform and --native-directory must be used together")
    if args.native_platform:
        import_native(args.native_platform, args.native_directory)
    else:
        generate(args.render_wordmark)
