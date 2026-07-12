# Progress

This file is only for compact current status. Durable architecture, behaviour, and decisions belong in:

* `.agents/context/architecture.md`
* `.agents/context/decisions.md`
* `.agents/standards/`
* `docs/PROJECT_GUIDE.md`
* `docs/business-rules.md`
* `docs/ui-behaviour.md`
* `docs/quality-requirements.md`

## Current Status

* No active implementation plan is in progress.
* The completed post-1.0 feature and refactor plans have been folded into durable project documentation and removed from active documentation.
* Local reusable AI workflows are stored in `.agents/skills/`.
* The WPF result grid, navigation tree, typed jump, column persistence, progressive loading, detached editor, selection edit, delete workflows, SQL setup, native backup/import, and legacy CSV replacement import are implemented and documented in the formal docs listed above.
* Explicit EF retry paths use fresh contexts, overlapping single-row editor loads are generation-protected, the migration chain has isolated integration coverage, and installer publishing is pinned to `win-x64`.
* Every editable editor dropdown now provides independent substring-filtered suggestions without forcing known values over free-form user input.
* Current version 1.4.0 includes the modeless Quick Reference window, startup-ready main-window shortcuts, editor save/close shortcuts, corrected dropdown Enter/Tab acceptance, first-match typed jump, natural numeric title sorting, and focus-safe browsing beside the detached editor.
* Version 1.4.0 makes Disc index editing an explicit, independent `Edit disc ID` action. A changed ID moves the saved track or selection through the atomic selection batch and deletes source discs left empty by that move; direct disc deletion is absent from the editor, and deleting every remaining track continues to delete the empty disc through the confirmed track-delete operation.
* The `win-x64` installer is built at `artifacts/installer/MusicLibrarySetup-1.4.0.exe`.

## Watch Items

* Keep `MainWindow.xaml.cs` limited to WPF mechanics.
* Keep `DiscEditorWorkspaceViewModel` focused on editor presentation orchestration; extract only when new behaviour creates a clearer collaborator boundary.
* Keep `LibraryViewProjector` as the owner of browse-view projection rules; consider focused extraction only if unrelated rule clusters keep accumulating.
* Keep live search semantics above repositories unless a deliberate SQL-side search design is introduced.
* Treat view/category names as persisted UI keys.

## Next Work

* Use focused code review for the area touched by the next feature or bug fix.
* Use architecture review when ownership or dependency direction is unclear.
* Update this file only when there is genuine active state, blocker, or near-term guidance that is not already captured in formal docs.
