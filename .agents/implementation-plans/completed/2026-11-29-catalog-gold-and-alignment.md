# Align and warm the Cadenza catalog

Status — implemented and packaged, installed visual review pending
Created and updated 2026-11-29

## Scope

Restore the 2.6.3 soft green around the view selector. Align the tier and toolbar button top edges. Use the editor's ivory and soft gold for the catalog and its selected row, sorted columns, and selected text. Match Windows contrast colours when a contrast theme is active.

## Stages

1. Move only the tier selector's top spacing. Use the shared WPF palette for catalog surfaces, selection, editor text selection, and scoped header styling. Preserve native sort direction, resize grippers, editable ComboBox parts, text bindings, and tier label wrapping. The rollback point is the scoped WPF diff and existing 2.6.4 installer.
2. Exercise the compiled header in both sort directions, verify grippers, verify text selection resources and system-colour switching, and compare an offscreen view and editor selection. Run the required build and all non-desktop tests. Desktop automation requires confirmation that the computer is free.
3. Package 2.6.5 with the established Windows release script. Check both version resources, the PDF payload, and prior installer hashes. Record the release and owner visual review status.

## Final User Test Instructions

Install and open Cadenza 2.6.5. Check the top edges of the tier and toolbar buttons in the catalog. Select a view and a row, click a column header twice to check the gold highlight and both arrows, then resize adjacent columns. Open Edit Music and select text in a title and editable lookup field. Expect gold selections with legible text. If you use a Windows contrast theme, check the same controls with the theme active, then restore your prior setting. Close the windows after checking.

Post-completion user test: mandatory.

## Completion log

- The offscreen catalog confirmed matching tier and toolbar top edges, the restored green selector, an ivory catalog, and gold for the sorted header and selected row. The measured gold text contrast was 9.61:1.
- Compiled WPF tests verified both sort arrows, native resize grippers, a column resize, the gold editor text-selection brushes, the editable lookup bridge, and platform colour overrides. Debug build was clean. All 969 non-desktop tests passed.
- Inno Setup 6.7.2 built the unsigned x64 `artifacts/installer/CadenzaSetup-2.6.5.exe` (57,182,269 bytes, SHA-256 `6B2F00EB9D56512EA7C6BDE4536647FE000E29E0AA428308B407D13E70315A0F`). Both metadata surfaces show 2.6.5. The guide hash, headless worker, and all 12 prior installer hashes passed verification.
- Installed visual review is pending. The Final User Test Instructions cover catalog layout and native keyboard text selection.
