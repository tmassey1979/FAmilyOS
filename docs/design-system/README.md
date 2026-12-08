# FamilyOS Design System (MAUI)

Single source of truth for the .NET MAUI client visual language.

**Brand direction:** FamilyOS is colorful, warm and family-friendly: cream surfaces, coral primary actions, mint/teal support accents, sunshine highlights and friendly sky tones. Cards use layered surfaces, generous rounding and restrained elevation. Dark mode uses warm charcoal with softened coral and mint.

## Contents

| Doc | Purpose |
|-----|---------|
| [PRINCIPLES.md](PRINCIPLES.md) | Experience principles and visual direction |
| [TOKENS.md](TOKENS.md) | Colors, type, spacing, radii, elevation, motion |
| [COMPONENTS.md](COMPONENTS.md) | Shared controls, variants, states |
| [EXPO_MAPPING.md](EXPO_MAPPING.md) | Legacy Expo → MAUI mapping |
| [ADDING_A_SCREEN.md](ADDING_A_SCREEN.md) | How to add UI without hard-coded literals |
| [AGE_EXPERIENCE_GUIDELINES.md](AGE_EXPERIENCE_GUIDELINES.md) | Child, Teen and Adult/Guardian experience standards |

## Code locations

| Path | Role |
|------|------|
| `src/FamilyOS.Maui/Resources/Styles/` | Color palette, semantic tokens, typography, spacing, control styles |
| `src/FamilyOS.Maui/Resources/Themes/` | Light / dark theme dictionaries |
| `src/FamilyOS.Maui/Controls/` | Reusable controls (`Fo*` prefix) |
| `src/FamilyOS.Maui/Services/ThemeService.cs` | Runtime theme preference |
| `src/FamilyOS.Maui/Pages/DesignSystemGalleryPage.xaml` | Component showcase |
| `tests/FamilyOS.Maui.Tests/` | Theme resource availability tests |

## Rules

1. **No raw colors or spacing in pages** — use semantic resources.
2. **Semantic names only** — use meaning such as `TextPrimary`, not palette names.
3. **Every interactive control** exposes an accessibility name/state.
4. **Loading / empty / error / offline / denied** states are first-class.
5. Keep screens simple; the design system should make consistency easy rather than force developers to hand-style each page.
6. Prefer one clear primary action per screen and progressive disclosure over large grids of equally weighted shortcuts.
