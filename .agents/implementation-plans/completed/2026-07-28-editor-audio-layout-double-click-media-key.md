# Editor Audio Layout, Configurable Double-Click, And Media Play Key

**Status:** Completed — owner accepted 2026-07-29
**Created:** 2026-07-28  
**Last updated:** 2026-07-29  
**Owner/context:** Ruben / editor layout and library input behavior

## Related Guidance

- `AGENTS.md`
- `README.md`
- `.agents/context/architecture.md`
- `.agents/context/decisions.md`
- `.agents/context/progress.md`
- `.agents/context/HANDOFF.md`
- `.agents/standards/architecture-principles.md`
- `.agents/standards/coding-standards.md`
- `.agents/standards/ui-mechanics.md`
- `docs/PROJECT_GUIDE.md`
- `docs/business-rules.md`
- `docs/ui-behaviour.md`
- `docs/quality-requirements.md`
- Skills: `implementation-plan`, then `plan-runner`, `code-review`, `ui-review`, and
  `documentation-refresh`

## Goal

Deliver three coordinated UI improvements:

1. Distribute the editor's conditional audio-format metadata across both sides of the form for
   `file` and `blu-ray` media.
2. Add a persistent Settings choice that determines whether double-clicking an ordinary catalog
   row opens its disc in the editor or plays the disc.
3. While the main Music Library browsing window is foreground, let the keyboard media
   play/play-pause key invoke the same context-sensitive playback behavior as `Ctrl+P`, with a
   persisted compatibility option for setups that do not reliably deliver the standard WPF key
   event.

## Non-Goals

- Do not change which media types expose audio-format metadata. `file` and `blu-ray` remain the
  applicable media.
- Do not change the stored disc audio metadata model or database schema.
- Do not change the meaning or storage of Format, Codec, Bit rate, Sample rate, or Bit depth.
- Do not make Folder Tree double-click configurable. Folder Tree rows identify exact physical
  audio files and retain their exact-file playback behavior.
- Do not register a system-wide hotkey or intercept media keys while Music Library is not
  foreground.
- Do not add transport controls for pausing or resuming an already-running external player.
- Do not change `Ctrl+P`, Enter, `Ctrl+E`, or existing Play disc command semantics.
- Do not bump the application version or create an installer as part of this implementation plan
  unless separately requested.

## Current Architecture And Change Boundary

### Editor audio metadata

- `EditorWindow.xaml` owns the WPF layout.
- `DiscEditViewModel` already exposes the media and audio-format visibility state:
  `HasAudioFormatMetadata`, `IsLossyAudioFormat`, and `IsLosslessAudioFormat`.
- The current audio metadata border occupies only the right outer column and vertically stacks:
  Format, Sample rate, Bit depth, Codec, and Bit rate.
- The requested redistribution is a view-only change. No ViewModel, domain, persistence, or
  migration change should be required.

### Ordinary catalog double-click

- `MainWindow.xaml.cs` currently treats ordinary catalog row double-click as `Play disc`.
- The handler already owns only WPF event routing: identify the clicked row, synchronize
  selection, and execute a ViewModel command.
- `MainWindowViewModel` exposes the existing Play and Edit command paths.
- `IUserSettingsStore` and `JsonUserSettingsStore` persist local UI state in `StoredUiState`.
- The gear menu in `MainWindow.xaml` is the established Settings surface and is the appropriate
  home for a single-choice double-click setting.

### Media key

- `MainWindow` already receives window-level `PreviewKeyDown` input and routes foreground
  shortcuts through one central path.
- `Ctrl+P` is the authoritative context-sensitive play shortcut:
  - ordinary catalog views play the selected disc;
  - Folder Tree plays the exact selected physical audio row.
- WPF defines `System.Windows.Input.Key.MediaPlayPause`. Windows also defines
  `WM_APPCOMMAND`/`APPCOMMAND_MEDIA_PLAY_PAUSE`; some keyboards or drivers may use that native
  route rather than producing an ordinary WPF key event.
- The WPF executable owns this input mechanic. No media-key or WPF type belongs in Domain or
  Application.

## Proposed Product Behavior

### Audio-format layout

For a lossy File or Blu-ray:

| Left side | Right side |
|---|---|
| Format | Bit rate |
| Codec | Sample rate |

For a lossless File or Blu-ray, the proposed compatible layout is:

| Left side | Right side |
|---|---|
| Format | Bit depth |
| — | Sample rate |

The audio metadata section spans the form's two content columns while retaining the established
center gutter, label alignment, field widths, visibility behavior, keyboard traversal, and
supported text scaling.

### Configurable ordinary-row double-click

- Add a Settings submenu or equivalent single-choice field named `Double-click action`.
- Choices:
  - `Open in editor`
  - `Play disc`
- Persist a stable symbolic value in `StoredUiState`.
- Missing, blank, malformed, and future/unknown values default to `Play disc`, preserving the
  current behavior for existing installations.
- The setting applies to ordinary catalog result rows only.
- The handler first selects the row that was actually double-clicked, then executes the configured
  command for that disc.
- If the configured command cannot execute, the handler performs no alternate action; it does not
  silently fall back to the other choice.
- Folder Tree double-click remains exact-file playback and does not consult this setting.

### Foreground media play key

- In the foreground main browsing window, the keyboard media play/play-pause key invokes the same
  context-sensitive command as `Ctrl+P`.
- In an ordinary catalog view, it plays the selected disc.
- In Folder Tree, it plays the exact selected physical audio row, matching the existing `Ctrl+P`
  invariant.
- Consume the input only when a valid context play command can execute and is actually invoked.
  If there is no playable selection, leave it unhandled so Windows or another media application
  may respond normally.
- Add a persisted, checkable Settings option:
  - recommended label: `Alternate media key handling`;
  - tooltip: `Use this if the media key is not reliably captured on your setup.`;
  - default: off, including missing, malformed, or unknown persisted values.
- With the option off, use standard WPF `Key.MediaPlayPause` routing.
- With the option on, use the native Windows `WM_APPCOMMAND` route instead of the WPF route.
  The two routes must not invoke playback concurrently, preventing one physical press from
  launching twice.
- The native alternate route must:
  - attach it only to the main window handle;
  - recognize only `APPCOMMAND_MEDIA_PLAY_PAUSE` for this request;
  - use the same single play-routing method as WPF and `Ctrl+P`;
  - mark the native message handled only after playback was invoked;
  - detach the hook with the window lifecycle;
  - prevent duplicate invocation if a device produces both routes.

## Decision Gate

Resolved by the owner on 2026-07-28: all four recommendations are approved.

1. **Lossless Bit depth placement:** put Bit depth above Sample rate on the right, leaving Format
   on the left.
2. **Compatibility default:** existing or missing settings use `Play disc`.
3. **Media-key scope:** capture the key only in the foreground main browsing window, not in the
   editor or detached Folder Tree windows. Within that window it behaves exactly like `Ctrl+P`,
   including Folder Tree's exact-file behavior.
4. **Alternate-option wording:** use the label `Alternate media key handling` because the option
   changes Music Library's event route rather than installing or selecting a device driver. Use
   the tooltip `Use this if the media key is not reliably captured on your setup.` The standard
   WPF route is the default; the option selects the native Windows route.

## Stage 1 — Reflow Conditional Editor Audio Metadata

**Type:** WPF layout + mechanics tests  
**Status:** Completed  
**Automatic continuation:** Yes, after the decision gate

### Steps

1. Refactor only the audio-format portion of `EditorWindow.xaml` so its containing section spans
   both outer form columns.
2. Preserve the outer form proportions and center gutter rather than introducing independent
   widths that drift from Media/Label sections.
3. Place lossy controls as:
   - left: Format, Codec;
   - right: Bit rate, Sample rate.
4. Place lossless controls according to the resolved Bit depth decision.
5. Keep the current bindings, editability, validation, visibility, AutomationIds, tab order, and
   data context.
6. Ensure hidden lossy/lossless rows collapse without retaining empty vertical space.
7. Extend XAML mechanics tests to assert the two-column placement, order, bindings, and conditional
   visibility.

### Acceptance Criteria

- File and Blu-ray show the same correctly distributed metadata layout.
- Lossy and lossless modes show only meaningful fields.
- The form remains aligned at supported window sizes and text scaling.
- No catalog metadata or save behavior changes.

**Rollback:** restore the current single-column border; no data change is involved.  
**Stop criteria:** the layout requires duplicated bound controls with ambiguous focus/validation
state, or supported text scaling causes overlap that cannot be solved within the current form.

### Stage Result

- `EditorWindow.xaml` now spans the conditional audio-format section across the complete
  three-column outer form grid while retaining the established `1.1* | 28 | 0.9*` proportions.
- Lossy metadata is arranged as Format/Codec on the left and Bit rate/Sample rate on the right.
- Lossless metadata uses Format on the left and Bit depth/Sample rate on the right.
- Existing bindings, visibility rules, AutomationIds, and editing mechanics are retained.
- Final UI review aligned tab traversal with the new visual grouping: Format, Codec when visible,
  right-hand Bit rate/Bit depth, then Sample rate.
- `WpfViewPaneMechanicsTests` now verifies the section span, field-side grouping, row order, and
  lossy/lossless visibility.
- Verification:

  ```powershell
  dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName~WpfViewPaneMechanicsTests" /nodeReuse:false -p:UseSharedCompilation=false
  ```

  passed: 59 tests.
- Deviations: none.
- User action: **No blocking user action.**
- Next stage: persist and expose the double-click action and alternate media-key setting.

## Stage 2 — Persist The Double-Click Choice

**Type:** Presentation state + local settings compatibility  
**Status:** Completed  
**Automatic continuation:** Yes

### Steps

1. Introduce a small Presentation-owned value for the two double-click actions. Keep menu labels in
   Presentation and avoid WPF types in the persisted contract.
2. Extend `StoredUiState` with a stable symbolic double-click action value.
3. Add one compatibility parser/serializer:
   - known symbolic values round-trip;
   - missing, empty, numeric, malformed, or unknown values resolve to the compatibility default;
   - loading an old settings file cannot fail startup.
4. Expose single-choice state and contained commands from the appropriate settings/MainWindow
   Presentation owner.
5. Add the two choices to the gear Settings menu with:
   - a clear `Double-click action` parent label;
   - mutually exclusive check state;
   - accessible names;
   - immediate persistence after a real change.
6. Add the independent checkable alternate-media-key option to the same Settings surface with its
   approved label, tooltip, accessible name, and immediate persistence.
7. Add focused tests for both settings' defaulting, round-trip persistence, malformed/unknown
   values, double-click exclusivity, idempotent selection, and command notification.

### Acceptance Criteria

- Exactly one action is selected.
- Both settings survive restart.
- Old or corrupt local UI state safely uses the resolved default.
- Changing this setting does not reload catalog data or disturb current selection/editor state.

**Rollback:** ignore/remove the persisted value and use the current hard-coded Play behavior.  
**Stop criteria:** implementing the setting would require a database migration or rename existing
persisted view/category keys.

### Stage Result

- Added stable symbolic `DoubleClickAction` and `MediaKeyHandling` values to `StoredUiState`.
- Added one compatibility resolver that defaults missing, blank, numeric, malformed, and unknown
  values to `PlayDisc` and `Standard`.
- Added `LibraryInteractionSettingsViewModel` to own the selected action, alternate-mode toggle,
  contained commands, persistence, property notifications, and save/load error reporting.
- Added a mutually exclusive `Double-click action` submenu and an independently checkable
  `Alternate media key handling` item with the approved tooltip to the existing gear menu.
- Added settings round-trip/default tests, ViewModel command/idempotence/state-preservation tests,
  and XAML menu semantics tests.
- Verification:

  ```powershell
  dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName~LibraryInteractionSettingsTests|FullyQualifiedName~JsonUserSettingsStoreTests|FullyQualifiedName~WpfViewPaneMechanicsTests" /nodeReuse:false -p:UseSharedCompilation=false
  ```

  passed: 80 tests.
- Deviations: none.
- User action: **No blocking user action.**
- Next stage: route ordinary catalog double-click through the selected action.

## Stage 3 — Route Ordinary Catalog Double-Click Through The Setting

**Type:** WPF event routing + ViewModel command integration  
**Status:** Completed  
**Automatic continuation:** Yes

### Steps

1. Retain one ordinary-grid double-click handler at the WPF boundary.
2. Reuse the shared row-hit and row-selection mechanic so the clicked row, not a stale prior
   selection, becomes the command target.
3. Route to the existing Play command or existing editor-opening command according to the
   persisted choice.
4. Keep Folder Tree's separate exact-file double-click path unchanged.
5. Reconcile Enter, `Ctrl+E`, `Ctrl+P`, and double-click documentation so each command has one
   unambiguous behavior.
6. Add tests covering:
   - Play setting invokes Play once;
   - Open setting invokes editor once;
   - clicking a different row updates the target first;
   - disabled command produces no fallback action;
   - Folder Tree remains exact-file playback.

### Acceptance Criteria

- Ordinary double-click performs exactly the selected action.
- It never operates on a stale previously selected disc.
- Folder Tree behavior is unchanged.
- There is no duplicated play/edit policy in code-behind.

**Rollback:** force ordinary double-click to Play while retaining the harmless stored setting only
if necessary for diagnosis.  
**Stop criteria:** command targeting cannot be expressed through existing MainWindowViewModel
commands without moving business behavior into code-behind.

### Stage Result

- Added one ViewModel-owned `CatalogRowDoubleClickCommand` that resolves to the existing Play or
  editor command according to `InteractionSettings`.
- The command uses the chosen command's own `CanExecute` state and never falls back to the other
  action.
- `MainWindow` retains only WPF mechanics: identify the left-double-clicked row, make it the single
  selection, and execute the configured ViewModel command.
- Folder Tree double-click paths were not changed.
- Added/updated tests for the compatibility-default Play route, configured editor route, exact
  clicked-row selection mechanic, and absence of Play/Edit policy in code-behind.
- Verification:

  ```powershell
  dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName~EditorSelectionChangeRuleTests|FullyQualifiedName~Phase1BProjectionSearchTests|FullyQualifiedName~LibraryInteractionSettingsTests|FullyQualifiedName~WpfViewPaneMechanicsTests" /nodeReuse:false -p:UseSharedCompilation=false
  ```

  passed: 139 tests.
- Deviations: none.
- User action: **No blocking user action.**
- Next stage: route the standard and alternate foreground media-key inputs through the established
  context playback command.

## Stage 4 — Add Foreground Media Play-Key Routing

**Type:** WPF/Win32 input mechanics + focused/live verification  
**Status:** Completed  
**Automatic continuation:** Stops for owner desktop confirmation before live key/UI testing

### Steps

1. Extract or reuse one main-window method that attempts the current context-sensitive play
   command and returns whether playback was invoked.
2. Route `Ctrl+P` and the active media-key input route through that method.
3. Do not require Ctrl or another modifier for the media key.
4. Do not let text-entry focus suppress the media key, because it is a window/application command
   rather than typed content.
5. When the alternate option is off:
   - accept WPF `Key.MediaPlayPause`;
   - do not invoke playback from the native app-command route.
6. When the alternate option is on:
   - accept native `WM_APPCOMMAND`/`APPCOMMAND_MEDIA_PLAY_PAUSE`;
   - do not invoke playback from WPF `Key.MediaPlayPause`.
7. Mark either event handled only when playback was invoked.
8. Attach and detach the native window hook with the main-window lifecycle while ensuring it
   performs no action in standard mode.
9. With the owner-confirmed desktop free, test both settings on the owner's physical keyboard.
10. Add deterministic tests for WPF routing, native app-command decoding, mode exclusivity,
    lifecycle cleanup, handled state, persistence, and duplicate prevention.

### Acceptance Criteria

- The owner's media play/play-pause key starts the selected Music Library target while the main
  window is foreground.
- At least one of the two selectable routes works reliably on the owner's setup.
- Ordinary and Folder Tree targets match `Ctrl+P`.
- One key press invokes at most one play action.
- No playable selection leaves the event unhandled.
- Music Library does not intercept the key while it is not foreground.

**Rollback:** remove only the media-key route; `Ctrl+P` remains authoritative.  
**Stop criteria:** reliable handling would require a global system hook, background interception,
or behavior outside the foreground scope approved by the owner.

### Stage Result

- Added one executable-owned media-key policy that recognizes unmodified WPF
  `Key.MediaPlayPause` in standard mode and native
  `WM_APPCOMMAND`/`APPCOMMAND_MEDIA_PLAY_PAUSE` in alternate mode.
- The two modes are exclusive and are selected dynamically from the persisted setting.
- `Ctrl+P`, standard media input, and alternate media input now share one
  `TryPlayCurrentContext` mechanic, preserving ordinary-disc and Folder Tree exact-file behavior.
- The media event/message is handled only after the current play command can execute and is
  invoked. Both routes require the main window to be active.
- The native hook is attached to only the main window handle at source initialization and removed
  when the window closes.
- Added pure route/decoder tests, lifecycle and shared-routing mechanics tests, and focused WPF
  automation for the native route.
- Focused deterministic verification passed: 143 tests.
- Focused WPF automation passed: 3 tests covering compatibility-default double-click Play,
  configured double-click editor opening, and alternate native media-key playback.
- Test deviation: FlaUI's synthetic media key is translated by Windows into `WM_APPCOMMAND`; it
  cannot prove delivery of a real keyboard's WPF `Key.MediaPlayPause`. The invalid standard-route
  UI automation assumption was removed. Standard-mode policy is deterministically covered, and
  physical standard-mode confirmation remains in the mandatory final user test.
- User action: **No blocking user action.**
- Next stage: code review, UI review, documentation refresh, and full verification.

## Stage 5 — Review, Documentation, And Verification

**Type:** Review + documentation + build/test verification  
**Status:** Completed — owner acceptance pending  
**Automatic continuation:** Automated verification may continue; UI tests require owner desktop
confirmation

### Steps

1. Run focused tests after each stage.
2. Use `code-review` for settings compatibility, command targeting, event handled state, duplicate
   invocation, and exception paths.
3. Use `ui-review` for layout balance, scaling, menu discoverability/check state, keyboard
   behavior, accessibility, and truthful command availability.
4. Apply accepted findings and rerun affected tests.
5. Use `documentation-refresh` to reconcile:
   - `docs/USER_GUIDE.md`;
   - `docs/ui-behaviour.md`;
   - `docs/business-rules.md`;
   - `docs/quality-requirements.md`;
   - `QuickReferenceWindow.xaml`;
   - relevant architecture, decisions, progress, and handoff context.
6. Record the configurable distinction explicitly:
   - ordinary row double-click follows Settings;
   - Folder Tree double-click plays the exact file;
   - Enter/`Ctrl+E` opens the editor;
   - `Ctrl+P` and the foreground media key play the current context.
7. Run `git diff --check`.
8. Run the required solution build:

   ```powershell
   dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false
   ```

9. Run the complete non-UI suite:

   ```powershell
   dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false
   ```

10. Warn the owner and wait for desktop availability before running Phase 2 WPF automation,
    Phase 3 performance smoke tests, or an unfiltered suite containing them.
11. Check for and stop only leftover `dotnet`, `MusicLibrary`, or `VBCSCompiler` processes clearly
    created by verification.
12. Complete the manual acceptance matrix below.
13. Move this plan to `completed/` only after automated verification and owner-facing acceptance
    are complete.

### Stage Result

- `code-review` found no unresolved Critical/High/Medium issue. Review hardened persisted enum
  parsing so only stable symbolic names are accepted; numeric ordinals always use compatibility
  defaults.
- `ui-review` found and corrected the stale tab-index order created by the new two-sided layout.
  The existing Blu-ray WPF automation now verifies real field geometry for both lossless and
  lossy arrangements in addition to visibility.
- `documentation-refresh` reconciled the user guide, Quick Reference, stable behavior/business/
  quality requirements, architecture, durable decisions, WPF mechanics standard, progress, and
  handoff context.
- Verification:

  ```text
  focused interaction/settings/media/layout: 85/85
  solution build: 0 warnings, 0 errors
  complete non-UI: 578/578
  complete Phase 2 WPF automation: 49/49
  Phase 3 performance smoke: 7/7
  git diff --check: clean
  verification-created process audit: empty
  ```

- The standard WPF `Key.MediaPlayPause` policy is covered deterministically, but Windows
  translates synthetic automation media input into `WM_APPCOMMAND`; only the owner's physical
  keyboard can verify the standard WPF delivery path on this setup.
- Deviations: the field TabIndex values were intentionally updated during UI review to match the
  approved visual grouping; no user-visible field meaning or persistence changed.
- User action: **Mandatory post-completion acceptance** using the manual matrix below, especially
  the physical standard and alternate media-key routes.
- Next stage: none. Move the plan to `completed/` after owner acceptance.

## Stage 6 — Owner Acceptance Corrections

**Type:** Editor state/layout correction + native input correction
**Status:** Complete — owner accepted
**Automatic continuation:** Yes; physical media-key retest remains owner-run

### Acceptance Findings

1. A capable File/Blu-ray medium currently forces `Lossless` when Format is blank.
2. Sample rate remains visible when no Format is selected.
3. Format has no user-visible blank choice, so it cannot be cleared.
4. In standard mode, Music Library starts the selected target but the underlying Windows
   application-command continues to the shell, also toggling another media application.
5. The audio metadata is visually one spanning bordered table; the owner wants separate left and
   right bordered tables matching the rest of the editor.

### Steps

1. Make blank/unknown Format a valid persisted state for both File and Blu-ray.
2. Add a blank Format choice and stop defaulting capable media to `Lossless`.
3. When Format is cleared, clear its dependent sample-rate/bit-depth/codec/bit-rate values and
   hide all dependent controls.
4. Split the audio-format surface into separate left and right section borders. Keep Format on the
   left; show Codec beneath it only for Lossy. Show the right section only for a selected Format,
   with Bit rate/Bit depth above Sample rate.
5. Preserve unknown Format through normal repository and native-backup round trips; retain
   explicit legacy CSV inference where compatibility requires it.
6. Treat handled `WM_APPCOMMAND` according to the Win32 contract: return `TRUE` as well as setting
   the WPF hook's handled flag.
7. Let the main-window native hook consume and execute media play/pause in both modes. Standard
   mode additionally retains WPF `Key.MediaPlayPause` for devices that deliver only a WPF key;
   alternate mode disables that WPF path. Handling the native message at the HWND boundary
   prevents it from reaching the shell and from being translated again by the same WPF window.
8. Extend deterministic, persistence/backup, XAML, and WPF automation coverage. Assert the native
   `SendMessage` return value is `TRUE` and that standard-mode native input invokes playback only
   once.
9. Refresh all affected behavior, decision, progress, and handoff documentation.

### Acceptance Criteria

- New File/Blu-ray records begin with blank Format.
- Blank Format can be selected later and hides both dependent field groups.
- Clearing Format cannot retain invisible subordinate audio metadata.
- The two audio field groups have distinct borders and align with the editor's existing two-table
  structure.
- Empty, Lossless, and Lossy states persist and back up without unintended defaulting.
- A successfully handled foreground media key does not also toggle YouTube or another media
  application.
- No playable selection remains unhandled and available to Windows.

### Stage Result

Implemented:

- File/Blu-ray Format now begins blank and offers a blank choice for later clearing.
- Blank Format clears and hides Sample rate, Bit depth, Codec, and Bit rate.
- The audio surface is two distinct bordered tables: Format/Codec on the left and the conditional
  Bit rate/Bit depth plus Sample rate table on the right.
- Normal persistence and native backup preserve unknown Format; explicit legacy inference remains
  limited to compatibility inputs that establish a lossless file.
- Handled native media commands now return Win32 `TRUE` and are consumed at the active window
  boundary in both modes. Standard mode retains its supplementary WPF key route; alternate mode is
  native-only.
- Focused implementation/mechanics tests pass 188/188.
- Complete non-UI tests pass 583/583.
- Complete Phase 2 WPF automation passes 49/49.
- Phase 3 performance smoke tests pass 7/7.
- Solution build succeeds with zero warnings and zero errors.

Owner acceptance:

- The separate two-table editor layout, blank/clearable Format behavior, conditional dependent
  fields, and physical media-key fall-through correction were accepted on 2026-07-29.
- The accepted result is packaged as the official ReadyToRun 2.4.0 installer at
  `artifacts/installer/MusicLibrarySetup-2.4.0.exe`; packaging verification passes 4/4, both
  executable metadata surfaces report 2.4.0, and the installer contains no `appsettings.json`.

### Completion Criteria

- All five stages are complete.
- File and Blu-ray editor layouts satisfy the approved two-column arrangement.
- Double-click behavior is single-choice, persisted, backward-compatible, and correct for the
  clicked row.
- Folder Tree exact-file double-click remains unchanged.
- The physical media key works once per press in the approved foreground scope.
- Required build and non-UI tests pass.
- UI tests run only with owner-confirmed desktop availability and pass.
- Documentation contains no remaining unconditional claim that ordinary double-click always opens
  or always plays.

## Verification Strategy

### Focused automated coverage

- WPF/XAML mechanics tests for editor layout, field bindings, collapse behavior, AutomationIds,
  Settings menu semantics, and central input routing.
- Settings compatibility and persistence tests.
- MainWindow/ViewModel tests for configured action choice and command availability.
- Ordinary-grid row targeting and Folder Tree behavior regression tests.
- Standard and alternate media-key route tests, including exclusive activation and isolated native
  message decoding.
- Existing editor save, playback target, typed-input, shortcut, and UI-state tests.

### Manual acceptance matrix

1. Edit a File disc with Lossy format and inspect the requested left/right order.
2. Edit a File disc with Lossless format and inspect Format, Bit depth, and Sample rate.
3. Repeat both applicable arrangements with Blu-ray discs.
4. Check form layout at normal and enlarged text size and at the minimum supported window size.
5. Set double-click to `Open in editor`; double-click an unselected ordinary row and confirm that
   exact disc opens.
6. Restart; confirm the choice remains and repeat.
7. Set double-click to `Play disc`; double-click a different ordinary row and confirm that exact
   disc plays.
8. Open Folder Tree and confirm double-click still plays the exact physical file regardless of the
   ordinary-row setting.
9. In an ordinary view, select a playable disc and press the physical media play/play-pause key;
   confirm standard handling starts the same target as `Ctrl+P`.
10. Enable `Alternate media key handling`, inspect its tooltip, and repeat; confirm the alternate
    route starts the target once. Restart and confirm the option persists.
11. In Folder Tree, select a playable file and repeat with the route that works reliably; confirm
    exact-file playback.
12. Remove the valid selection or select a non-playable context and press the key; confirm Music
    Library does not claim success or suppress the normal system behavior.
13. Put another application in the foreground and press the key; confirm Music Library does not
    respond.

## Final User Test Instructions

**Prerequisites/setup**

- Close older Music Library instances.
- Use representative File and Blu-ray discs covering lossy and lossless audio metadata.
- Ensure the keyboard media play/play-pause key works normally in Windows.
- Choose ordinary catalog and Folder Tree entries with known playable files.

**Actions and expected success**

1. Open each representative disc in the editor. Expect the approved two-column field
   distribution, no empty gaps from hidden controls, and unchanged saved values.
2. In Settings, select `Open in editor`. Expect exactly one checked choice. Double-click a
   previously unselected ordinary row; expect that disc in the editor.
3. Restart. Expect `Open in editor` still selected.
4. Change to `Play disc`; double-click a different ordinary row. Expect that disc, not the prior
   selection, to play.
5. In Folder Tree, double-click a physical audio row. Expect the exact file to play regardless of
   the Settings choice.
6. Select a playable ordinary disc and press the media key. Expect the same result as `Ctrl+P`.
7. Enable `Alternate media key handling` and repeat. Expect the selected target to play once, and
   expect the option and tooltip to remain available after restart.
8. Repeat in Folder Tree using the reliable route. Expect the selected exact file to play once.
9. With no playable Music Library selection, and then with another application foreground, press
   the media key. Expect Music Library not to intercept it.

**Expected failure/safety result**

- No double-click or media-key action may target a stale prior selection.
- A disabled configured action must not silently perform the alternative action.
- One media-key press must not launch twice.
- Hidden metadata fields must not overwrite or clear stored values.
- No global key interception may occur.

**Where to inspect**

- Editor Media/Label/audio-format area.
- Gear Settings menu check state.
- Main-window selection and status line.
- External player target/file.
- Persisted behavior after restart.

**Cleanup/reset**

- Leave the preferred double-click action selected.
- No database or filesystem cleanup should be required.

Post-completion user test: mandatory.

## Risks And Mitigations

- **Settings compatibility:** use a stable symbolic value and safe default parser.
- **Wrong row targeted:** synchronize clicked-row selection before executing the configured
  command and test an initially unselected row.
- **Behavior drift between shortcuts:** route `Ctrl+P`, WPF media input, and any native fallback
  through one play-attempt method.
- **Duplicate media event:** add a native fallback only when needed and suppress duplicate WPF/
  native handling.
- **Stealing the system media key:** handle only after a valid command executes, only in the
  foreground approved window, and never install a global hook.
- **WPF/driver variability:** expose mutually exclusive standard WPF and alternate
  `WM_APPCOMMAND` routes, with safe persisted defaults and physical-key verification.
- **Folder Tree semantic regression:** explicitly exclude Folder Tree double-click from the
  setting and retain exact-file behavior.
- **Layout drift at scale:** reuse outer grid geometry and verify normal/enlarged text and minimum
  window size.
- **Documentation contradiction:** update every existing unconditional double-click statement in
  one documentation-refresh stage.
