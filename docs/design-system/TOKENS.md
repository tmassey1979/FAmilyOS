# Design tokens

All values live in MAUI resource dictionaries under `src/FamilyOS.Maui/Resources/`.

## Semantic colors — Brightside

The light theme uses a clean near-white blue-tinted canvas with bold cobalt, coral, sunshine yellow, teal, sky and violet accents. Keep large surfaces calm; use vivid color to distinguish actions, cards and modules.

| Resource | Light | Dark |
|----------|-------|------|
| `BgPage` | `#F8FAFF` | `#202831` |
| `BgSurface` | `#FFFFFF` | `#2B3540` |
| `BgSurfaceAlt` | `#EEF3FF` | `#303D48` |
| `BorderSubtle` | `#DCE4F4` | `#485766` |
| `TextPrimary` | `#202B45` | `#F5F7FA` |
| `TextSecondary` | `#465574` | `#D5DDE4` |
| `TextMuted` | `#66738D` | `#B7C2CC` |
| `AccentPrimary` | `#315BFF` | `#FF927B` |
| `AccentSecondary` | `#009F91` | `#58D0B8` |
| `AccentGlow` | `#7954E8` | `#69BFE5` |
| `AccentDanger` | `#E44859` | `#FF8294` |
| `AccentSuccess` | `#16845B` | `#69D5A0` |
| `AccentWarning` | `#946000` | `#F5C46C` |

## Typography

Use the platform's rounded sans-serif face (`sans-serif-rounded`) for a crisp, friendly voice. Keep body copy highly legible, headings bold and compact, and avoid overly decorative display fonts.

## Spacing & radii

`SpaceXs` 4 · `SpaceSm` 8 · `SpaceMd` 16 · `SpaceLg` 24 · `SpaceXl` 32  
`ControlHeightMin` 52 · `RadiusMd` 14 · `RadiusLg` 18 · `RadiusXl` 24

Cards use a 22dp corner radius, 18dp internal padding and a soft 5dp elevation shadow.

## Button styles

| Style | Role |
|-------|------|
| `FoPrimaryButtonStyle` | Solid primary action |
| `FoSecondaryButtonStyle` | Surface + subtle accent border |
| `FoAccentButtonStyle` | Violet secondary action |
| `FoDangerButtonStyle` | Destructive action |
| `FoGhostButtonStyle` | Transparent secondary action |

## Card styles

| Style | Role |
|-------|------|
| `FoCardFrameStyle` | Default panel |
| `FoCardAccentFrameStyle` | Highlight / next-up panel |
