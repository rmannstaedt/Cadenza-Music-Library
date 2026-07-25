# UI Mechanics Standard

This file records WPF-specific mechanics, pitfalls, and tested behaviour for the MusicLibrary result view.

Use this file when changing:

* `MainWindow.xaml`
* `MainWindow.xaml.cs`
* result-grid behaviour
* navigation tree behaviour
* typed-jump behaviour
* live search behaviour
* keyboard routing
* scrolling
* progressive row loading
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

Folder Tree owns a separate grouped physical-file grid. A catalog `List files` jump must align the requested Disc ID heading at the physical-row viewport top, keep the relative-folder heading directly above the selected first file, and transfer keyboard focus into that grid. Use the ordinary catalog grid's measured previous-row anchor pattern: realize the row before the requested group, align it, advance by its measured height, then focus the grid and reassert the requested selection/current cell. A distant grouped row may not be realized by the first `ScrollIntoView`; use bounded post-render retries tied to the latest positioning generation rather than treating selection state or status text alone as visible success. The pending ViewModel request is versioned and remains pending until WPF confirms stable success or bounded failure; unload cancels only the current visual attempt, not the request. A loaded reusable pane may change `DataContext` without another `Loaded` event, so persist the former pane state, replace the selection-event subscription, restore the new pane state, and replay its pending selection when `DataContext` changes. Only then may the command report `Showing files...`. Preserve enough trailing scroll extent for the final group without inserting fake physical rows. Intercept Up/Down, Page Up/Page Down, Home/End on the containing pane before `DataGrid` class handling. When Folder Tree is active, the main window must also route those six keys into the selected physical-file grid from startup/window, navigation-tree, tab-strip, and command-chrome focus. Do not intercept them from text-entry controls, and do not include Left/Right in this global route. Clamp page targets at collection boundaries; do not reuse a negative index as an unsupported-key sentinel.

Standard vertical browsing belongs to one shared grid-navigation contract. Both ordinary and Folder Tree grids must resolve Up/Down/Page Up/Page Down/Home/End and Ctrl+Home/Ctrl+End through the same target calculation, page clamping, topmost-visible fallback when the remembered selection is absent, positioning generation, and boundary realization. Selecting the first/last item and calling `ScrollIntoView` is not sufficient in a large grouped grid with pixel virtualization: complete selection/current-cell state before final alignment, use bounded generation-guarded passes, and require stability across delayed dispatcher turns before accepting first-row or final-row placement. Reasserting the current cell after final alignment can queue a later WPF `BringIntoView` and silently undo the correct result. Folder Tree's trailing viewport reserve exists only to support explicit `List files` group-at-top positioning; it must not leave blank space beneath the final row during ordinary End, Down, or PageDown navigation.

Do not mutate one long-lived set of WPF `DataGridColumn` instances across views.

Columns should be rebuilt per selected view to avoid stale WPF visual or column state leaking between views.

Keep column virtualization disabled unless there is a measured reason to re-enable it and grouped/flat result views have been retested.

## Column Widths

* Persist widths per view in `%APPDATA%\visualtech.dk\MusicLibrary\column-widths.json`.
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
* Reloading an already-open detached editor from a view-pane selection change must not activate the editor or move keyboard focus away from the view pane.
* Grouped views match `LibraryViewRow.Category`.
* Flat views match the first visible column.
* Folder Tree typed jump accepts digits only, matches the unpadded `DiscIndex` from the beginning of the active pane's currently filtered rows, selects the first matching physical row, preserves its group context, and focuses the physical grid. The same pane-owned mechanic must work in direct, tabbed, and detached Folder Tree surfaces.
* In grouped views, use measured previous-row anchoring to preserve category/subcategory headers.
* If the matched grouped row is the first displayed row, scroll to top and select it.
* Do not rely on `ScrollIntoView` placement; it guarantees visibility, not exact placement.

## Search And Progressive Loading

Live search is expected to feel responsive while still updating the displayed rows.

Rules:

* Typing in the search box must update the visible search text before expensive result updates run.
* The Clear button and Escape clear the search and return focus to the view pane.
* Folder Tree follows the same Clear/Escape focus-return rule. Its search controls remain left-aligned as one group, visually separated from the folder-conversion actions.
* Search result updates must not open, close, save, discard, or reload the editor window.
* Startup and view changes may show preview rows before the full result set is loaded.
* Preview rows must remain visible while the full result set is still loading; do not clear the grid to an empty state between preview and full data.
* The first full-load batch should be small enough to render quickly. Later batches should be large enough to avoid many incremental UI refreshes.
* While loading is incomplete, status text should explicitly say that loading is still in progress.

Be careful with dispatcher priority changes. A render-yield may be necessary before starting a heavier full-result update so WPF can paint preview rows.
View models should use `IUiRenderScheduler` for this coordination; WPF dispatcher-priority details belong in the WPF executable implementation.
`LibraryRowsLoader` owns preview/full row batching, caching, and preload coordination; keep `LibraryBrowserViewModel` focused on navigation, search text, grouping, and selection state.

## Scrolling And Realization

WPF scrolling and virtualization can be timing-sensitive.

Important lessons:

* `ScrollIntoView` may not place a row where expected.
* A row may need to be realized before it can be measured.
* Downward jumps may need a delayed dispatcher pass because realization/layout may not have completed.
* Avoid hardcoded header heights when measured WPF visuals are available.
* Prefer measuring realized visuals over guessing layout offsets.
* After scroll or realization changes, update layout before relying on visual measurements.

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
* Folder Tree `List files` aligns the Disc ID/relative-folder context at the viewport top and preserves the exact selected first file, including a distant final group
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
* startup/view switching never flashes from preview rows to an empty grid while loading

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
