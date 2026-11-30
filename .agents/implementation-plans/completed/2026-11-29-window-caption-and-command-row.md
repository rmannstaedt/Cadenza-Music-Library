# Align the full button height and tint the native title bar

Status — implemented and packaged, installed visual review pending
Created and updated 2026-11-29

## Scope

The installed screenshot shows both sets of button borders starting at pixel 33. The tier buttons end at pixel 62 and the toolbar buttons end at pixel 57. Share the command row height across the two panes and match both vertical insets. Bring the main window’s native title bar into the soft-bronze palette.

## Stages

1. Share the row height using WPF layout and keep tier wrapping within the same row. Apply the main window caption colour through the supported Windows 11 DWM attribute. Use the system caption appearance in Windows contrast themes and on older Windows versions. Keep the native title bar and its commands.
2. Verify matching button bounds with normal and wrapped tier labels, and check the caption attribute on a hidden native window. Run the required build and non-desktop tests. Live desktop automation requires owner confirmation.
3. Package and verify 2.6.6 with the standard installer script. The previous installer and scoped WPF diff are the rollback point.

## Final User Test Instructions

Install and open 2.6.6. Compare both edges of the tier and toolbar buttons at your usual text size and window size. Move focus between Cadenza and Edit Music. Check the main window’s soft-bronze top bar and use its native minimize and restore controls. If you use a Windows contrast theme, check that it supplies the title bar colour. Close the test windows.

Post-completion user test: mandatory.

## Completion log

- Pixel sampling of the supplied screenshot found matched tops and a five-pixel difference at the bottom. The updated offscreen render placed both borders at rows 2 through 31. A compiled WPF test also found equal bounds when a long tier label wrapped.
- Windows 11 accepted the native bronze caption and system reset requests on a hidden window. The app uses system caption colours under Windows contrast themes and on earlier Windows versions. The native installed appearance awaits visual review.
- The solution build was clean and all 971 non-desktop tests passed. Inno Setup 6.7.2 built the unsigned x64 `artifacts/installer/CadenzaSetup-2.6.6.exe` (57,178,723 bytes, SHA-256 `9ECFE3C19BEF515A90B41E303C681CE1BFC25D9C304AA1990E67F66EB7C09F24`). App and installer metadata, the guide hash, the headless worker check, and all 13 previous installer hashes verified.
