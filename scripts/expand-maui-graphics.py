#!/usr/bin/env python3
"""Produce FamilyOS MAUI graphics under src/FamilyOS.Maui/Resources/.

1) Generates solid navy menu icons (Pillow)
2) Optionally writes embedded_*.json overlays
3) Builds AppIcon, Splash, and Brand logos from mobile/assets
"""
from __future__ import annotations

import base64
import json
import math
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
MAUI_RES = ROOT / "src" / "FamilyOS.Maui" / "Resources"
DATA_DIR = ROOT / "scripts" / "maui-graphics"
NAVY = (15, 23, 42, 255)
MENU_ICON = (69, 243, 255, 255)  # High-contrast cyan for dark Shell tab bar
SIZE = 128
# Android drawable names: lowercase, letters, digits, underscore only — no hyphens.
HEADER_WORDMARK = "familyos_wordmark.png"


def ensure_pillow():
    try:
        from PIL import Image  # noqa: F401
        return
    except ImportError:
        pass
    import subprocess

    subprocess.check_call([sys.executable, "-m", "pip", "install", "pillow", "-q"])
    try:
        from PIL import Image  # noqa: F401
    except ImportError:
        subprocess.check_call(
            [sys.executable, "-m", "pip", "install", "--break-system-packages", "pillow", "-q"]
        )


def blank():
    from PIL import Image

    return Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))


def generate_menu_icons() -> int:
    """Always write high-contrast cyan menu icons so Shell tab chrome is visible on the dark navigation surface."""
    ensure_pillow()
    from PIL import Image, ImageDraw

    menu_dir = MAUI_RES / "Images"
    menu_dir.mkdir(parents=True, exist_ok=True)
    written = 0

    def save(name: str, im):
        nonlocal written
        dest = menu_dir / name
        im.save(dest, "PNG", optimize=True)
        written += 1
        print(f"  menu {dest.relative_to(ROOT)} ({dest.stat().st_size}b)")

    # home — consistent rounded, outlined navigation glyph
    im = blank(); d = ImageDraw.Draw(im)
    d.line([(18, 60), (64, 22), (110, 60)], fill=MENU_ICON, width=7, joint="curve")
    d.line([(30, 52), (30, 104), (98, 104), (98, 52)], fill=MENU_ICON, width=7, joint="curve")
    d.rounded_rectangle([52, 72, 76, 104], radius=4, outline=MENU_ICON, width=6)
    save("menu_home.png", im)

    # tasks
    im = blank(); d = ImageDraw.Draw(im)
    d.rounded_rectangle([28, 24, 100, 104], radius=10, outline=MENU_ICON, width=6)
    d.line([(44, 48), (56, 60), (76, 40)], fill=MENU_ICON, width=6)
    d.line([(44, 72), (80, 72)], fill=MENU_ICON, width=6)
    d.line([(44, 88), (70, 88)], fill=MENU_ICON, width=6)
    save("menu_tasks.png", im)

    # calendar
    im = blank(); d = ImageDraw.Draw(im)
    d.rounded_rectangle([28, 32, 100, 104], radius=10, outline=MENU_ICON, width=6)
    d.rectangle([28, 32, 100, 52], fill=MENU_ICON)
    d.line([(48, 22), (48, 42)], fill=MENU_ICON, width=6)
    d.line([(80, 22), (80, 42)], fill=MENU_ICON, width=6)
    for x, y in [(44, 68), (64, 68), (84, 68), (44, 86), (64, 86)]:
        d.ellipse([x - 4, y - 4, x + 4, y + 4], fill=MENU_ICON)
    save("menu_calendar.png", im)

    # family — three connected people, readable at tab-bar size
    im = blank(); d = ImageDraw.Draw(im)
    d.ellipse([47, 18, 81, 52], outline=MENU_ICON, width=6)
    d.ellipse([14, 38, 44, 68], outline=MENU_ICON, width=5)
    d.ellipse([84, 38, 114, 68], outline=MENU_ICON, width=5)
    d.arc([34, 54, 94, 118], 195, 345, fill=MENU_ICON, width=7)
    d.arc([2, 67, 56, 119], 200, 340, fill=MENU_ICON, width=6)
    d.arc([72, 67, 126, 119], 200, 340, fill=MENU_ICON, width=6)
    save("menu_family.png", im)

    # more
    im = blank(); d = ImageDraw.Draw(im)
    for x in (36, 64, 92):
        d.ellipse([x - 10, 54, x + 10, 74], fill=MENU_ICON)
    save("menu_more.png", im)

    # requests
    im = blank(); d = ImageDraw.Draw(im)
    d.rounded_rectangle([24, 28, 104, 84], radius=14, outline=MENU_ICON, width=6)
    d.polygon([(48, 84), (40, 108), (68, 84)], fill=MENU_ICON)
    save("menu_requests.png", im)

    # meals
    im = blank(); d = ImageDraw.Draw(im)
    d.ellipse([28, 40, 100, 100], outline=MENU_ICON, width=6)
    d.arc([40, 28, 88, 60], 0, 180, fill=MENU_ICON, width=5)
    save("menu_meals.png", im)

    # chat
    im = blank(); d = ImageDraw.Draw(im)
    d.rounded_rectangle([24, 30, 100, 82], radius=12, outline=MENU_ICON, width=6)
    d.rounded_rectangle([40, 58, 104, 100], radius=12, outline=MENU_ICON, width=5)
    save("menu_chat.png", im)

    # notifications
    im = blank(); d = ImageDraw.Draw(im)
    d.arc([36, 28, 92, 88], 0, 180, fill=MENU_ICON, width=6)
    d.line([(36, 70), (92, 70)], fill=MENU_ICON, width=6)
    d.ellipse([56, 88, 72, 104], outline=MENU_ICON, width=5)
    save("menu_notifications.png", im)

    # settings
    im = blank(); d = ImageDraw.Draw(im)
    d.ellipse([40, 40, 88, 88], outline=MENU_ICON, width=8)
    d.ellipse([54, 54, 74, 74], fill=MENU_ICON)
    for ang in range(0, 360, 45):
        a = math.radians(ang)
        x1, y1 = 64 + 34 * math.cos(a), 64 + 34 * math.sin(a)
        x2, y2 = 64 + 48 * math.cos(a), 64 + 48 * math.sin(a)
        d.line([(x1, y1), (x2, y2)], fill=MENU_ICON, width=8)
    save("menu_settings.png", im)

    # outcomes
    im = blank(); d = ImageDraw.Draw(im)
    pts = []
    for i in range(5):
        a = math.radians(-90 + i * 72)
        pts.append((64 + 40 * math.cos(a), 64 + 40 * math.sin(a)))
        a2 = math.radians(-90 + i * 72 + 36)
        pts.append((64 + 18 * math.cos(a2), 64 + 18 * math.sin(a2)))
    d.polygon(pts, fill=MENU_ICON)
    save("menu_outcomes.png", im)

    # gallery
    im = blank(); d = ImageDraw.Draw(im)
    d.rounded_rectangle([24, 32, 104, 100], radius=10, outline=MENU_ICON, width=6)
    d.ellipse([40, 48, 60, 68], outline=MENU_ICON, width=4)
    d.polygon([(48, 92), (72, 60), (100, 92)], fill=MENU_ICON)
    save("menu_gallery.png", im)

    # map pin
    im = blank(); d = ImageDraw.Draw(im)
    d.arc([30, 14, 98, 88], 180, 360, fill=MENU_ICON, width=7)
    d.line([(30, 51), (64, 112), (98, 51)], fill=MENU_ICON, width=7, joint="curve")
    d.ellipse([48, 32, 80, 64], outline=MENU_ICON, width=6)
    d.ellipse([59, 43, 69, 53], fill=MENU_ICON)
    save("menu_map.png", im)

    # finance — wallet with a distinct cash clasp, legible at 24dp
    im = blank(); d = ImageDraw.Draw(im)
    d.rounded_rectangle([16, 34, 112, 102], radius=12, outline=MENU_ICON, width=7)
    d.line([(25, 48), (103, 48)], fill=MENU_ICON, width=6)
    d.rounded_rectangle([70, 55, 116, 84], radius=8, outline=MENU_ICON, width=6)
    d.ellipse([82, 64, 94, 76], fill=MENU_ICON)
    d.line([(28, 24), (92, 24)], fill=MENU_ICON, width=6)
    save("menu_finance.png", im)

    # shopping
    im = blank(); d = ImageDraw.Draw(im)
    d.line([(28, 36), (40, 36), (52, 80), (96, 80)], fill=MENU_ICON, width=6)
    d.line([(52, 80), (52, 48), (100, 48), (96, 80)], fill=MENU_ICON, width=6)
    d.ellipse([56, 92, 68, 104], fill=MENU_ICON)
    d.ellipse([84, 92, 96, 104], fill=MENU_ICON)
    save("menu_shopping.png", im)

    return written


def write_embedded() -> int:
    files = sorted(DATA_DIR.glob("embedded_*.json"))
    count = 0
    for fp in files:
        try:
            data = json.loads(fp.read_text())
        except Exception as ex:
            print(f"  skip {fp.name}: {ex}")
            continue
        if not isinstance(data, dict):
            continue
        for rel, b64 in data.items():
            if not isinstance(rel, str) or "/" not in rel or not isinstance(b64, str):
                continue
            # Never write hyphenated Android resource names.
            if "-" in Path(rel).name:
                print(f"  skip invalid android name {rel}")
                continue
            try:
                raw = base64.b64decode(b64)
            except Exception:
                continue
            if len(raw) < 50:
                continue
            dest = MAUI_RES / rel
            dest.parent.mkdir(parents=True, exist_ok=True)
            dest.write_bytes(raw)
            count += 1
            print(f"  embedded {dest.relative_to(ROOT)} ({dest.stat().st_size}b)")
    return count


def find_src(*candidates: str) -> Path | None:
    for c in candidates:
        p = ROOT / c
        if p.is_file() and p.stat().st_size > 100:
            return p
    return None


def fit_logo(logo, size: int, ratio: float, background):
    from PIL import Image

    out = Image.new("RGBA", (size, size), background)
    logo = logo.copy()
    logo.thumbnail((max(1, int(size * ratio)), max(1, int(size * ratio))), Image.Resampling.LANCZOS)
    out.alpha_composite(logo, ((size - logo.width) // 2, (size - logo.height) // 2))
    return out


def build_from_mobile() -> int:
    ensure_pillow()
    from PIL import Image

    written = 0
    icon_path = find_src(
        "mobile/assets/brand/icon-app-1024.png",
        "mobile/assets/icon.png",
        "mobile/assets/brand/play-icon-512.png",
    )
    # Android adaptive foreground must be the mark-only asset, not the full
    # square app icon. Layering the full icon over itself creates a doubled mark.
    foreground_path = find_src(
        "mobile/assets/adaptive-icon.png",
        "mobile/assets/brand/icon-mark-48.png",
        "mobile/assets/brand/icon-app-1024.png",
        "mobile/assets/icon.png",
        "mobile/assets/brand/play-icon-512.png",
    )
    splash_path = find_src(
        "mobile/assets/splash-icon.png",
        "mobile/assets/brand/icon-app-1024.png",
        "mobile/assets/icon.png",
    )
    mark_path = find_src("mobile/assets/brand/icon-mark-48.png")
    word_navy = find_src("mobile/assets/brand/logo-wordmark-navy.png")
    word_black = find_src("mobile/assets/brand/logo-wordmark-black.png")
    lockup = find_src("mobile/assets/brand/logo-lockup-light.png")

    icon = Image.open(icon_path).convert("RGBA") if icon_path else None
    foreground = Image.open(foreground_path).convert("RGBA") if foreground_path else icon
    splash_src = Image.open(splash_path).convert("RGBA") if splash_path else icon

    appicon_dir = MAUI_RES / "AppIcon"
    splash_dir = MAUI_RES / "Splash"
    brand_dir = MAUI_RES / "Images" / "Brand"
    images_dir = MAUI_RES / "Images"
    appicon_dir.mkdir(parents=True, exist_ok=True)
    splash_dir.mkdir(parents=True, exist_ok=True)
    brand_dir.mkdir(parents=True, exist_ok=True)
    images_dir.mkdir(parents=True, exist_ok=True)

    # Remove any legacy hyphenated wordmark that breaks Android Resizetizer.
    legacy = images_dir / "familyos-wordmark.png"
    if legacy.is_file():
        legacy.unlink()
        print("  removed legacy familyos-wordmark.png")

    # MAUI combines these two layers for adaptive launcher icons. Keep the
    # background mark-free; the symbol belongs only in the foreground layer.
    Image.new("RGB", (1024, 1024), NAVY[:3]).save(appicon_dir / "appicon.png", optimize=True)
    if foreground is not None:
        fit_logo(foreground, 1024, 0.72, (0, 0, 0, 0)).save(
            appicon_dir / "appicon_foreground.png", optimize=True
        )
        print("  AppIcon foreground from", foreground_path)
    else:
        Image.new("RGBA", (1024, 1024), (0, 0, 0, 0)).save(
            appicon_dir / "appicon_foreground.png", optimize=True
        )
        print("  AppIcon transparent foreground placeholder")
    written += 2

    # MAUI's current Android package did not contain launcher mipmap resources,
    # even though the MauiIcon source files existed. Generate native Android
    # launcher resources explicitly and point the manifest at them.
    android_res = ROOT / "src" / "FamilyOS.Maui" / "Platforms" / "Android" / "Resources"
    adaptive_dir = android_res / "mipmap-anydpi-v26"
    foreground_dir = android_res / "drawable-nodpi"
    values_dir = android_res / "values"
    adaptive_dir.mkdir(parents=True, exist_ok=True)
    foreground_dir.mkdir(parents=True, exist_ok=True)
    values_dir.mkdir(parents=True, exist_ok=True)

    launcher_foreground = Image.open(appicon_dir / "appicon_foreground.png").convert("RGBA")
    launcher_foreground.save(foreground_dir / "familyos_launcher_foreground.png", optimize=True)
    (adaptive_dir / "familyos_launcher.xml").write_text(
        '<?xml version="1.0" encoding="utf-8"?>\n'
        '<adaptive-icon xmlns:android="http://schemas.android.com/apk/res/android">\n'
        '    <background android:drawable="@color/familyos_launcher_background" />\n'
        '    <foreground android:drawable="@drawable/familyos_launcher_foreground" />\n'
        '</adaptive-icon>\n',
        encoding="utf-8",
    )
    (values_dir / "familyos_launcher_colors.xml").write_text(
        '<?xml version="1.0" encoding="utf-8"?>\n'
        '<resources><color name="familyos_launcher_background">#0F172A</color></resources>\n',
        encoding="utf-8",
    )

    # Pre-Android 8 devices require density-specific raster launcher icons.
    launcher_background = Image.new("RGBA", (1024, 1024), NAVY)
    launcher_background.alpha_composite(launcher_foreground)
    for density, pixels in (("mdpi", 48), ("hdpi", 72), ("xhdpi", 96), ("xxhdpi", 144), ("xxxhdpi", 192)):
        density_dir = android_res / f"mipmap-{density}"
        density_dir.mkdir(parents=True, exist_ok=True)
        launcher_background.resize((pixels, pixels), Image.Resampling.LANCZOS).save(
            density_dir / "familyos_launcher.png", optimize=True
        )
    written += 8
    print("  Native Android adaptive + legacy launcher icons ready")

    if splash_src is not None:
        fit_logo(splash_src, 512, 0.55, (0, 0, 0, 0)).save(splash_dir / "splash.png", optimize=True)
    else:
        Image.new("RGBA", (512, 512), (0, 0, 0, 0)).save(splash_dir / "splash.png")
    written += 1
    print("  Splash ready")

    # Firebase/Android status-bar notifications require a dedicated monochrome
    # silhouette. A launcher icon is full-colour and must not be used here.
    notification_source = find_src(
        "mobile/assets/adaptive-icon.png",
        "mobile/assets/brand/icon-mark-48.png",
    )
    if notification_source is None:
        raise RuntimeError("Required FamilyOS notification mark is missing")

    notification_mark = Image.open(notification_source).convert("RGBA")
    alpha = notification_mark.getchannel("A")
    if alpha.getextrema() == (255, 255):
        # Opaque source: remove only edge-connected background pixels before
        # turning the remaining mark into Android's required white glyph.
        from collections import deque
        source_pixels = notification_mark.load()
        width, height = notification_mark.size
        corners = [source_pixels[0, 0], source_pixels[width - 1, 0], source_pixels[0, height - 1], source_pixels[width - 1, height - 1]]
        background_rgb = tuple(sum(pixel[channel] for pixel in corners) // 4 for channel in range(3))
        background = [[False] * width for _ in range(height)]
        queue = deque(
            [(x, 0) for x in range(width)] + [(x, height - 1) for x in range(width)]
            + [(0, y) for y in range(height)] + [(width - 1, y) for y in range(height)]
        )
        while queue:
            x, y = queue.popleft()
            if x < 0 or y < 0 or x >= width or y >= height or background[y][x]:
                continue
            pixel = source_pixels[x, y]
            if sum(abs(pixel[channel] - background_rgb[channel]) for channel in range(3)) <= 75:
                background[y][x] = True
                queue.extend(((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)))
        alpha = Image.new("L", notification_mark.size, 0)
        alpha_pixels = alpha.load()
        for y in range(height):
            for x in range(width):
                if not background[y][x]:
                    alpha_pixels[x, y] = 255

    notification_glyph = Image.new("RGBA", notification_mark.size, (255, 255, 255, 0))
    notification_glyph.putalpha(alpha)
    notification_glyph.thumbnail((72, 72), Image.Resampling.LANCZOS)
    notification_canvas = Image.new("RGBA", (96, 96), (0, 0, 0, 0))
    notification_canvas.alpha_composite(
        notification_glyph,
        ((96 - notification_glyph.width) // 2, (96 - notification_glyph.height) // 2),
    )
    notification_canvas.save(images_dir / "familyos_notification.png", optimize=True)
    # Android native notification builders resolve Resource.Drawable identifiers
    # from Platforms/Android/Resources/drawable, not MAUI's generated image set.
    android_drawable_dir = ROOT / "src" / "FamilyOS.Maui" / "Platforms" / "Android" / "Resources" / "drawable"
    android_drawable_dir.mkdir(parents=True, exist_ok=True)
    notification_canvas.save(android_drawable_dir / "familyos_notification.png", optimize=True)
    written += 1
    print(f"  Notification glyph from {notification_source}")

    mark = Image.open(mark_path).convert("RGBA") if mark_path else (icon.copy() if icon else None)
    if mark is not None:
        m = mark.copy()
        m.thumbnail((96, 96), Image.Resampling.LANCZOS)
        canvas = Image.new("RGBA", (96, 96), (0, 0, 0, 0))
        canvas.alpha_composite(m, ((96 - m.width) // 2, (96 - m.height) // 2))
        canvas.save(brand_dir / "logo_mark.png", optimize=True)
        written += 1

    for dest_name, src in (
        ("logo_wordmark.png", word_navy or word_black),
        ("logo_wordmark_on_dark.png", lockup or word_black or word_navy),
        ("logo_lockup.png", lockup or word_navy),
    ):
        if not src:
            continue
        im = Image.open(src).convert("RGBA")
        im.thumbnail((480, 120), Image.Resampling.LANCZOS)
        im.save(brand_dir / dest_name, optimize=True)
        written += 1
        print(f"  Brand {dest_name} from {src}")

    # AppShell TitleView needs a wordmark-only asset. Using the full lockup
    # repeats the app symbol beside the wordmark in the header.
    header_src = word_navy or word_black
    if header_src is None:
        raise RuntimeError("Required wordmark-only source is missing under mobile/assets/brand")
    header_image = Image.open(header_src).convert("RGBA")
    # Recolor the wordmark white while preserving its alpha; remove any solid
    # edge-connected source background so it sits cleanly on HeroSurface.
    pixels = header_image.load()
    width, height = header_image.size
    corners = [pixels[0, 0], pixels[width - 1, 0], pixels[0, height - 1], pixels[width - 1, height - 1]]
    bg = tuple(sum(pixel[channel] for pixel in corners) // 4 for channel in range(3))
    tolerance = 90 if sum(bg) > 400 else 55
    from collections import deque
    background = [[False] * width for _ in range(height)]
    queue = deque(
        [(x, 0) for x in range(width)] +
        [(x, height - 1) for x in range(width)] +
        [(0, y) for y in range(height)] +
        [(width - 1, y) for y in range(height)]
    )
    while queue:
        x, y = queue.popleft()
        if x < 0 or y < 0 or x >= width or y >= height or background[y][x]:
            continue
        red, green, blue, alpha = pixels[x, y]
        if alpha < 8 or sum(abs(value - bg[index]) for index, value in enumerate((red, green, blue))) <= tolerance:
            background[y][x] = True
            queue.extend(((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)))
    white_wordmark = Image.new("RGBA", header_image.size, (0, 0, 0, 0))
    output_pixels = white_wordmark.load()
    for y in range(height):
        for x in range(width):
            if background[y][x]:
                continue
            alpha = pixels[x, y][3]
            if alpha:
                output_pixels[x, y] = (255, 255, 255, alpha)
    bounds = white_wordmark.getbbox()
    if not bounds:
        raise RuntimeError(f"Wordmark processing produced an empty image: {header_src}")
    white_wordmark = white_wordmark.crop(bounds)
    white_wordmark.thumbnail((480, 120), Image.Resampling.LANCZOS)
    header_logo = images_dir / HEADER_WORDMARK
    white_wordmark.save(header_logo, optimize=True)
    written += 1
    print(f"  Header wordmark {header_logo.relative_to(ROOT)} from {header_src}")

    return written


def main() -> int:
    MAUI_RES.mkdir(parents=True, exist_ok=True)
    n_menu = generate_menu_icons()
    n_embed = write_embedded()
    n_mobile = build_from_mobile()
    total = n_menu + n_embed + n_mobile
    appicon = MAUI_RES / "AppIcon" / "appicon.png"
    splash = MAUI_RES / "Splash" / "splash.png"
    header_logo = MAUI_RES / "Images" / HEADER_WORDMARK
    if not appicon.is_file() or not splash.is_file() or not header_logo.is_file():
        print("::error::MAUI AppIcon/Splash/header logo missing after expand", file=sys.stderr)
        return 1
    print(f"MAUI graphics ready ({total} files written)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
