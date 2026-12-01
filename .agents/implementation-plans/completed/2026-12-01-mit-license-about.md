# MIT license in About

Implementation and packaging completed on 2026-12-01. Ruben requested the MIT license and a clickable About entry.

## Scope

Add the standard MIT text to the repository, surface that exact text in the WPF About dialog, and publish a plain-text copy with the application. This change uses the existing Settings command and installer workflow. Ruben additionally requested version 2.7.0 and a new installer.

## Implementation

- Use the existing application copyright attribution in the root license. Embed the root file as a resource and publish the same file as Cadenza-LICENSE.txt.
- Replace the About message box with an owned, modal WPF window. Retain assembly version and copyright. Use the existing palette resources for an accessible MIT License hyperlink and a selectable, scrollable text area.
- Add a focused STA regression check for license activation and published text parity. Update the README and existing About help text.
- Rollback is a source-only revert of the dialog, license references, and associated documentation and test changes.

## Verification

- Build the solution and run the non-desktop suite. Use the actual hyperlink automation action on an isolated dispatcher.
- Sync the 2.7.0 version metadata and installation docs, verify the existing installer hashes, and build the Windows x64 installer. Check the version stamps, exact license in the publish payload, and headless worker startup. Confirm keyboard access, close behavior, wrapping, and use of contrast-theme resources.
- At installed acceptance, open Settings and choose About Cadenza. Activate MIT License with Enter, read or copy the text, then close with Esc.
- Proceed through the checks once the implementation builds. Review any failure before claiming it complete.

## Completion log

- 2026-12-01. The Release build passed with zero warnings and errors. The non-desktop suite passed all 973 tests. The About link passed its WPF automation invocation, and the offscreen renders showed the normal layout and contrast palette with larger text. Inno Setup 6.7.2 built the 2.7.0 installer. The version stamps, x64 payload, exact text license and bundled guide, headless worker smoke check, and 17 prior installer hashes passed. Installed acceptance is pending.
