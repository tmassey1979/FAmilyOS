# Accessibility checklist

## Automated (runs in CI)

| Check | Test |
| --- | --- |
| WCAG 2.1 AA 4.5:1 contrast for text, muted text and accent text on every background (`BgPage`, `BgSurface`, `BgElevated`, `BgSurfaceAlt`, `BgInset`), for text on filled accent buttons (`TextOnAccent`), for badge pairs (accent on its soft tint) and for hero text, in Light and Dark | `ThemeContrastTests` |
| The runtime palettes in `ThemeService` match the startup XAML dictionaries, so switching themes doesn't change colors | `ThemeContrastTests` |
| Outcomes metric cards and chart bars have spoken descriptions | `OutcomesPresenterTests` |
| Pages show `UserErrorMessage.From(ex)`, never raw exception text | `UserErrorMessageTests` |

December 2026 contrast fixes (Light): `TextMuted` #66738D → #606C84, `AccentPrimary` #315BFF → #2C57FF,
`AccentSecondary` #009F91 → #00796E, `AccentDanger` #E44859 → #D01F32, `AccentSuccess` #16845B → #147953,
`AccentGlow` #7954E8 → #744DE7. Dark: `AccentDanger` #FF8294 → #FF8798. Each is the smallest
lightness change that passes every pair above. The Settings "Reset family data" button
used hard-coded white text on `AccentDanger` (2.4:1 in Dark); it now uses `TextOnAccent`.

Rule for new colors: use theme tokens, not literals, for text and fills. A literal is acceptable
only for a fixed-brand surface such as the SOS button (#B91C1C with white text, 6.5:1) or the
offline banner (#B45309 with white text, 5.0:1).

## Manual (needs a device, record evidence below)

- TalkBack: every control on core screens has a label, a role and its state.
- Font scale 200%: no clipped or overlapping text on Home, Tasks, Requests, Calendar, Settings
  or Outcomes.
- Touch targets are at least 48dp (`ControlHeightMin` is 52).
- Focus order with an external keyboard follows the visual order.
- Orientation change and split screen keep content usable.
- Reduced motion: animations respect the system setting.

| Date | Device / OS | Checks run | Result | Evidence |
| --- | --- | --- | --- | --- |
| | | | | |
