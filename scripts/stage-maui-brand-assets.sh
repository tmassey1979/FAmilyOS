#!/usr/bin/env bash
# Stage and optimize FamilyOS brand assets for .NET MAUI AppIcon + Splash + menu icons.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
APPICON_DIR="$ROOT/src/FamilyOS.Maui/Resources/AppIcon"
SPLASH_DIR="$ROOT/src/FamilyOS.Maui/Resources/Splash"
IMAGE_DIR="$ROOT/src/FamilyOS.Maui/Resources/Images"
mkdir -p "$APPICON_DIR" "$SPLASH_DIR" "$IMAGE_DIR"

ensure_pillow() {
  if python3 -c "from PIL import Image" 2>/dev/null; then
    return 0
  fi
  echo "Installing Pillow…"
  python3 -m pip install --user --upgrade pip -q || true
  if python3 -m pip install --user pillow -q 2>/dev/null; then
    return 0
  fi
  if python3 -m pip install --break-system-packages pillow -q 2>/dev/null; then
    return 0
  fi
  if command -v apt-get >/dev/null 2>&1; then
    sudo apt-get update -qq && sudo apt-get install -y -qq python3-pil && return 0
  fi
  echo "::error::Could not install Pillow (python3-pil)"
  return 1
}

ensure_pillow

# ---------------------------------------------------------------------------
# Header wordmark for dark Shell chrome (#070B14)
# Prefer light-lockup (dark ink on beige). Fall back to navy/black boards.
# Flood-fill from corners removes the solid studio background so the header
# never shows a white/black rectangle behind the mark.
# ---------------------------------------------------------------------------
WORDMARK_OUT="$IMAGE_DIR/familyos_wordmark.png"
WORDMARK_CANDIDATES=(
  "$ROOT/mobile/assets/brand/logo-lockup-light.png"
  "$ROOT/mobile/assets/brand/logo-wordmark-navy.png"
  "$ROOT/mobile/assets/brand/logo-wordmark-black.png"
)
WORDMARK_SRC=""
for c in "${WORDMARK_CANDIDATES[@]}"; do
  if [[ -s "$c" ]]; then
    WORDMARK_SRC="$c"
    break
  fi
done
if [[ -z "$WORDMARK_SRC" ]]; then
  echo "::error::No FamilyOS wordmark source found under mobile/assets/brand"
  exit 1
fi

python3 - "$WORDMARK_SRC" "$WORDMARK_OUT" <<'PY'
"""Flood-fill background removal → white ink on full transparency."""
import sys
from collections import deque
from pathlib import Path

from PIL import Image

src_path = Path(sys.argv[1])
out_path = Path(sys.argv[2])
im = Image.open(src_path).convert("RGBA")
w, h = im.size
pixels = im.load()

# Sample corner median as background color.
corners = [pixels[0, 0], pixels[w - 1, 0], pixels[0, h - 1], pixels[w - 1, h - 1]]
bg_r = sum(c[0] for c in corners) // 4
bg_g = sum(c[1] for c in corners) // 4
bg_b = sum(c[2] for c in corners) // 4

def color_dist(r, g, b):
    return abs(r - bg_r) + abs(g - bg_g) + abs(b - bg_b)

# Tolerance: light boards ~ beige; navy/black boards need matching dark bg.
tolerance = 90 if (bg_r + bg_g + bg_b) > 400 else 55

# Flood-fill from edges: mark all background-connected pixels.
is_bg = [[False] * w for _ in range(h)]
q = deque()
for x in range(w):
    q.append((x, 0))
    q.append((x, h - 1))
for y in range(h):
    q.append((0, y))
    q.append((w - 1, y))

while q:
    x, y = q.popleft()
    if x < 0 or y < 0 or x >= w or y >= h or is_bg[y][x]:
        continue
    r, g, b, a = pixels[x, y]
    if a < 8 or color_dist(r, g, b) <= tolerance:
        is_bg[y][x] = True
        q.append((x + 1, y))
        q.append((x - 1, y))
        q.append((x, y + 1))
        q.append((x, y - 1))

# Emit white ink; alpha from contrast vs background (keeps AA soft edges).
out = Image.new("RGBA", (w, h), (0, 0, 0, 0))
dst = out.load()
bg_is_light = (bg_r + bg_g + bg_b) > 400

for y in range(h):
    for x in range(w):
        if is_bg[y][x]:
            continue
        r, g, b, a = pixels[x, y]
        if a < 8:
            continue
        lum = 0.299 * r + 0.587 * g + 0.114 * b
        if bg_is_light:
            # Dark ink on light board → white, strength from darkness.
            strength = max(0.0, min(1.0, (220 - lum) / 220))
        else:
            # Light/colored mark on dark board → white, strength from lightness.
            strength = max(0.0, min(1.0, (lum - 40) / 200))
        if strength < 0.12:
            # Near-bg fringe inside the mark region — treat as transparent.
            if color_dist(r, g, b) <= tolerance + 25:
                continue
            strength = 0.12
        alpha = int(min(255, max(a, 180) * strength))
        if alpha < 12:
            continue
        dst[x, y] = (255, 255, 255, alpha)

bbox = out.getbbox()
if not bbox:
    raise SystemExit("::error::Wordmark processing produced an empty image — check source contrast")
pad = 6
left = max(0, bbox[0] - pad)
top = max(0, bbox[1] - pad)
right = min(w, bbox[2] + pad)
bottom = min(h, bbox[3] + pad)
out = out.crop((left, top, right, bottom))

# ~320px height for sharp @3x/@4x header (displayed ~44dp).
max_h = 320
if out.height > max_h:
    scale = max_h / out.height
    out = out.resize((max(1, int(out.width * scale)), max_h), Image.Resampling.LANCZOS)

out_path.parent.mkdir(parents=True, exist_ok=True)
out.save(out_path, format="PNG", optimize=True)
print(
    f"wrote header wordmark {out_path} ({out.size[0]}x{out.size[1]}, {out_path.stat().st_size} bytes) "
    f"from {src_path.name} bg=({bg_r},{bg_g},{bg_b}) tol={tolerance}"
)
PY

python3 - "$WORDMARK_OUT" <<'PY'
import sys
from pathlib import Path
from PIL import Image
path = Path(sys.argv[1])
if not path.is_file() or path.stat().st_size < 100:
    raise SystemExit(f"::error::FamilyOS header logo was not staged: {path}")
data = path.read_bytes()
if data[:8] != b"\x89PNG\r\n\x1a\n":
    raise SystemExit(f"::error::FamilyOS header logo is not a PNG: {path}")
im = Image.open(path).convert("RGBA")
# Reject fully-opaque canvases (failed bg removal).
opaque = sum(1 for p in im.getdata() if p[3] > 250)
total = im.width * im.height
if opaque / max(1, total) > 0.92:
    raise SystemExit(f"::error::Header logo still looks opaque ({opaque}/{total}) — bg not removed")
print(f"validated header logo: {path} ({im.size[0]}x{im.size[1]}, {path.stat().st_size} bytes, opaque={opaque}/{total})")
PY

ICON_SIZE=1024
SPLASH_SIZE=512
ICON_LOGO_RATIO=0.72
SPLASH_LOGO_RATIO=0.55
NAVY="#0F172A"

ICON_SRC="$ROOT/mobile/assets/icon.png"
SPLASH_SRC="$ROOT/mobile/assets/splash-icon.png"

for source in "$ICON_SRC" "$SPLASH_SRC"; do
  if [[ ! -s "$source" ]]; then
    echo "::error::Required mobile brand asset is missing: $source"
    exit 1
  fi
done

echo "ICON_SRC=${ICON_SRC:-<none>}"
echo "SPLASH_SRC=${SPLASH_SRC:-<none>}"

python3 - "${ICON_SRC:-}" "${SPLASH_SRC:-}" "$APPICON_DIR" "$SPLASH_DIR" "$ICON_SIZE" "$SPLASH_SIZE" \
  "$ICON_LOGO_RATIO" "$SPLASH_LOGO_RATIO" "$NAVY" <<'PY'
import sys
from pathlib import Path

from PIL import Image

icon_src, splash_src, appicon_dir, splash_dir = sys.argv[1:5]
icon_size, splash_size = int(sys.argv[5]), int(sys.argv[6])
icon_ratio, splash_ratio = float(sys.argv[7]), float(sys.argv[8])
navy_hex = sys.argv[9].lstrip("#")
navy = tuple(int(navy_hex[i:i+2], 16) for i in (0, 2, 4)) + (255,)

def load(path: str):
    if not path:
        return None
    p = Path(path)
    if not p.is_file():
        return None
    return Image.open(p).convert("RGBA")

def fit_logo(logo, canvas, ratio, background):
    out = Image.new("RGBA", (canvas, canvas), background)
    target = max(1, int(canvas * ratio))
    logo = logo.copy()
    logo.thumbnail((target, target), Image.Resampling.LANCZOS)
    x = (canvas - logo.width) // 2
    y = (canvas - logo.height) // 2
    out.alpha_composite(logo, (x, y))
    return out

def save_png(im, path, *, flatten_navy=False):
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    if flatten_navy:
        bg = Image.new("RGB", im.size, navy[:3])
        if im.mode == "RGBA":
            bg.paste(im, mask=im.split()[-1])
        else:
            bg.paste(im)
        bg.save(path, format="PNG", optimize=True)
    else:
        im.save(path, format="PNG", optimize=True)
    print(f"wrote {path} ({path.stat().st_size} bytes, {im.size[0]}x{im.size[1]})")

def solid(canvas):
    return Image.new("RGBA", (canvas, canvas), navy)

logo_icon = load(icon_src)
logo_splash = load(splash_src) or logo_icon

appicon_path = Path(appicon_dir) / "appicon.png"
fg_path = Path(appicon_dir) / "appicon_foreground.png"

if logo_icon is not None:
    full = fit_logo(logo_icon, icon_size, ratio=0.92, background=navy)
    save_png(full, appicon_path, flatten_navy=True)
    fg = fit_logo(logo_icon, icon_size, ratio=icon_ratio, background=(0, 0, 0, 0))
    save_png(fg, fg_path, flatten_navy=False)
else:
    save_png(solid(icon_size), appicon_path, flatten_navy=True)
    save_png(solid(icon_size), fg_path, flatten_navy=False)
    print("::warning::No brand icon source; navy placeholders used")

splash_path = Path(splash_dir) / "splash.png"
if logo_splash is not None:
    splash = fit_logo(logo_splash, splash_size, ratio=splash_ratio, background=(0, 0, 0, 0))
    save_png(splash, splash_path, flatten_navy=False)
else:
    mark = Image.new("RGBA", (splash_size, splash_size), (0, 0, 0, 0))
    save_png(mark, splash_path, flatten_navy=False)
    print("::warning::No splash source; empty transparent splash (navy Color only)")
PY

python3 - "$APPICON_DIR/appicon.png" "$APPICON_DIR/appicon_foreground.png" "$SPLASH_DIR/splash.png" <<'PY'
import struct
import sys
from pathlib import Path

for raw in sys.argv[1:]:
    path = Path(raw)
    if not path.is_file() or path.stat().st_size < 100:
        raise SystemExit(f"::error::MAUI brand asset was not generated: {path}")
    data = path.read_bytes()
    if data[:8] != b"\x89PNG\r\n\x1a\n":
        raise SystemExit(f"::error::MAUI brand asset is not a PNG: {path}")
    width, height = struct.unpack(">II", data[16:24])
    print(f"validated {path} ({width}x{height}, {len(data)} bytes)")
PY


# AndroidManifest.xml explicitly references @mipmap/familyos_launcher. MAUI's
# MauiIcon pipeline does not reliably emit this custom name in CI, so stage the
# adaptive icon and legacy density resources from the exact foreground used by
# the app icon before dotnet publish runs.
ANDROID_RES="$ROOT/src/FamilyOS.Maui/Platforms/Android/Resources"
ADAPTIVE_DIR="$ANDROID_RES/mipmap-anydpi-v26"
FOREGROUND_DIR="$ANDROID_RES/drawable-nodpi"
VALUES_DIR="$ANDROID_RES/values"
mkdir -p "$ADAPTIVE_DIR" "$FOREGROUND_DIR" "$VALUES_DIR"

cp "$APPICON_DIR/appicon_foreground.png" "$FOREGROUND_DIR/familyos_launcher_foreground.png"

cat > "$ADAPTIVE_DIR/familyos_launcher.xml" <<'XML'
<?xml version="1.0" encoding="utf-8"?>
<adaptive-icon xmlns:android="http://schemas.android.com/apk/res/android">
    <background android:drawable="@color/familyos_launcher_background" />
    <foreground android:drawable="@drawable/familyos_launcher_foreground" />
</adaptive-icon>
XML

cat > "$VALUES_DIR/familyos_launcher_colors.xml" <<'XML'
<?xml version="1.0" encoding="utf-8"?>
<resources>
    <color name="familyos_launcher_background">#0F172A</color>
</resources>
XML

python3 - "$APPICON_DIR/appicon_foreground.png" "$ANDROID_RES" <<'PY'
import sys
from pathlib import Path
from PIL import Image

foreground_path = Path(sys.argv[1])
android_res = Path(sys.argv[2])
foreground = Image.open(foreground_path).convert("RGBA")
background = Image.new("RGBA", foreground.size, (15, 23, 42, 255))
launcher = Image.alpha_composite(background, foreground)

# Android 7 and earlier use density-specific raster launcher resources.
for density, pixels in (("mdpi", 48), ("hdpi", 72), ("xhdpi", 96), ("xxhdpi", 144), ("xxxhdpi", 192)):
    density_dir = android_res / f"mipmap-{density}"
    density_dir.mkdir(parents=True, exist_ok=True)
    launcher.resize((pixels, pixels), Image.Resampling.LANCZOS).save(
        density_dir / "familyos_launcher.png", format="PNG", optimize=True
    )
    print(f"staged {density_dir / 'familyos_launcher.png'}")
PY

for resource in \
  "$ADAPTIVE_DIR/familyos_launcher.xml" \
  "$FOREGROUND_DIR/familyos_launcher_foreground.png" \
  "$VALUES_DIR/familyos_launcher_colors.xml" \
  "$ANDROID_RES/mipmap-mdpi/familyos_launcher.png" \
  "$ANDROID_RES/mipmap-hdpi/familyos_launcher.png" \
  "$ANDROID_RES/mipmap-xhdpi/familyos_launcher.png" \
  "$ANDROID_RES/mipmap-xxhdpi/familyos_launcher.png" \
  "$ANDROID_RES/mipmap-xxxhdpi/familyos_launcher.png"; do
  if [[ ! -s "$resource" ]]; then
    echo "::error::Android launcher resource was not staged: $resource"
    exit 1
  fi
done
echo "Validated FamilyOS adaptive and legacy Android launcher resources."

python3 "$ROOT/scripts/generate-maui-menu-icons.py"

echo "Staged MAUI brand + menu assets:"
ls -la "$APPICON_DIR" "$SPLASH_DIR" "$ROOT/src/FamilyOS.Maui/Resources/Images" 2>/dev/null || true
