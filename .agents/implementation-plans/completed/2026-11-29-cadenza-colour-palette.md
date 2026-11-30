# Align the application palette with Cadenza’s icon and guides

Status — implemented and packaged, installed-app acceptance pending
Created and updated 2026-11-29

## Scope

Use the icon and illustrated guide as color references for the WPF application. Apply shared colors across the catalog, editor, docked and detached Folder Tree, Settings dialogs, review windows, and Quick Reference. Keep the theme within the WPF executable. Existing control templates, input workflows, catalog behavior, and stored settings define the compatibility baseline.

## Stages

1. Define shared WPF resources for surfaces, toolbar and selection colors, readable text, borders, and visible warning states. Map those resources to Windows system colors when a contrast theme is active. Move the duplicated catalog and editor toolbar style to application resources.
2. Apply the palette to the Windows and Controls XAML and existing drag-highlight mechanics. Preserve visible inactive selections and the textual repair status. Verify contrast, themed resource resolution, and ordinary and selected states in a windowless WPF check. Run the required build and non-desktop suite.
3. Document the color behavior and build the 2.6.3 Windows x64 installer using the existing release script. Verify the installer and app version, check the guide in the payload, and preserve previous installers. Record live installed-app review separately.

The rollback point is the scoped WPF resource and presentation diff plus the existing 2.6.2 installer. Desktop automation requires explicit confirmation that the computer is free.

## Final User Test Instructions

Install and open Cadenza 2.6.3. Select a catalog view and result, then move focus to Search and open Edit Music. Check that the selected tier, tree entry, row, and keyboard focus stay visible. Open Folder Tree, move a pane between docked and detached views, and check the status and repair cues. Compare Manage Genres and Quick Reference with the main window. If you use a Windows contrast theme, enable it and check the selections and text, then restore the original Windows setting. Close the test windows.

Post-completion user test: mandatory.

## Completion log

- Shared petrol green, bronze, and pale colors now cover the main WPF workspaces, previews, setup dialogs, and Quick Reference. Windows contrast themes override the branded brushes. Selection is styled on selected controls, and warning text remains distinct.
- The offscreen WPF preview shows ordinary and selected rows with focus elsewhere. A compiled WPF test exercised the live contrast-resource swap. The ten checked text pairs had at least 5.79:1 contrast. All 967 non-desktop tests passed after a clean solution build.
- Inno Setup 6.7.2 produced the unsigned x64 setup at `artifacts/installer/CadenzaSetup-2.6.3.exe`. It weighs 57,192,681 bytes and has SHA-256 `E9BCDB453BC747ADDA60DAD474167136C8152B0D76A995AB96E6E9F4FD5CD086`. Both binaries report 2.6.3. The headless worker check passed and all 10 previous installer hashes matched.
- The package includes the updated 31-page guide. Its nine existing screenshots are labeled as captures from before the palette update. The installed theme and Windows contrast toggle remain for owner acceptance.
