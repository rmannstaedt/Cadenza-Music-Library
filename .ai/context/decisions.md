# Decisions

This file records durable architectural and implementation decisions for MusicLibrary.

It should not become a general architecture guide or progress log.

Use this file for decisions that future sessions should preserve, revisit carefully, or understand before changing related code.

For current architecture, see:

* `.ai/context/architecture.md`

For stable architecture rules, see:

* `.ai/standards/architecture-principles.md`

For detailed WPF result-grid, scrolling, column, and typed-jump mechanics, see:

* `.ai/standards/ui-mechanics.md`

## Decision Format

Each decision should usually include:

* decision
* rationale
* tradeoffs or implications
* related files/areas, where useful

Do not record every small implementation detail here.

## Layer Boundaries

Decision:

* Domain stays dependency-free and contains entities/enums only.
* Application owns use-case abstractions, validation, DTOs/edit models, options, and `LibraryViewProjector`.
* Infrastructure owns EF Core, SQL Server, migrations, CSV import, repositories, and database migration.
* Presentation owns MVVM view models, commands, navigation catalog, grid layout policy, and UI settings storage.
* The WPF executable owns composition and WPF-only mechanics.

Rationale:

This keeps business/application rules testable and prevents persistence/UI details from leaking inward.

Implications:

* Application must not depend on Infrastructure or Presentation.
* Domain must not gain EF, SQL, WPF, or UI dependencies.
* WPF code-behind may contain view mechanics, but not business, persistence, validation, projection, import, or repository logic.

Related:

* `.ai/standards/architecture-principles.md`
* `.ai/context/architecture.md`

## View Projection Belongs In Application

Decision:

`LibraryViewProjector` owns the rules that turn persisted domain data into `LibraryViewRow` records.

Rationale:

View projection rules are application behaviour, not repository/persistence behaviour. The repository should retrieve persisted data; it should not decide how library browsing views are grouped, filtered, or displayed.

Tradeoffs:

* Application contains some user-visible view logic.
* Infrastructure remains simpler and persistence-focused.
* If projection rules continue expanding, strategy extraction may eventually become appropriate.

Related:

* `LibraryViewProjector`
* `DiscRepository`
* `.ai/skills/architecture-review.md`
* `.ai/skills/refactor-planning.md`

## Repositories Stay Persistence-Focused

Decision:

Repository implementations should remain focused on persistence access and persistence-shaped mapping.

Rationale:

Putting UI grouping, display formatting, column rules, or browse-view behaviour into repositories would blur Application/Infrastructure boundaries and make later changes harder.

Implications:

* Filtering/grouping for user-facing views belongs in Application projection or Presentation state, depending on ownership.
* EF and SQL concerns stay in Infrastructure.
* Repositories should not become general-purpose application services.

Related:

* `DiscRepository`
* `MusicLibrary.Infrastructure`
* `MusicLibrary.Application`

## Result Grid Columns Are Rebuilt Per View

Decision:

The result grid rebuilds its columns for each selected view instead of mutating one long-lived column set.

Rationale:

WPF `DataGridColumn` objects can retain visual/state details across visibility, order, and width changes. Rebuilding avoids stale column state leaking between views.

Tradeoffs:

* Column creation remains WPF code-behind mechanics.
* Layout policy still lives in Presentation through `LibraryColumnLayoutViewModel` and `LibraryGridLayout`.
* Rebuilding columns is acceptable because the number of visible columns is small.

Related:

* `MainWindow.xaml.cs`
* `LibraryColumnLayoutViewModel`
* `LibraryGridLayout`
* `.ai/standards/ui-mechanics.md`

## Column Width Persistence

Decision:

Result-grid widths are persisted per view in `%APPDATA%\MusicLibrary\column-widths.json`.

Rules:

* Save usable absolute widths only.
* Ignore widths below `LibraryGridLayout.MinimumStoredColumnWidth`.
* Do not reapply persisted widths during every layout property change.
* Treat view/category names as persisted keys.

Rationale:

Broad reapplication fights WPF resize gestures and can prevent the user from shrinking columns. Persisting per view preserves useful layout customisation without mixing layout policy into persistence or domain logic.

Tradeoffs:

* Renaming view/category keys can invalidate saved column widths.
* Column-width behaviour must be tested across startup, view switching, manual resizing, and reload.

Related:

* `JsonUserSettingsStore`
* `LibraryGridLayout`
* `LibraryColumnLayoutViewModel`
* `.ai/standards/ui-mechanics.md`

## Header Sorting Disabled

Decision:

Result-grid header-click sorting is disabled.

Rationale:

Accidental header clicks during column resize changed ordering inside categories. View ordering belongs to `LibraryBrowserViewModel`, not ad hoc `DataGrid` header state.

Implications:

* Sorting/grouping remains ViewModel-owned.
* The result grid behaves as a controlled browser/selector rather than a spreadsheet.

Related:

* `LibraryBrowserViewModel`
* `MainWindow.xaml`
* `MainWindow.xaml.cs`

## Result Grid Is Row-Oriented

Decision:

The result grid uses:

* full-row selection
* no row headers
* suppressed cell focus rectangles

Rationale:

The app is a browsing/editing selector, not a spreadsheet. Cell focus was visually confusing and could leave stale focus rectangles.

Implications:

* Keyboard navigation should remain row/view oriented.
* UI mechanics should preserve row selection semantics.

Related:

* `MainWindow.xaml`
* `MainWindow.xaml.cs`
* `.ai/standards/ui-mechanics.md`

## Navigation Category Opens Default Index View

Decision:

Clicking a navigation category selects and opens that category's `index` child view.

Rationale:

Category nodes are meaningful navigation targets, and `index` is the default view for a category.

Implications:

* The navigation tree remains the source of selected views.
* Category selection must preserve visible selected-row feedback even when focus moves away.

Related:

* `LibraryBrowserViewModel`
* navigation tree mechanics
* `.ai/standards/ui-mechanics.md`

## Typed Jump Navigation

Decision:

Typed jump is handled at the window level, except in text-entry controls.

Rules:

* Buffer letters/digits.
* Jump only after `max(500ms, Windows keyboard repeat delay)`.
* Grouped views match `LibraryViewRow.Category`.
* Flat views match the first visible column.
* Grouped positioning uses measured previous-row anchoring so group headers remain visible.

Rationale:

Keyboard browsing should work after startup or after selecting a view without requiring an extra click in the result grid.

Tradeoffs:

* Window-level handling requires careful filtering so text-entry controls behave normally.
* Grouped views require measured WPF positioning rather than simple `ScrollIntoView`.

Related:

* `MainWindow.xaml.cs`
* `LibraryViewRow`
* `LibraryColumnLayoutViewModel`
* `.ai/standards/ui-mechanics.md`

## WPF Scroll Positioning Must Be Measured

Decision:

Do not rely on `ScrollIntoView` placement for precise row positioning.

Use measured realized visuals where possible:

* row viewport top
* realized anchor row position
* realized anchor row height

Rationale:

`ScrollIntoView` guarantees visibility, not top alignment. Grouped typed-jump behaviour needs predictable positioning so category/subcategory headers remain visible.

Implications:

* Downward jumps may require a delayed dispatcher pass because virtualization/realization may not have completed.
* Hardcoded header heights should be avoided when measured visuals are available.
* Changes to scrolling should be manually tested in grouped and flat views.

Related:

* `MainWindow.xaml.cs`
* `.ai/standards/ui-mechanics.md`

## Column Virtualization Remains Disabled For Result Grid

Decision:

Column virtualization remains disabled for the result grid unless there is a measured reason to re-enable it.

Rationale:

The app has few visible columns, and dynamically rebuilt view-specific columns previously interacted badly with stale virtualized visuals.

Tradeoffs:

* Disabling column virtualization may be theoretically less optimal for very wide grids.
* In this app, the reliability and simplicity tradeoff is currently preferable.

Related:

* `MainWindow.xaml`
* result-grid mechanics
* `.ai/standards/ui-mechanics.md`

## Build Verification With Running App

Decision:

When the running WPF app locks output DLLs, compile to a temporary output path:

`dotnet build MusicLibrary.csproj -p:OutDir=C:\Tmp\MusicLibraryBuild\`

Rationale:

This verifies compilation without requiring the user to close the running app.

Implications:

* Normal full-solution build remains preferred when possible.
* Temporary-output builds are acceptable for compile verification when the running app locks DLLs.

Related:

* `README.md`
* `AGENTS.md`
* `.ai/standards/coding-standards.md`
