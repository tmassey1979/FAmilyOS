# Design tokens

All values live in MAUI resource dictionaries under `src/FamilyOS.Maui/Resources/`.

## Semantic colors (theme-aware) — Aurora

| Resource | Light | Dark |
|----------|-------|------|
| `BgPage` | `#FFF7EF` | `#252B32` |
| `BgSurface` | `#FFFFFF` | `#303943` |
| `BgSurfaceAlt` | `#EAF7F2` | `#3B474B` |
| `BorderSubtle` | `#F0DCCF` | `#4A555C` |
| `BorderAccent` | `#C94B4033` | `#FF8A733D` |
| `TextPrimary` | `#293746` | `#FFF7EF` |
| `TextSecondary` | `#4D5E6D` | `#E0E4DF` |
| `TextMuted` | `#687786` | `#C2C8C9` |
| `TextOnAccent` | `#FFFFFF` | `#FFFFFF` |
| `AccentPrimary` | `#C94B40` | `#FF8A73` |
| `AccentSecondary` | `#087F75` | `#62CDBA` |
| `AccentGlow` | `#287F9C` | `#79C7DB` |
| `AccentDanger` | `#C84455` | `#FF8A98` |
| `AccentSuccess` | `#247A55` | `#75D1A0` |
| `AccentWarning` | `#8A5A0A` | `#F3C36F` |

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
