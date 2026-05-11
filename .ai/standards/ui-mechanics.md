# UI Mechanics Standard

This file records WPF-specific lessons for the MusicLibrary result view.

## Ownership

- WPF-only mechanics may live in `MainWindow.xaml.cs`.
- Business rules, filtering, projection, persistence, and validation must not move into code-behind.
- Layout policy belongs in Presentation view models/helpers such as `LibraryColumnLayoutViewModel` and `LibraryGridLayout`.

## Result Grid

- Treat the result grid as row-oriented, not cell-oriented.
- Keep full-row selection.
- Suppress cell focus rectangles.
- Hide row headers.
- Disable header-click sorting.
- Rebuild columns per selected view; do not mutate one long-lived set of WPF columns across views.
- Do not reapply saved widths during every layout property notification.
- Keep column virtualization disabled unless there is a measured reason to re-enable it.

## Column Widths

- Persist widths per view in `%APPDATA%\MusicLibrary\column-widths.json`.
- Ignore saved widths below `LibraryGridLayout.MinimumStoredColumnWidth`.
- Save actual widths after resize completion.

## Navigation Tree

- Selecting a category opens its default `index` child view.
- Keep selected tree row visibly selected when focus moves away.
- Full-row tree hit testing belongs to WPF mechanics.

## Typed Jump

- Handle typed jump at the window level so it works after startup and after selecting a view.
- Ignore text-entry controls.
- Buffer letters/digits until `max(500ms, Windows keyboard repeat delay)`.
- Grouped views match `LibraryViewRow.Category`.
- Flat views match the first visible column.
- In grouped views, use measured previous-row anchoring to preserve category/subcategory headers.
- Do not rely on `ScrollIntoView` placement.
- Test upward and downward jumps separately.
