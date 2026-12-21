# FamilyOS brand assets

Canonical source artwork for the MAUI client. These PNGs are committed as-is;
the generated MAUI resources are built from them and are not committed.

```bash
python3 scripts/expand-maui-graphics.py      # CI: icons, splash, logos, menu icons
./scripts/stage-maui-brand-assets.sh         # release: Android mipmaps, splash, notification icon
```

| File | Use |
|------|-----|
| `icon.png` | Master launcher icon (1024²), splash fallback |
| `adaptive-icon.png` | Android adaptive-icon foreground mark |
| `splash-icon.png` | Splash screen mark |
| `favicon.png` | Small web icon |
| `brand/logo-lockup-light.png` | Full lockup on light |
| `brand/logo-wordmark-navy.png` | Wordmark on navy (Shell header source) |
| `brand/logo-wordmark-black.png` | Wordmark on black |
| `brand/icon-app-1024.png` | Master app icon |
| `brand/icon-mark-48.png` | Small mark |
| `brand/play-icon-512.png` | Play Console hi-res icon; Keycloak login logo |
| `brand/play-feature-graphic-1024x500.png` | Play feature graphic |

Brand colors: navy `#0F172A`, sage accent, cream tiles.
