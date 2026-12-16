# Accessibility status

This is a partial source-level review, not a completed assistive-technology certification.

## Color contrast

The ratios below are calculated from the sRGB theme tokens using the WCAG relative-luminance formula. They compare the listed text token against the main window background token.

| Theme | Text token | Foreground | Background | Contrast |
|---|---|---:|---:|---:|
| Dark | Primary | `#F3F4F7` | `#111318` | 16.90:1 |
| Dark | Secondary | `#B8BDCA` | `#111318` | 9.88:1 |
| Dark | Muted | `#969BA7` | `#111318` | 6.67:1 |
| Dark | Hint | `#7F8795` | `#111318` | 5.13:1 |
| Light | Primary | `#171B24` | `#F3F5F8` | 15.78:1 |
| Light | Secondary | `#515C6B` | `#F3F5F8` | 6.22:1 |
| Light | Muted | `#667181` | `#F3F5F8` | 4.53:1 |
| Light | Hint | `#626D7B` | `#F3F5F8` | 4.82:1 |

The Light theme hint token was darkened during this review to exceed the 4.5:1 AA threshold for normal text against the main window background. Actual contrast can differ when a token is placed over another surface or an image; each final control/surface combination still requires visual verification.

## Implemented considerations

- Main navigation and actions use visible text labels rather than icon-only navigation.
- Standard controls remain keyboard-focusable and use native WinUI control behavior.
- Main text, secondary text, muted text, and hint colors are separated into theme tokens.
- The Light theme muted and hint text tokens meet at least 4.5:1 against the main window background.
- Search updates are debounced without changing keyboard interaction behavior.

## Still required on Windows

- Keyboard-only walkthrough of every page, dialog, collection drag/drop workflow, and file picker.
- Screen-reader review with Narrator, including dynamic status and error announcements.
- Focus visibility, focus order, and focus restoration after dialogs and detail-page navigation.
- Windows High Contrast / forced-colors testing.
- Text scaling and display scaling at 100%, 150%, and 200%.
- Verification of image alternatives and accessible names for artwork and decorative icons.
- Runtime contrast checks for text over cards, overlays, and custom artwork.

Do not treat this document as evidence that the full application has passed an accessibility audit. The remaining checks require a Windows runtime and assistive technologies.
