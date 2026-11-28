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
# Prefer the high-res navy/black wordmark (2400×743). Fall back to lockup.
# Android resource names: lowercase, letter start/end, only [a-z0-9_].
# Keep ~3–4× the on-screen height so Resizetizer / @3x stays sharp.
# ---------------------------------------------------------------------------
WORDMARK_OUT="$IMAGE_DIR/familyos_wordmark.png"
WORDMARK_CANDIDATES=(
  "$ROOT/mobile/assets/brand/logo-wordmark-black.png"
  "$ROOT/mobile/assets/brand/logo-wordmark-navy.png"
  "$ROOT/mobile/assets/brand/logo-lockup-light.png"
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
"""Emit a crisp light wordmark on transparency for the dark Shell header."""
import sys
from pathlib import Path

from PIL import Image, ImageFilter, ImageOps

src_path = Path(sys.argv[1])
out_path = Path(sys.argv[2])
im = Image.open(src_path).convert("RGBA")

# If source is dark ink on light/transparent, invert luminance into white ink.
pixels = im.load()
w, h = im.size
out = Image.new("RGBA", (w, h), (0, 0, 0, 0))
dst = out.load()

for y in range(h):
    for x in range(w):
        r, g, b, a = pixels[x, y]
        if a < 16:
            continue
        # Knock out near-white / beige backgrounds from lockup assets.
        if r > 210 and g > 205 and b > 200 and a > 200:
            continue
        lum = 0.299 * r + 0.587 * g + 0.114 * b
        # Dark logo ink → opaque white; midtones keep partial alpha for AA.
        strength = max(0.0, min(1.0, (210 - lum) / 210))
        if strength < 0.08:
            continue
        alpha = int(min(255, a * (0.35 + 0.65 * strength)))
        dst[x, y] = (255, 255, 255, alpha)

bbox = out.getbbox()
if not bbox:
    raise SystemExit("::error::Wordmark processing produced an empty image")
# Pad a few px so crop does not clip antialiased edges.
pad = 4
left = max(0, bbox[0] - pad)
top = max(0, bbox[1] - pad)
right = min(w, bbox[2] + pad)
bottom = min(h, bbox[3] + pad)
out = out.crop((left, top, right, bottom))

# Target ~320px height: on-screen header is ~40dp; 8× oversampling stays sharp at @3x/@4x.
max_h = 320
if out.height > max_h:
    scale = max_h / out.height
    out = out.resize(
        (max(1, int(out.width * scale)), max_h),
        Image.Resampling.LANCZOS,
    )
elif out.height < 160:
    # Upscale only if source is tiny — prefer native high-res.
    scale = 160 / out.height
    out = out.resize(
        (max(1, int(out.width * scale)), 160),
        Image.Resampling.LANCZOS,
    )

out_path.parent.mkdir(parents=True, exist_ok=True)
out.save(out_path, format="PNG", optimize=True)
print(f"wrote header wordmark {out_path} ({out.size[0]}x{out.size[1]}, {out_path.stat().st_size} bytes) from {src_path.name}")
PY

python3 - "$WORDMARK_OUT" <<'PY'
import sys
from pathlib import Path
path = Path(sys.argv[1])
if not path.is_file() or path.stat().st_size < 100:
    raise SystemExit(f"::error::FamilyOS header logo was not staged: {path}")
data = path.read_bytes()
if data[:8] != b"\x89PNG\r\n\x1a\n":
    raise SystemExit(f"::error::FamilyOS header logo is not a valid PNG: {path}")
print(f"validated header logo: {path} ({path.stat().st_size} bytes)")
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

python3 "$ROOT/scripts/generate-maui-menu-icons.py"

echo "Staged MAUI brand + menu assets:"
ls -la "$APPICON_DIR" "$SPLASH_DIR" "$ROOT/src/FamilyOS.Maui/Resources/Images" 2>/dev/null || true
