# UI Mechanics Standard

This file records WPF-specific mechanics, pitfalls, and tested behaviour for the Cadenza result and editor surfaces.

Use this file when changing:

* `MainWindow.xaml`
* `MainWindow.xaml.cs`
* `EditorWindow.xaml`
* `EditorWindow.xaml.cs`
* editable selector, binding, or record-transition behaviour
* result-grid behaviour
* navigation tree behaviour
* typed-jump behaviour
* live search behaviour
* keyboard routing
* scrolling
* result-row loading and publication
* column rebuilding
* column-width persistence
* layout mechanics involving WPF visuals

This file is not a general UI design guide. It exists to preserve hard-won WPF behaviour knowledge and prevent regressions.

## Ownership

* WPF-only mechanics may live in `MainWindow.xaml.cs`.
* Business rules, filtering, projection, persistence, import, and validation must not move into code-behind.
* Layout policy belongs in Presentation view models/helpers such as `LibraryColumnLayoutViewModel` and `LibraryGridLayout`.
* View projection rules belong in Application, especially `LibraryViewProjector`.
* Code-behind may coordinate WPF controls, visual-tree measurement, keyboard routing, dispatcher timing, scrolling, and hit testing.
* Code-behind must not decide domain meaning, persistence behaviour, or catalog/view rules.

## Editable Controls And User Intent

Programmatic or framework-generated selection/current-item changes are not catalog edits. Loading a record, changing `DataContext`, replacing `ItemsSource`, moving an `ICollectionView` current item, resetting a selector, reusing a window, or reopening an editor must not write a value to the editable model unless a validated user action explicitly commits it.

For editable selectors and other stateful inputs:

* inventory every write path into the model, including binding update triggers, `SelectedItem`/`SelectedValue`, editable `ComboBox.Text`, validation/converters, event handlers, commands, selection/current-item synchronization, and deferred dispatcher callbacks;
* do not allow a long-lived suggestion collection or its default collection view to transfer mutable current-item/selection state between records or controls; disable implicit current-item synchronization or provide an explicitly isolated view as appropriate;
* when source updates are coordinated by view mechanics, use explicit source-update timing and refresh the target deliberately when the record changes;
* during record or `DataContext` replacement, close transient popups, clear stale selector state, and suppress edit handlers until the new model is fully established;
* deferred work must capture and validate the exact record/ViewModel identity for which it was scheduled before it writes or restores control state;
* discard/close must not leave a mutation in the persisted record, a reused ViewModel, a shared item source, or the next editor session.

A regression test for cross-record contamination must create the contaminating state before inspecting the target: edit and save record A, open record B, verify untouched fields, close/discard, reopen record B, and verify again. Exercise a further record transition when the same controls or item sources are reused. Verify both the visible form and persisted data. Source/XAML assertions are useful guards, but they do not replace this lifecycle scenario.

Performed by completion runs only for text insertion, never pure deletion or undo/redo. A caret at zero has no backward-search prefix; deleting initial selected lines can legitimately leave a leading CRLF. PerformerTextCompletion owns these WPF text mechanics, preserves the Text binding with SetCurrentValue, and suppresses only its own reentrant completion changes through a try/finally guard. Windowless STA tests exercise native Delete/Backspace commands and routed text input; connected-editor native undo and desktop focus remain manual/UI acceptance checks.

## Result Grid

Treat the result grid as row-oriented, not cell-oriented.

Keep:

* full-row selection
* deterministic Shift+Up/Down and Shift-click range selection anchored to the visibly selected row
* suppressed cell focus rectangles
* hidden row headers
* ViewModel-owned sorting/grouping
* header-click sorting routed through the ViewModel so categories and subcategories remain intact
* rebuilt columns per selected view

WPF grouped views may retain group-header order from the underlying source arrival sequence even when `ListCollectionView` item enumeration follows numeric sort descriptions. Folder Tree bulk publication therefore preorders source rows by Disc ID and relative-folder group before replacing the collection. Regression tests for grouped ordering must assert `RowsView.Groups`, not only the flattened row enumeration.

Folder Tree owns a separate grouped physical-file grid. A catalog `List files` jump must align the requested Disc ID heading at the physical-row viewport top, keep the relative-folder heading directly above the selected resolved candidate file, and transfer keyboard focus into that grid. Use the ordinary catalog grid's measured previous-row anchor pattern: realize the row before the requested group, align it, advance by its measured height, then focus the grid and establish the requested selection/current cell before final placement. A distant grouped row may not be realized by the first `ScrollIntoView`; continue from actual layout and container-generation events while the newest positioning request remains current. Never use a fixed dispatcher-pass count as proof of success. The pending ViewModel request is versioned and remains pending until WPF confirms the exact measured invariant; unload cancels only the current visual attempt, not the request. A loaded reusable pane may change `DataContext` without another `Loaded` event, so persist the former pane state, replace the selection-event subscription, restore the new pane state, and replay its pending selection when `DataContext` changes. Only then may the command report `Showing files...`. Enable trailing scroll extent only for the `List files` operation that needs final-group top alignment, and release it before ordinary navigation or a superseding interaction. Intercept Up/Down, Page Up/Page Down, Home/End on the containing pane before `DataGrid` class handling. When Folder Tree is active, the main window must also route those six keys into the selected physical-file grid from startup/window, navigation-tree, tab-strip, and command-chrome focus. Do not intercept them from text-entry controls, and do not include Left/Right in this global route. Clamp page targets at collection boundaries; do not reuse a negative index as an unsupported-key sentinel.

Standard vertical browsing belongs to one shared grid-navigation contract. Both ordinary and Folder Tree grids must resolve Up/Down/Page Up/Page Down/Home/End and Ctrl+Home/Ctrl+End through the same target calculation, page clamping, topmost-visible fallback when the remembered selection is absent, positioning generation, and boundary realization. Selecting the first/last item and calling `ScrollIntoView` is not sufficient in a large grouped grid with pixel virtualization: complete selection/current-cell state before final alignment, advance from observable layout/container state, and accept completion only when measured geometry satisfies the requested invariant. A narrowly scoped exact-target `RequestBringIntoView` guard must prevent late framework work from undoing completed placement, and must clear on a superseding request, changed selection, unload, cancellation, or direct pointer interaction. Folder Tree's trailing viewport reserve exists only to support explicit `List files` group-at-top positioning; it must not leave blank space beneath the final row during ordinary End, Down, or PageDown navigation.

Do not mutate one long-lived set of WPF `DataGridColumn` instances across views.

Columns should be rebuilt per selected view to avoid stale WPF visual or column state leaking between views.

Keep column virtualization disabled unless there is a measured reason to re-enable it and grouped/flat result views have been retested.

## Column Widths

* Persist widths per view in `%APPDATA%\visualtech.dk\Cadenza\column-widths.json`.
* Treat view/category names as persisted keys.
* Ignore saved widths below `LibraryGridLayout.MinimumStoredColumnWidth`.
* Save actual widths after resize completion.
* Do not reapply saved widths during every layout property notification.
* Do not let automatic layout refresh fight active user resize gestures.
* If column-width behaviour changes, test startup restore, view switching, manual resize, and persisted width reload.

## Navigation Tree

* The navigation tree is the source of selected views.
* Selecting a category opens its default `index` child view.
* Keep the selected tree row visibly selected when focus moves away.
* Full-row tree hit testing belongs to WPF mechanics.
* Do not require the user to click exactly on the tree item text.
* Be careful changing view/category names because they may be persisted in UI state or column settings.

## Typed Jump

Typed jump is a WPF interaction mechanic and is currently handled at the window level.

Rules:

* Handle typed jump at the window level so it works after startup and after selecting a view.
* Ignore text-entry controls such as search boxes, editor text boxes, and combo boxes.
* Accept letters and digits only.
* Buffer typed input until `max(500ms, Windows keyboard repeat delay)`.
* Resolve each completed typed prefix from the beginning of the current result set; the current selection does not constrain a new typed-jump sequence.
* A successful typed jump focuses the result grid so Enter and subsequent browsing keys operate on the matched row.
* Window-level Enter opens the selected result row after window-level navigation, but must not intercept Enter from buttons, menus, or text-entry controls.
* Main-window Ctrl+F, Ctrl+D, Ctrl+T, and Ctrl+E are routed before focus-specific browsing handling so they work from startup without a preparatory click.
* Main-window media play/pause is contextual playback, matching Ctrl+P for the active ordinary or Folder Tree surface. Consume native `WM_APPCOMMAND` at the window boundary in both modes; standard mode additionally accepts WPF `Key.MediaPlayPause`, while alternate mode is native-only.
* Media-key handling is foreground-window scoped and non-greedy: do not mark WPF input or a native window message handled unless the contextual playback command actually executes. When a native application command is handled, return Win32 `TRUE` as well as setting the WPF hook's handled flag so the command cannot fall through to the shell.
* Reloading an already-open detached editor from a view-pane selection change must not activate the editor or move keyboard focus away from the view pane.
* Grouped views match `LibraryViewRow.Category`.
* Flat views match the first visible column.
* Folder Tree typed jump accepts digits only, matches the unpadded `DiscIndex` from the beginning of the active pane's currently filtered rows, selects the first matching physical row, preserves its group context, and focuses the physical grid. The same pane-owned mechanic must work in direct, tabbed, and detached Folder Tree surfaces.
* In grouped views, use measured previous-row anchoring to preserve category/subcategory headers.
* If the matched grouped row is the first displayed row, scroll to top and select it.
* Do not rely on `ScrollIntoView` placement; it guarantees visibility, not exact placement.

## Search And Complete-Result Publication

Live search is expected to feel responsive while still updating the displayed rows.

Rules:

* Typing in the search box must update the visible search text before expensive result updates run.
* The Clear button and Escape clear the search and return focus to the view pane.
* Folder Tree follows the same Clear/Escape focus-return rule. Its search controls remain left-aligned as one group, visually separated from the folder-conversion actions.
* Search result updates must not open, close, save, discard, or reload the editor window.
* Startup and view changes must not publish preview rows or an incomplete first batch before the complete current result is available.
* A scoped startup may show truthful non-modal filepath-loading status while SQL membership is unavailable, followed directly by the complete result.
* Background catalog/cache preload must not publish rows into the visible grid.
* A filepath snapshot notification must reload a scoped catalog view only when the selected scope's catalog-disc membership changed. A redundant notification must not cancel an in-flight current load.

Be careful with dispatcher priority changes. The final publication may yield at background priority first so already-queued input and truthful loading state can render before the complete collection replacement.
View models should use `IUiRenderScheduler` for render/background coordination; WPF dispatcher-priority details belong in the WPF executable implementation.
`LibraryRowsLoader` owns complete-result loading, atomic publication, scope-membership comparison, caching, and preload coordination; keep `LibraryBrowserViewModel` focused on navigation, search text, grouping, and selection state.

## Scrolling And Realization

WPF scrolling and virtualization can be timing-sensitive.

Important lessons:

* `ScrollIntoView` may not place a row where expected.
* A row may need to be realized before it can be measured.
* Downward jumps must remain pending while realization/layout is incomplete. Advance from container/layout state and confirm the measured invariant at dispatcher idle; do not treat an elapsed delay or fixed dispatcher-pass count as proof.
* Avoid hardcoded header heights when measured WPF visuals are available.
* Prefer measuring realized visuals over guessing layout offsets.
* After scroll or realization changes, update layout before relying on visual measurements.
* Under recycling virtualization, a margin on the final `DataGridRow` does not create reliable usable scroll extent. If a command needs temporary trailing range, apply it to the virtualizing items panel and clear it before ordinary navigation.

## Manual Test Checklist

When changing result-grid, navigation, scrolling, or typed-jump mechanics, test:

* startup selected view restore
* selecting a category opens its default `index` child view
* selected navigation row remains visible when focus moves away
* grouped views
* flat views
* upward typed jump
* downward typed jump
* first-category typed jump
* nested grouped views such as `Music: Baroque > instrument`
* flat views such as `Music: Modern > index`
* category/subcategory headers remain visible after grouped jumps
* Folder Tree `List files` aligns the Disc ID/relative-folder context at the viewport top and preserves the exact selected resolved candidate file, including a distant final group
* Folder Tree Up/Down, Page Up/Page Down, Home/End navigation remains continuous across virtualized page jumps
* ordinary and Folder Tree Home/End share first/last boundary placement, with the final row at the viewport bottom rather than above a command-specific trailing reserve
* navigation with a remembered selection filtered out begins from the topmost displayed row in both result grids
* manual column resize
* persisted column widths after restart
* switching between views with different visible columns
* typing into text-entry controls does not trigger typed jump
* Shift+Up/Down extends and contracts a contiguous result-grid selection in both directions
* Shift-click selects a contiguous range from the visibly selected row after ordinary arrow navigation
* clicking a single row resets the Shift+Up/Down anchor to that row
* ordinary Up/Down navigation resets the Shift+Up/Down anchor to the newly selected row
* live search text remains responsive while results update
* startup/view switching publishes no transient preview or partial result set
* terminal startup-scan notification does not redraw a scoped catalog view when membership is unchanged
* ordinary double-click follows each remembered setting without falling back when the configured action is unavailable
* standard and alternate media-key modes each invoke contextual playback once, only from the active main window; handled native input returns `TRUE` and does not reach other media applications

When changing editor bindings, editable selectors, or record-transition mechanics, also test:

* edit and save record A, then open record B and confirm every untouched field retains B's value
* close/discard record B, reopen it, and confirm no transient selector or binding state was persisted
* move on to record C and confirm state from neither A nor B appears
* repeat with keyboard and pointer selection where both paths are supported
* verify the stored record as well as the visible control values

## Comments Near WPF Traps

When changing non-obvious WPF mechanics, add or maintain short comments explaining why the code is written that way.

Good comment targets:

* measured previous-row anchoring
* dispatcher-delayed scrolling
* suppression of cell focus visuals
* header sorting that preserves grouping
* disabled column virtualization
* column rebuilds per view
* avoiding repeated width reapplication

Avoid comments that merely restate obvious code.

A stale WPF mechanics comment is a regression risk.
