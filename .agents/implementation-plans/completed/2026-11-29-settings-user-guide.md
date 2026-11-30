# Make the illustrated guide available in Settings

Status — implemented, packaged, and accepted
Created and updated 2026-11-29

## Goal and scope

Add **User Guide...** beside **Quick Reference...** in Cadenza's Settings menu. Bundle the verified illustrated PDF with builds and Windows installers, and open that copy with the workstation's PDF viewer. Update Quick Reference to explain the implemented filename match and first eligible file fallback for **List files** and **Play disc**.

The Presentation help contract owns the command boundary. The WPF executable owns the installed document path and user-facing launch feedback. Infrastructure's existing external process launcher owns the Windows shell handoff. The audio selection rules remain the responsibility of the current resolver.

## Evidence and decisions

- The illustrated 31-page PDF is available under `artifacts/documentation/output/pdf`. Generate the versioned PDF from the same guide and screenshots. Keep the result as a durable source file under `docs/` so a clean checkout can build without generated artifacts.
- Keep the PDF as a sidecar in `Documentation` under the executable directory. Configure both build and publish copies explicitly and exclude the file from the single-file bundle. The installer already includes the publish directory recursively.
- Use the existing interactive help registration and shell launcher. Resolve the PDF relative to the application base directory. Report an unavailable file or rejected Windows handoff to the user.
- Ground Quick Reference in `CatalogDiscAudioTargetResolver`. Storage tier priority applies to equal candidates and the first-file fallback in ALL.
- The owner requested a patch release and a new installer. Use version 2.6.2, regenerate the PDF with that version, and use the standard non-composite ReadyToRun configuration.

## Stages

1. **Implementation.** Copy the verified PDF to `docs`. Wire the Settings menu, Presentation command, and WPF help action. Update the playback description in Quick Reference. The rollback point is the scoped app and asset diff. Review the command's availability, fallback messages, and dependency direction.
2. **Verification.** Exercise the help command with a recording shell launcher and check the menu placement, help wording, and PDF path. Build the solution and run the full non-desktop suite using AGENTS.md. Verify the versioned PDF, build the official 2.6.2 installer, compare the published guide against the source asset, and verify Inno Setup includes the sidecar. Confirm that the app and installer version metadata agree. Preserve previous installers.
3. **Documentation and review.** Record the Settings command and bundled PDF location in the user-facing installation and UI behavior documentation. Verify links and inspect the final diff. Review the PDF handoff and command routing for ownership drift.

Implementation and local verification can proceed consecutively under the user's request. A live FlaUI collection requires the owner to confirm desktop availability under AGENTS.md.

## Final User Test Instructions

Close Cadenza if it is open and install Cadenza 2.6.2. Start Cadenza, open **Settings → User Guide...**, and confirm the illustrated guide opens in the Windows PDF viewer. Open **Settings → Quick Reference...** and confirm that the playback section explains filename matching and the first eligible file fallback. Close the reference and PDF viewer after checking.

Post-completion user test: mandatory.

## Completion log

- Settings opens the illustrated PDF through the existing Windows shell launcher. Quick Reference describes filename matching and the first eligible FLAC fallback. Scope and path recovery behavior are documented in the installation guide and UI contract.
- The 2.6.2 guide has 31 pages, 13 chapter destinations, 91 internal links, and nine verified original-resolution screenshots. The shipped document matches the source with SHA-256 `869EB66225BA4A67D5DC1CF8CE1F48217225406FC3E2303C11E52A5FAA055971`.
- The Debug and Release solution builds finished with zero warnings or errors. All 966 non-desktop tests passed, including the Settings menu and PDF handoff. The test report is under `artifacts/validation/v2.6.2/release-non-desktop.trx`.
- Inno Setup 6.7.2 produced the unsigned Windows x64 setup at `artifacts/installer/CadenzaSetup-2.6.2.exe` (57,185,644 bytes, SHA-256 `C1F736DEB5AB04B2478BF164735DF87D4366B5BCDD3C077C89AA81321B6A0655`). Inno included the PDF under `Documentation`. Both executable version resources report product 2.6.2 and file 2.6.2.0. The published worker returned the expected headless exit code, and the hashes of all nine previous installers matched.
- On 2026-11-29 the owner confirmed the live installed-app check passed.
