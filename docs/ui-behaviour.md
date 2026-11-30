# Cadenza UI Behaviour

This document describes user-visible behaviour in the WPF application.

The product name shown by the main window, About dialog, Quick Reference, settings guidance, and application messages is Cadenza. Existing internal automation IDs and persisted view/settings keys remain stable across the rename.

For this document, “view navigation tree” means the navigation control used to select views and categories.

For this document, “view pane” means the main row-based data display area of the application, regardless of the specific WPF control used to implement it.

For this document, “editor window” means the separate window used to edit the selected disc and its tracks.

## UI-01 — The application window is resizable

- UI-01.1 The application window can be resized by the user to fit their screen and preferences.
- UI-01.2 The application window cannot be resized smaller than a defined minimum size to ensure usability.
- UI-01.3 Every ordinary resizable Cadenza window provides a stable resize cursor and drag target on each edge and corner. The target extends slightly inward without replacing the standard Windows title bar or caption buttons, and is inactive while the window is maximized.

## UI-02 — The application window state is persisted

- UI-02.1 The application window state (size, position, and maximised state) is saved on close and restored on startup.
- UI-02.2 If the restored window is wholly or partially off-screen, the application must adjust the window position to ensure it is visible on the current display configuration.
- UI-02.3 Missing or malformed noncritical UI settings are ignored so the application can open with default window, view, and column state.

## UI-03 — Startup restores the previous selected view when possible

- UI-03.1 On startup, the application restores the previously selected view if that view still exists.
- UI-03.2 If no saved view exists, or the saved view is no longer available, the application selects the default `Music > index` view.

## UI-04 — The navigation tree determines the selected view

- UI-04.1 The selected library view is determined by the view navigation tree.
- UI-04.2 Selecting a category node in the view navigation tree expands that category.
- UI-04.3 Selecting a category node in the view navigation tree opens that category’s default/index child view.
- UI-04.4 Selecting a view node selects the exact view for that node.
- UI-04.5 The view navigation tree may include visual separator space between view families. Separator space is not a selectable category or view.
- UI-04.6 Category labels may omit redundant display prefixes such as `Music: `, but internal category keys remain stable for view selection, saved UI state, and column widths.
- UI-04.7 Clicking a category's expand/collapse triangle changes only that category's expanded state. It does not select the category, replace the selected child view with `index`, or change the displayed library rows.

## UI-05 — Parent navigation categories expand for the selected view

- UI-05.1 When a child view is selected, by any means, its parent categories in the view navigation tree are expanded so the selected view is visible in the navigation tree.

## UI-06 — The view pane is a row browser

- UI-06.1 The view pane displays the data for the view.
- UI-06.2 The view pane is row-based and will generally display multiple columns of data for each row.
- UI-06.3 The view pane supports selecting rows, but not individual cells.
- UI-06.4 Empty categories and rows are not displayed in the view pane.

## UI-07 — The selected view determines the grouping (categories shown) of the displayed rows

- UI-07.1 The selected view determines the categories displayed for the data displayed.
- UI-07.2 The view pane always displays all categories expanded.
- UI-07.3 It is not possible to collapse categories in the view pane.

## UI-08 — The selected view determines which rows are included in the view pane

- UI-08.1 The view definition determines which rows are included in the view pane based on the underlying data and any filters defined for the view.
- UI-08.2 The view pane only displays rows that match the selected view definition and filters.
- UI-08.3 If a disc or track does not match the selected view definition or filters, it is not included in the view pane.
- UI-08.4 In track-based views, if only some tracks on a disc match the selected view definition or filters, only those matching tracks are included.
- UI-08.5 In disc-based views, a disc is included if at least one of its tracks matches the selected view definition or filters.
- UI-08.6 In ordinary `index` and `performed by` views beneath the navigation divider, a blank stored `performed by` is projected from `composer` for display and grouping. Explicit performer text wins, and no catalog field is changed. Classical-side and general `Music` views retain their existing projection.

## UI-09 — Sorting is controlled by the application

- UI-09.1 The application determines grouping and sorting for each view.
- UI-09.2 The default row sort within each category or subcategory is the first visible non-category column.
- UI-09.3 Clicking a visible column header sorts rows by that column within the current category or subcategory.
- UI-09.4 Repeated clicks on the same column header toggle ascending and descending sort direction.
- UI-09.5 Header sorting must not flatten grouped views, remove categories, or replace the selected view definition.
- UI-09.6 Opus sorting uses a hidden normalized natural-sort key so each numeric token sorts numerically, spaces in opus identifiers are ignored for ordering, dotted values such as `7.9` and `7.11` sort by numeric components, and the displayed opus text remains unchanged.
- UI-09.7 Categorized `index` views order disc category groups by numeric `DiscIndex`, not by the formatted category header text.
- UI-09.8 Track-title sorting uses a hidden natural-sort key so numeric tokens sort numerically, for example `Symphony no. 2` before `Symphony no. 10`, while displayed titles remain unchanged.
- UI-09.9 When the default unsearched Music index uses verified saved positions, equal title and opus keys within a group follow catalog track number and then internal Track ID. Those positions use the active comparison culture. The normal view sort applies while positions are being prepared or when another sort is active.

## UI-10 — The view determines columns to display

- UI-10.1 The visible columns and their order depend on the selected view.
- UI-10.2 The view does not enable changing column visibility or order.

## UI-11 — The user may change column widths

- UI-11.1 Column widths are saved and restored per view.
- UI-11.2 Only known visible columns have their widths saved.
- UI-11.3 Stored column widths below the application-defined minimum restored column width are ignored to avoid restoring unusable column sizes.

## UI-12 — The selected row context is remembered per view within the user session
- UI-12.1 When the selected view changes, the application remembers the currently selected row for the previously selected view.
- UI-12.2 When the user returns to a view during the same application session, the application restores the row that was last selected in that view, if that row still exists in the view’s current result set.
- UI-12.3 Remembered row selection is based on the row’s underlying stable data identity, not its visual row index.
- UI-12.4 When a remembered row is restored in a flat view, the view pane scrolls as needed to make the selected row visible.
- UI-12.5 When a remembered row is restored in a grouped view, the view pane scrolls as needed to make the selected row visible together with its relevant group context, where possible.
- UI-12.6 The relevant group context consists of the selected row’s category header and, where applicable, subcategory header.
- UI-12.7 In grouped views, the restored selected row should be positioned near the top of the view pane while keeping its category and subcategory visible above it, where possible.
- UI-12.8 If the selected row is too close to the beginning of the result set, or if the group context cannot fully fit above the selected row, the application displays as much of the relevant context as possible.
- UI-12.9 If the previously selected row no longer exists in the view’s current result set, the application selects the first available row in that view as a restoration fallback.
- UI-12.10 The restoration fallback in UI-12.9 applies only when returning to a view. It does not change the general no-selection keyboard navigation behaviour defined in UI-14 and UI-15.
- UI-12.11 If the view has no rows, no row is selected.
- UI-12.12 The remembered selected row is not persisted across application sessions.
- UI-12.13 UI-12 applies to per-view selected-row context restoration. It does not define persistence of arbitrary vertical scroll offset, horizontal scroll position, window size, or window position.

## UI-13 — The application distinguishes browsing focus from editing focus

- UI-13.1 The application supports browsing interactions in the view pane and editing interactions in the editor window.
- UI-13.2 Browsing interactions apply when keyboard focus is in the view pane, the view navigation tree, or the main browsing window outside text-entry controls, including the startup/default focus state.
- UI-13.3 Browsing interactions do not apply when keyboard focus is in the editor window, search box, text box, combo box, or other text-entry control.
- UI-13.4 Editing interactions apply when keyboard focus is in the editor window.

## UI-14 — Keyboard navigation supports row browsing in view pane while in browsing mode

- UI-14.1 While in browsing mode, the application supports keyboard navigation in the view pane.
- UI-14.2 While in browsing mode, navigation keys affect the selected row in the view pane, not the view navigation tree.
- UI-14.3 If no row is currently selected, the use of any navigation key acts as if the current selection is the topmost data row shown in the view pane.
- UI-14.4 Using any vertical navigation key moves the selection to a new row in the view pane and scrolls the view pane to ensure the selected row is visible.
- UI-14.5 Key mapping:
  * Up            Previous row
  * Down          Next row
  * PageUp        Previous page of rows
  * PageDown      Next page of rows
  * Home          First row in the current view pane result set, preserving the current horizontal scroll position
  * End           Last row in the current view pane result set, preserving the current horizontal scroll position
  * Ctrl+Home     First row in the current view pane result set, with leftmost horizontal scroll position
  * Ctrl+End      Last row in the current view pane result set, with leftmost horizontal scroll position
  * Left/Right    Horizontal scroll, one column per key press where possible.
- UI-14.6 Shift+Up, Shift+Down, and Shift-click extend or contract a contiguous row selection from the visibly selected row selection anchor.
- UI-14.7 Clicking a single row without Shift or moving with an ordinary navigation key resets the range anchor to the visibly selected row.
- UI-14.8 Main-window shortcuts work from the startup/default browsing focus state: `Ctrl+F` focuses and selects the current text in the view Search box; `Ctrl+D` starts a new disc without requiring a selected row; `Ctrl+T` starts a new track when a row is selected; and `Ctrl+E` opens the selected track for editing.
- UI-14.9 In an ordinary catalog view, `Ctrl+P` invokes `Play disc`, `Ctrl+L` invokes `List files`, and `Ctrl+O` invokes `Open folder` for exactly one eligible selected disc. In Folder Tree, `Ctrl+P` plays the exact selected physical FLAC and `Ctrl+O` opens the selected folder or physical file's containing folder; `Ctrl+L` has no Folder Tree action.
- UI-14.10 Standard vertical target and boundary behavior is shared by ordinary and Folder Tree result grids. Reaching the first row places it at the start with available group context; reaching the final row through Down, PageDown, End, or Ctrl+End places it at the bottom of the viewport. Command-specific extra scroll extent must not leave a blank viewport beneath ordinary browsing results.
- UI-14.11 While the main window is active, media play/pause invokes the same contextual action as `Ctrl+P`. Native Windows `APPCOMMAND_MEDIA_PLAY_PAUSE` is consumed at the window boundary in both modes and returns the Win32 handled result after playback executes, preventing shell fall-through. Standard mode additionally accepts WPF `MediaPlayPause`; `Alternate media key handling` disables that supplementary WPF route for setups where native delivery is more reliable. Neither route handles input when the current playback command cannot execute.

## UI-15 — Typed jump

- UI-15.1 Typing while the application is in browsing mode moves the selection to the first row in the current result set matching the typed prefix.
- UI-15.2 Typed jump accepts letters and digits.
- UI-15.3 In grouped views, typed jump matches row category.
- UI-15.4 In flat views, typed jump matches the first visible column.
- UI-15.5 Each typed-jump sequence searches from the beginning of the current result set, independently of the current selection.
- UI-15.6 Letters and digits entered before the keyboard buffer timeout form one typed prefix. After the timeout resolves and clears that prefix, the next character starts a new search from the beginning.
- UI-15.7 If no row matches the typed prefix, the selection does not change.
- UI-15.8 A successful typed jump moves keyboard focus to the view pane so immediate browsing commands, including Enter, apply to the matched row.

## UI-16 — Search input and matching

- UI-16.1 The application supports data search by means of a search box.
- UI-16.2 Placing keyboard focus in the search box does not change the currently selected row.
- UI-16.3 Search is a free-text match against the searchable display fields defined for the current view.
- UI-16.4 Search is always case-insensitive.
- UI-16.5 Words in the search input are treated as separate search terms.
- UI-16.6 A data row matches the search only if its searchable display fields match all search terms, in any order.
- UI-16.7 Words are defined as sequences of letters and digits; punctuation and whitespace are treated as separators.
- UI-16.8 Displayed search results update as the search text changes.

## UI-17 — Search result scope and searchable fields

- UI-17.1 Search is applied to all rows belonging to the currently selected view in the view navigation tree.
- UI-17.2 Search applies to the selected view as a whole, regardless of the currently selected category within that view.
- UI-17.3 Search narrows the current view data that are displayed; it does not change the selected view or the data available to the view.
- UI-17.4 Search does not change the view navigation tree selection.
- UI-17.5 When the search box is cleared, the unfiltered data for the current view is displayed again.
- UI-17.6 Searchable fields are the disc index plus user-editable disc and track fields exposed by the editor form.
- UI-17.7 Search does not include internal database identities, technical keys, or fields that are not exposed for editing in the editor form. The user-visible disc index is searchable and can be edited only through the explicit `Edit disc ID` action.
- UI-17.8 For editor fields with predefined choices, search matches the user-visible display text of the selected value, not any internal stored enum/key value.

## UI-18 — Search, selection, and editor state

- UI-18.1 Performing a search does not change the active selected row.
- UI-18.2 The active selected row may remain selected even if it is not part of the displayed search result set.
- UI-18.3 If the active selected row is not part of the displayed search result set, it is not used as the keyboard navigation anchor while the search result is displayed.
- UI-18.4 Performing a search does not open, close, save, discard, or reload the editor window.
- UI-18.5 If the editor window is open, it continues to display the same disc after search results change.

## UI-19 — Search focus behaviour

- UI-19.1 While the user is typing in the search box, keyboard focus remains in the search box.
- UI-19.2 Pressing either the Clear button or the Escape key, while in the search box, clears the search text and moves keyboard focus to the view pane.

## UI-20 — Keyboard navigation while search is active

- UI-20.1 When search text is active, keyboard navigation in the view pane operates on the displayed search result set.
- UI-20.2 If the active selected row is part of the displayed search result set, keyboard navigation starts from that row.
- UI-20.3 If the active selected row is not part of the displayed search result set, keyboard navigation starts from the topmost visible row in the displayed search result set.
- UI-20.4 If keyboard navigation changes the selected row, the newly selected row becomes the active selected row.
- UI-20.5 If the displayed search result set is empty, keyboard navigation does not change selection.

## UI-21 — Search-result navigation and unsaved editor window changes

- UI-21.1 Search does not trigger unsaved-change handling by itself.
- UI-21.2 If keyboard navigation while search is active would change the selected disc, navigation is first resolved according to UI-20.
- UI-21.3 If the resolved navigation would change the selected disc while the editor window contains unsaved changes, the selection-change rules in UI-26 apply.

## UI-22 — The editor window is closed by default

- UI-22.1 The editor window is closed when the application starts.

## UI-23 — Activating the editor window

- UI-23.1 Ordinary-row double-click follows the remembered `Double-click action` setting. `Open in editor` opens the editor for the clicked row. `Play disc` invokes scoped playback and is the compatibility default. Folder Tree double-click uses the editor action defined in UI-37.8.
- UI-23.2 Pressing Enter while a view pane row is selected opens the editor window for that row, including when focus remains on the main browsing shell or navigation tree. In docked and detached Folder Tree panes, Enter uses the same catalog-track selection as double-click. Search fields and command controls keep their own Enter behavior.
- UI-23.3 The editor window is a separate application window, allowing the user to continue viewing and browsing in the main application window while editing in the editor window.
- UI-23.4 The Edit selection actions open the editor window for the currently selected track rows. Selection editing uses the editor field layout, excludes track Title and Opus, and treats ordinary disc fields as editable. Disc index remains read-only until the user invokes `Edit disc ID`.
- UI-23.5 In the editor window, `Ctrl+N` starts a new track, `Ctrl+D` starts a new disc, `Ctrl+E` enables disc editing where that action is available, and `Ctrl+Enter` saves valid changes and closes the editor.
- UI-23.6 Editor toolbar actions are grouped by intent: new/edit actions, dangerous delete actions, and confirmation actions.
- UI-23.7 While the detached editor is open, keyboard focus may remain in the view pane so arrow-key navigation can reload successive rows in the editor without the editor window activating or taking keyboard focus.
- UI-23.8 `Edit disc` enables ordinary disc metadata without enabling Disc index. `Edit disc ID` independently enables and focuses the Disc index field for an existing saved track or track selection; it is not available for an unsaved New track.

## UI-24 — Opening the editor window loads the selected disc

- UI-24.1 When the editor window opens, it loads the disc associated with the selected view pane row.
- UI-24.2 The editor window never opens unless a row is selected in the view pane.
- UI-24.3 New track workflows may use the current row as a metadata template. Track Opus is a new-work field and must be cleared.
- UI-24.4 New track mode keeps the templated track Title and focuses/selects it so the user can quickly replace or edit it.
- UI-24.5 New disc workflows may use the current row as a metadata template, but Disc title, Opus, Filed under, Label, Sound quality, Music notes, and Disc notes must be cleared.
- UI-24.6 New disc mode keeps the templated track Title because multi-disc collections may reuse the same work title, and editing an existing title can be faster than retyping it.
- UI-24.7 New disc mode focuses and selects the disc title field.
- UI-24.8 When keyboard focus enters the track Title field, all text in that field is selected so typing replaces the templated value.
- UI-24.9 When keyboard focus enters the Performed by field, all performer entries are selected, including multiple newline-separated entries, so typing replaces the full performer list.
- UI-24.10 The editor window shows a bottom status line indicating the active editing state.
- UI-24.11 For new unsaved records, the editor status line displays `New disc (unsaved)` or `New track (unsaved)` in red.
- UI-24.12 For a single-track edit, the editor status line displays `Editing track`.
- UI-24.13 For a multi-track selection edit on one disc, the editor status line displays `Editing <numtracks> tracks on 1 disc`.
- UI-24.14 For a multi-track selection edit spanning multiple discs, the editor status line displays `Editing <numtracks> tracks across <numdisc> discs`.
- UI-24.15 `File` and `blu-ray` media expose the same audio-format controls. Format defaults to blank and may be cleared when it is unknown. Blank Format hides Sample rate, Bit depth, Codec, and Bit rate and clears their values.
- UI-24.16 `Lossless` shows Sample rate and Bit depth and clears Codec and Bit rate. `Lossy` shows Sample rate, Codec, and Bit rate and clears Bit depth.
- UI-24.17 Switching between `File` and `blu-ray` preserves compatible audio-format values. Switching to `CD` hides the section and clears Format, Sample rate, Bit depth, Codec, and Bit rate.
- UI-24.18 Audio-format controls use two distinct bordered tables aligned with the editor's other paired sections. Format and lossy Codec occupy the left table. The right table appears only after a Format is selected, with Bit depth or Bit rate above Sample rate. Keyboard traversal follows the visible tables.

- UI-24.19 Deleting any selected subset of Performed by entries must preserve all unselected text without crashing or completing deleted text again. Ordinary insertion may complete a saved performer prefix at the end of its line; the completed suffix is selected for replacement.

## UI-25 — Text field length limits and formats are enforced

- UI-25.1 Disc title, label, and track text fields must respect the maximum lengths defined by the application/database model.
- UI-25.2 The application prevents users from entering values exceeding those limits where practical. 
- UI-25.3 Save validation rejects values that exceed those limits.
- UI-25.4 The editable Disc index field is compact and accepts no more than five characters.

## UI-26 — Changing selection while editing

- UI-26.1 If the selected result row changes while the editor window is open, and the current disc has been edited but not saved, the application prompts the user to save or discard changes before reloading the newly selected disc.
- UI-26.2 If the user chooses to save and validation succeeds, the changes are persisted and the editor window displays data for the newly selected disc.
- UI-26.3 If the user chooses to discard changes, the editor window displays data for the newly selected disc.
- UI-26.4 If the user cancels the prompt, the selection change is cancelled and the current selection and editor window contents remain unchanged.
- UI-26.5 If save fails validation, the editor window remains open with the current disc loaded, the view pane selection remains on the current disc, and the attempted selection change is cancelled.
- UI-26.6 The same save, discard, cancel, and validation rules apply when the editor window is open for selection editing.

## UI-27 — Closing the editor window handles unsaved changes

- UI-27.1 The editor window has a `Close` button for leaving the editor without using OK.
- UI-27.2 Closing the editor window with the `Close` button, title bar close button, or Escape prompts the user to save, discard, or cancel the close when the editor contains unsaved changes.
- UI-27.3 Closing the application while the editor window contains unsaved changes prompts the user to save or discard those changes before the application closes.
- UI-27.4 The editor window can navigate back to the current disc. This uses the usual save/discard/cancel prompt for unsaved changes once, then switches to `Music > index`, clears active search text, programmatically selects the first visible track row for the disc without re-entering the ordinary dirty-editor selection-change prompt, closes the editor, and positions that disc near the top of the view with its group context visible after the refreshed view has settled.
- UI-27.5 Escape uses the editor close workflow even while an editable dropdown is open.

## UI-28 — Edit save validation and feedback

- UI-28.1 Saving from the editor window validates the edited disc aggregate.
- UI-28.2 If validation succeeds, the changes are persisted in the database, success is reported, and the view pane is updated with the latest data.
- UI-28.3 If validation fails, the save is rejected and validation feedback is shown.
- UI-28.4 If validation fails, the editor window remains open with the current disc loaded so the user can correct the issues.
- UI-28.5 Disc index can be changed only after invoking `Edit disc ID`. For either a single saved track or a selection, entering an existing index moves the selected track or tracks to that disc; entering an unused index creates a destination disc copied from the source disc information when the existing selection rules permit it.
- UI-28.6 Selection edit saves are all-or-nothing: selected track updates, related disc field updates, and any newly-created destination disc are saved together or rolled back together.
- UI-28.7 When New track saves edited disc fields together with the new track, the disc update and track insert are saved together or rolled back together.
- UI-28.8 A Disc index move, any simultaneous Title, Opus, track metadata, or disc-field edits, and deletion of source discs left without tracks are saved together through the selection batch or rolled back together. Source discs that retain tracks are not deleted.

## UI-29 — Application save behaviour when editing data

- UI-29.1 Saving with the OK button persists valid changes and closes the editor window.
- UI-29.2 The editor New track command saves the current valid edit and then reloads the editor in New track mode for the current disc.
- UI-29.3 The editor New disc command saves the current valid edit, reloads and positions the view pane on the saved row without changing the editor's new-entry mode, and then reloads the editor in New disc mode without stealing focus from the editor window.
- UI-29.4 Once a New track or New disc command has started saving the current edit, closing the editor does not cancel that save. The view pane still refreshes with the saved row, and the pending command must not reopen the editor after it has been closed.
- UI-29.5 The editor New track command remains in New track mode while the view pane refreshes and selects the saved row. That internal selection must not reopen the saved row for editing or cause the following Ctrl+N save to overwrite it.
- UI-29.6 Opening a single-disc editor while at least one data row from that disc intersects the ordinary result-grid viewport begins a view-follow session. A group heading alone does not qualify, and a selection edit spanning several discs never follows one disc.
- UI-29.7 User scrolling, selection, sorting, search, view, or scope changes retain follow while at least one row from the edited disc remains visible. Once a user-originated change settles with no such row visible, follow ends for the rest of that editor session and later saves do not pull the view back.
- UI-29.8 Application-controlled reload, collection replacement, virtualization, layout, and positioning do not by themselves end follow. Follow decisions use current loaded state and measured row visibility rather than a fixed delay.
- UI-29.9 While follow remains active, saving selects and reveals the exact saved track and positions the viewport to include as many rows from that disc as practical. When equivalent placements exist, later/bottom rows are preferred. Current grouping, sorting, search, view, and data scope remain unchanged.
- UI-29.10 When a new disc is created from a followed disc, the first successful save transfers follow to the new internal disc identity only if the new disc is present in the current projection. Closing the editor always ends follow.
- UI-29.11 Deferred cleanup for an editable lookup field applies only while the same disc and track editor models remain current. Changing or reopening the catalog selection resets every editable lookup control to the newly loaded model; neither a former field value nor retained WPF suggestion/current-item state may become an edit to the new disc or track.

## UI-30 — Delete confirmation and return position

- UI-30.1 `Delete track...` is the editor's deletion action and is available when the current editor mode identifies one or more tracks. The editor does not expose a direct delete-disc action.
- UI-30.2 Track deletion requires confirmation before deleting data.
- UI-30.3 If the selected tracks are every remaining track on a disc, the same confirmed operation automatically deletes that disc instead of leaving an empty disc.
- UI-30.4 Confirmation text for a deletion that also removes a disc must be visually obvious and must state that the disc cannot be restored from inside Cadenza and that the operation cannot be undone.
- UI-30.5 After a confirmed delete, the editor closes and the view pane reloads around the deleted location, selecting the next surviving row where possible or the previous surviving row when the deleted row was at the end of the view.
- UI-30.6 If no rows remain after a confirmed delete, no row is selected.

## UI-31 — Editable dropdown suggestions

- UI-31.1 Every editable dropdown in the editor remains free-form: the user may enter and save text that is not present in its suggestion list.
- UI-31.2 Typing filters that field's suggestions case- and diacritic-insensitively by text occurring anywhere in a known value; filtering one field does not change another field's suggestions. Matching never removes accents from the displayed or accepted canonical value.
- UI-31.3 `Filed under` and `Composed by` match both the stored composer name and the surname-first list form, and display composer suggestions in surname-first form.
- UI-31.4 When typing leaves between one and five matches, the suggestion list opens automatically without selecting the text already typed. More than five matches remain filtered but do not open automatically, and zero matches do not replace or reject the typed text.
- UI-31.5 A suggestion can be accepted with the mouse or by moving through the list with Up/Down and pressing Enter or Tab. If the open list has no explicit selection, Enter or Tab accepts its first visible suggestion; collection-view current-item state alone is not evidence of a user choice.
- UI-31.6 Accepting a surname-first composer suggestion writes the normal composer name to the editable field.
- UI-31.7 Leaving an editable dropdown restores its complete suggestion list for the next interaction without changing the field value.
- UI-31.8 Media and file format use listed choices. The genre dropdown uses active catalog definitions from Manage Genres.
- UI-31.9 Editable lookup bindings update catalog editor models only from explicit user typing or suggestion acceptance. Framework-driven selection, item-source replacement, context changes, and window recreation must not write a suggestion into the model.

## UI-32 — Quick Reference

- UI-32.1 The wheel menu provides `Quick Reference...` as a modeless reference window that can remain open beside Cadenza.
- UI-32.2 Keyboard shortcuts are the first Quick Reference section.
- UI-32.3 Quick Reference also summarizes browsing and search, editor use, new tracks and discs, multi-row editing, deletion, backups and data transfer, database selection, updates, and application information.
- UI-32.4 Reopening Quick Reference activates the existing window instead of creating duplicates.
- UI-32.5 Settings places **User Guide...** beside **Quick Reference...**. It opens the installed illustrated PDF in the Windows default reader and explains how to recover when the file or handoff is unavailable.
- UI-32.6 The playback reference describes **List files** and **Play disc** choosing a credible filename match and falling back to the first eligible FLAC.

## UI-33 — Folder Tree displays disc-owned physical inventory

- UI-33.1 `folder tree` is a stable view immediately after `index` inside general `Music` and every music genre.
- UI-33.2 Every scope has a `FILES` tab. `MISSING` appears when the selected tier and genre have confirmed missing files or last-known files from an unavailable root. `ALL` combines enabled storage roles and general `Music` combines genres. Folder headings retain the role when showing combined locations.
- UI-33.3 Each root pane displays its root and category once above the grid. Rows are grouped first by the same `<DiscIndex>: <DiscTitle>` heading used by the relevant index, then by folder path. Genre views use paths relative to that genre root; general `Music` prefixes the genre directory so equal subpaths remain unambiguous. Disc categories remain sorted by numeric `DiscIndex`, and folder groups remain ordered within each disc even when the user sorts a visible row column.
- UI-33.4 Physical-file rows display only the optional CD track number, relative file path, and truthful status. They do not imply a relationship to a catalog track or composition.
- UI-33.5 Opening or switching Folder Tree panes reads the shared last-known SQL snapshot and does not initiate a scan. Folder Tree preparation always begins after browser initialization and loads snapshot data off the WPF dispatcher, including when Folder Tree is the restored startup view. Its animated indeterminate loading surface is non-modal: navigation remains usable, switching away is immediate, and late completion cannot reactivate Folder Tree. After the main window is shown, one isolated low-priority background worker reconciles all configured roots. If it is incomplete when Folder Tree opens, every pane warns that startup scanning is in progress, reports completed/total roots, and continues to show last-known SQL rows.
- UI-33.6 Under `NEW`, double-clicking a `FILES` or `Unknown` header detaches that pane into a peer window. Closing the peer, dragging it over the tab strip, or choosing Reattach restores the same pane and view state using the current snapshot.
- UI-33.7 The catalog editor shows every retained absolute folder path for the displayed saved disc in a read-only `Disc filepaths` section above notes. The path begins at the left edge below the heading and uses the space beside its `Open folder` button.
- UI-33.8 Editor open reads filepaths from the shared snapshot. Its icon-only `Refresh filepaths` command explicitly scans the displayed saved disc across configured roots and refreshes the snapshot. The command is temporarily unavailable while startup scanning is running. Genre updates follow UI-33.21.
- UI-33.9 FILES reports an unavailable root in place of that root's cached rows. MISSING displays the root's previously found files with `missing (root unavailable)`. A combined FILES pane continues to show files from accessible roots. A missing legacy genre folder beneath a reachable storage base is an empty successful category.
- UI-33.10 **Unknown** appears when the selected tier has unmatched observations. Every genre's Folder Tree shares that tier's list. **ALL** combines enabled sources. Rows are grouped by source and folder and mark retained paths from unavailable sources. When its last row clears, **Unknown** closes and the view falls back to **FILES** if needed.
- UI-33.11 `List files` selects and focuses the resolved physical-file candidate, positions its Disc ID heading at the top of the physical-row viewport, and keeps its relative-folder heading directly above the file, including when the preferred occurrence is on a non-default root tab, that tab previously retained another offset, the group begins far below the current virtualized viewport, or it is the final group. A reused loaded pane must follow `DataContext` changes and replay the pending request for the newly active tab. The command reports `Showing files...` only after observable layout/container state and an idle confirmation establish the exact selection, current cell, and measured group placement; unload/reload retains the versioned request, while superseded work cannot complete a newer request. Correctness must not depend on a fixed number of dispatcher turns, and late target bring-into-view work must not undo accepted placement. While Folder Tree is active, Up, Down, Page Up, Page Down, Home, and End navigate its physical rows even when initial focus is on the window, navigation tree, tab strip, or Folder Tree command chrome; this includes startup directly into Folder Tree. Plain Home/End must reveal and retain selection on the first/last filtered physical row even in large grouped and pixel-virtualized views, with the last row at the bottom. The extra trailing extent needed for a final-group `List files` result is a command-scoped virtualizing-panel layout state and is released before ordinary navigation. Search and other text-entry controls retain their native key behavior, and Left/Right remain available to their owning controls. Page movement clamps safely at the first and last physical rows.
- UI-33.12 **Settings → Manage Genres** reviews and applies full source paths and their `PRIME`, `2nd SORT`, or `NEW` tier, including **Folders without a genre**. The confirmation shows handovers, unavailable sources, and inactive history. Changes take effect when applied. The persistent error panel reports unresolved adoption decisions and unavailable sources with saved audio-file paths.
- UI-33.13 MISSING retains the original root and filename. When its last matching row clears, the tab disappears and FILES becomes selected if needed.
- UI-33.14 `Forget selected...` is available in MISSING when the selection contains eligible confirmed-missing SQL observations.
- UI-33.15 The confirmation reports folder/file observation counts, lists affected root/path/status evidence, and explicitly states that catalog data and physical folders/files are unchanged. Cancelling makes no change.
- UI-33.16 A stale/missing folder selection is deduplicated at the folder boundary and includes its child file observations. A stale/missing child beneath an active folder is independently forgettable. Successful cleanup republishes the shared snapshot; post-commit publication failure is reported as a nonfatal warning.
- UI-33.17 `Refresh selected` and `Refresh tab` become available after the isolated startup scan completes, is cancelled, or fails. **Unknown** uses the same scan as **FILES** and refreshes the active tier. **Music → folder tree → FILES** offers tier-wide refresh when **Unknown** is empty.
- UI-33.18 Every Folder Tree filepath status exposes a plain-language mouseover and matching accessibility help text. The `Status` header points users to those explanations. In particular, `missing` means the database retains an earlier path observation but the most recent completed scan that checked it did not find it on disk; the folder or file may have been moved, renamed, or deleted.
- UI-33.19 Folder Tree places its labeled Search field and `Clear` action at the left of the search row, separated from the right-aligned conversion actions. `Clear` and Escape from Search remove the filter and return focus to the physical rows. Outside text-entry controls, typing a numeric Disc ID uses the normal buffered typed-jump timing, searches the active pane's currently displayed rows from the beginning, selects the first matching disc occurrence, preserves its Disc ID/folder context, and focuses the physical grid.

- UI-33.20 A disc in a physical genre folder keeps its catalog title and Disc ID even when its catalog genre differs. `Refresh selected` targets that disc in the physical pane. Prepared and detached panes receive the published filepath version while preserving any still-valid row selection.
- UI-33.21 A scan that verifies the required roots can update the saved genre under BR-14.18. A scoped refresh checks the affected Disc IDs in the remaining roots. The editor's `Refresh filepaths` limits verification to its selected discs. One snapshot updates the affected views and preserves intentional editor edits. Folder Tree reports the updated and repair-needed counts.
- UI-33.22 The conditional ERRORS tab follows FILES and MISSING and precedes NEW's Unknown tab. It shows the repair reason and available catalog or filepath identity. A known catalog entry can open in Edit Music. Diagnostic paths cannot enable filesystem commands. FILES marks affected rows with `Needs repair`. When the final issue clears, selection returns to the first available pane.
- UI-33.23 The destination Index shows a verified pending move even when composer is blank. Other destination views use their normal grouping requirements and the saved source genre remains browseable. General Music keeps one occurrence at its normal row granularity.
- UI-33.24 Audio storage settings show the requested and effective SQL paths and warn before transferring a path between tiers. The main window displays storage errors in red beside the Settings wheel. The panel aligns at the bottom, wraps text, scrolls when it reaches its size cap, and collapses when empty. Its read-only text supports selecting and copying any part of a message.
- UI-33.25 The main-window error panel also shows one repair message per affected tier and genre from the shared SQL snapshot. A repair without a current tier uses ALL. A repair without a matching genre uses the general Music Folder Tree. The panel updates on snapshot publication and remains visible across main-window views, searches, and tier changes. The first snapshot can load in the background from any starting view. The Folder Tree ERRORS tab shows the details.

## UI-34 — Folder naming conversion begins with a read-only planning preview

- UI-34.1 FILES provides `Convert selected to #dddd format...` and `Convert selected to leading dddd format...` for eligible catalog folders.
- UI-34.2 A conversion command is available only when at least one selected recognized folder has `known` or `unverified` typed state and does not already use the target format. Ineligible selected folders remain explicit blocked entries if they are included in a mixed preview.
- UI-34.3 Several selected physical-file rows beneath the same folder produce one preview entry. The preview lists every physical file beneath that folder, not only the rows selected in the grid.
- UI-34.4 The modal preview displays ready/blocked state, a clearly labeled reason for every blocked entry, suffix-aware Disc ID, storage-root role, source and target folders, stable preview entry ID, catalog association, warnings, inventory fingerprint, old/new component and longest-path lengths, and every affected physical file grouped beneath its source folder.
- UI-34.5 Preparing a preview performs no mutation. `Perform rename` is enabled when at least one entry is ready, submits all ready entries directly to execution, and excludes every blocked entry. No additional confirmation dialog is shown.
- UI-34.6 Planning enumerates only after an explicit conversion-preview command, runs away from blocking UI work, and leaves the last-known SQL snapshot and on-disk inventory unchanged.
- UI-34.7 A multi-folder preview begins with no folder selected and shows the complete grouped file inventory. In that state the per-folder detail form is hidden and a neutral instruction explains how to inspect a folder; empty `Blocked because`, `Warnings`, execution, or fingerprint headings must not imply a problem. Selecting one folder row filters the file list and reveals truthful details: a ready folder says that all planning checks passed and execution is not yet performed, while a blocked folder shows its actual reason. Clicking the selected row again clears the selection and restores the neutral all-folder view.

## UI-35 — Folder transformations execute from the preview and report durable outcomes

- UI-35.1 The centered preview footer explains revalidation, one-at-a-time fail-fast execution, collision protection, the recovery/reversal journal, and the need to pause FreeFileSync and close tools holding folders open. `Perform rename` begins that operation directly from the preview.
- UI-35.2 While execution is active, rename and reverse commands are disabled. Each attempted entry displays its durable completed, failed, started, or not-started result, and the pane status reflects the operation summary.
- UI-35.3 Unexpected execution errors remain inside the preview, block unsafe immediate retry, and instruct the user to restart Cadenza so startup recovery can inspect any in-progress journal.
- UI-35.4 `Preview reverse...` becomes available only after every submitted entry completed and verified. The reverse is a new preview that requires the same review and explicit `Perform rename` action.
- UI-35.5 Closing a preview performs no further operation. Startup recovery inspects incomplete journals before scanning. An unresolved journal shows its recovery status and enables `Retry folder recovery` in Folder Tree when appropriate. The action inspects the original root and reconciles SQL only.
- UI-35.6 If a committed rename cannot publish refreshed paths, the preview retains its completed result and shows the refresh warning separately.

## UI-36 — Text size is a persistent application setting

- UI-36.1 Settings provides decrease, reset, and increase commands for one additive application text offset from `-2` through `+4`.
- UI-36.2 The setting updates open application windows immediately and persists locally across restart. Relative semantic size differences remain intact.
- UI-36.3 Button labels scale with application text. Fixed icon glyphs retain their designed sizes.

## UI-37 — Retained paths support explicit file-manager and default-player actions

- UI-37.1 Folder Tree exposes `Open folder` for exactly one eligible retained folder or physical file; the editor exposes the same action separately for every retained disc-folder occurrence. A folder target opens that folder through Windows; a physical-file target opens its containing folder and need not be highlighted.
- UI-37.2 Existence is checked only after explicit invocation. Missing targets produce truthful status and do not remove the last-known SQL path or disturb selection.
- UI-37.3 Folder Tree enables Play only for exactly one eligible physical FLAC. The command asks Windows to open that exact file with the current default `.flac` application. Paths shorter than 260 characters use the ordinary shell handoff. At 260 characters or more, Cadenza resolves the current association executable at invocation time and launches it directly with the untouched path as one structured argument, avoiding a false-success shell handoff to legacy players that reject long paths. The executable is never persisted and the association is never changed.
- UI-37.4 Ordinary catalog views provide left-aligned `Play disc`, `List files`, and `Open folder` actions for exactly one eligible selected disc. Under `PRIME`, `NEW`, and `2nd SORT`, playable targeting resolves only active occurrences in `MUSIC`, `INCOMING`, or `LESS GOOD`, respectively, without cross-role fallback. Under `ALL`, playable targeting compares every retained role. It hands Windows the strongest credible filename candidate for the selected catalog composer, title, and opus; role priority (`MUSIC`, `LESS GOOD`, `INCOMING`) breaks equal scores and determines the first eligible FLAC fallback only. `List files` opens the matching Folder Tree/root pane and selects that exact same file. `Open folder` remains occurrence-oriented and opens the first preferred eligible folder.
- UI-37.5 Catalog actions remain disc-scoped: filename matching is a transient best-effort starting-point choice and never implies or persists a verified catalog-work/physical-file mapping. For a normal path, successful playback means the shell-open request returned without an error, not that playback or full-disc queuing was verified. For a long path, success requires the directly resolved default-player process to start; a missing executable association or failed process start is reported as failure. No file manager or music player launches on open, scan, or selection alone.
- UI-37.6 Folder Tree places `Play`, `Open folder`, and `Notes...` to the left of its status. MISSING adds `Forget selected...` in that group. `Refresh selected`, `Refresh tab`, and transient refresh cancellation remain right-aligned. Ordinary catalog views place their disc actions on the left and `New disc`, `New track`, `Editor`, and `Edit selection...` on the right.
- UI-37.7 Every WPF button has a concise explanatory tooltip. A tooltip includes its keyboard shortcut only where that shortcut is implemented, and remains available while the button is disabled.
- UI-37.8 Left-button double-click selects the clicked row. Ordinary result rows invoke the remembered `Double-click action`. In docked and detached Folder Tree panes, a catalog-linked file row opens or activates Edit Music with the track selection in BR-17.5. An ERRORS row with a catalog association opens or activates Edit Music for the catalog entry it identifies. Switching records uses the existing unsaved-changes prompt.
- UI-37.9 In `PRIME`, `NEW`, or `2nd SORT`, selecting a still-visible uncertain ordinary catalog entry whose disc has active locations in several storage roles reports in the main bottom status line when the selected tier has no confident filename match or no playable file for that entry. `ALL`, single-role discs, and credible selected-tier matches retain the ordinary selection status. If Play successfully hands Windows a deterministic first-file fallback, the status line identifies that fallback before the Windows handoff result; launch failure remains the controlling status.

## UI-38 — Managed notes require complete preview and explicit write

- UI-38.1 Folder Tree `Notes...` aggregates selected physical rows into unique eligible disc-folder targets and opens a preview without writing.
- UI-38.2 The preview displays create/replace/blocked status, full target path, complete generated document, blocked reason, and not-yet-performed/execution result state.
- UI-38.3 `Write notes` submits every ready target, never a blocked target, and remains unavailable after an execution attempt in that preview.
- UI-38.4 Summary and per-target state distinguish written, failed, and not-started outcomes; unmanaged filename collisions are explained and never overwritten.

## UI-39 — The library data selector scopes every browsing view

- UI-39.1 Adjacent single-choice controls above the navigation tree always display `ALL`, followed by each enabled limiting tier in the order `PRIME`, `NEW`, `2nd SORT`. Exactly one visible control is selected, each is keyboard-accessible and automation-labeled, and the choice is remembered. A persisted selection for a disabled tier normalizes to `ALL`.
- UI-39.2 `PRIME` includes catalog discs with active `Known` `MUSIC` locations. `NEW` includes active `INCOMING` locations plus catalog discs with no known location anywhere. `2nd SORT` includes active `LESS GOOD` locations. `ALL` includes the complete catalog.
- UI-39.3 Ordinary result rows, search, counts, typed jump, selection memory, Folder Tree projection, and catalog file and folder commands use the selected data set. A limiting ordinary view omits a track confidently matched only in another tier. A track with no confident match anywhere stays visible, as does a track confidently matched in the current tier. `ALL` stays complete, and a multi-role disc appears in every applicable data set. Folder Tree stays disc-based. FILES and MISSING follow the physical root of each observation.
- UI-39.4 Known paths under available roots go to FILES. Confirmed missing files and last-known files under unavailable roots go to MISSING. After a successful scan, reconciliation clears obsolete paths for a complete disc when the unique physical numbers match across the old and new folders, including split parts. Reorganized files within the same disc folder can clear when all old paths match distinct current files by work, movement, and compatible performer credits. An exact filename match for the same catalog disc can still clear an individual missing file. **Unknown** shows the tier's latest unmatched paths.
- UI-39.5 Switching the selector uses last-known SQL location data and cancels superseded publication without scanning the filesystem. Scoped catalog views can show non-modal filepath-loading status while gathering the data needed to publish complete rows. The unsearched Music index can load complete scoped rows from SQL while the shared snapshot is pending.
- UI-39.6 Ordinary catalog startup and view loads publish complete results. Limiting-tier confidence is evaluated for rows returned by the requested view, including candidates currently filtered out. A filepath-only publication waits for an older visible load to finish and reloads when the newest snapshot changes that view's visible membership. Catalog genre updates invalidate cached views for every tier. A required reload keeps the current complete rows visible until their replacement is ready.
- UI-39.7 Backup, restore, import, settings, editing, editor lookup suggestions, and editor file-location details remain global. An open editor remains open when scope changes.
- UI-39.8 In an ordinary catalog view, changing scope retains the selected view, search, sorting, and grouping when that view remains available. If the genre leaves the selector, Music opens the equivalent view or its Index. The outgoing selected row is the navigation anchor. The destination restores and visibly selects its exact catalog row when present. If only the same `Disc.Id` is present, it selects the first visible entry for that disc. If the `Disc.Id` is absent, it clears selection, resets the result viewport to the top, and reports `The selected entry is not present in <tier>; showing the top of the view.` Because `ALL` contains the complete catalog, a row carried from `PRIME`, `NEW`, or `2nd SORT` must restore exactly there. WPF completes a restored selection after the destination rows are bound and does not steal focus. Folder Tree keeps its scope-shaped panes and tabs.
- UI-39.9 A limiting-tier control appears while the catalog has an enabled source in that tier. Music always appears. The selector lists a genre in a limiting tier when it has an assigned enabled source there, including offline sources. `ALL` lists every active genre. The shared snapshot uses enabled sources for Folder Tree, membership and confidence classification, and file actions.
- UI-39.10 The tier buttons share the selector width equally when every label fits. Longer labels receive more space within the current pane. If the labels still need more space, they wrap within the buttons.

## UI-40 — Incremental import requires review of the changes

- UI-40.1 The preview reports additions, updates, skipped items, and items requiring manual handling. Disc ID changes, track reassignments, and reused-number conflicts identify the affected records.
- UI-40.2 Legacy matches are opt-in. Cadenza recalculates the change list from the confirmed matches before offering Apply. A stale preview asks the user to reopen it. An indeterminate result is distinct from an applied or failed import.
- UI-40.3 Selected import changes show full current and proposed values in a keyboard-accessible, scrollable details field. Inventory changes list the exact local paths and their proposed status.
- UI-40.4 Full replacement preflight shows counts and recoverable issues before confirmation. A changed backup or relevant SQL storage binding requires a fresh review. Unreadable or structurally unsafe inputs stop before replacement.

## UI-41 — Database Setup protects the saved sign-in

- UI-41.1 A working saved SQL sign-in is reused automatically. If the protected password is unavailable, Database Setup retains usable connection details and requests the password.
- UI-41.2 A newly entered remote server defaults to encrypted, certificate-validated SQL. Changing the server resets any previous trust exception and clears the prefilled password. Changing the sign-in name also clears the prefilled password.
- UI-41.3 Closing a setup dialog with Cancel, Escape, or its window button cancels the active probe. Late connection and database-list results cannot change controls or accept settings.

## UI-42 — Manage Genres reviews catalog and source changes before applying

- UI-42.1 Manage Genres has Tiers, Genres, and Folders without genre tabs. It opens on Genres with Add, Edit, Delete, Export CSV, Import CSV, and Reset to default. A genre draft holds the name, type, credit rule, and zero or more full source paths with a tier per path.
- UI-42.2 Review shows the track destination and affected counts for deletion, and shows any source releases, handovers, nested folders, and unavailable added sources. Applying uses the exact reviewed draft. Back returns to the draft and Discard returns to the committed list.
- UI-42.3 Renaming preserves column widths, selection keys, and Folder Tree layout keys. Composition and Disc types supply the view lists in the user guide. If changing type removes the selected view, the genre's Index is selected.
- UI-42.4 Applying keeps the manager open on the same tab and reloads the saved values. Apply or discard the active draft before changing tabs. Closing the manager refreshes the tier selector and genre navigation from the committed sources, and refreshes the Edit Music genre picker from the catalog. Removing a selected genre's last source in the current tier opens the equivalent Music view or its Index. Removing the tier's last source selects ALL. An unavailable source with saved audio-file paths appears in Folder Tree FILES and the application-level error panel. If the overview reload fails, the manager shows a reload action and retains the confirmed commit.
- UI-42.5 The manager restores its last normal size within the owner's current display work area. The genre overview separates the credit rule from the aligned tier and path columns. Folders without genre opens the editable path and tier list directly. Genre and unassigned source history each show a single row per storage role and normalized Windows path. The path and tier text are vertically centered beside the source row buttons.
- UI-42.6 Tiers edits and reviews names in place. These names update the selector, source picker, and diagnostics across the catalog. The Genres list supports drag with an insertion line, keyboard moves, and `*` spacers. Apply order saves the draft with Music pinned and the main view selection preserved.
- UI-42.7 CSV import asks the user to map each unfamiliar tier name to a saved tier before showing the folder review. Each choice starts empty. The review lists additions, reassignments, and folder deactivations. Reset shows the complete preset, offers export of the current source folders, and requires a track destination for each retiring genre with tracks. Cancel returns to Manage Genres without applying the draft.

## UI-43 — Cadenza uses the application palette

- UI-43.1 The catalog, editor, Folder Tree, dialogs, and Quick Reference use shared petrol green, bronze, and light surfaces. Selected rows and the active tier have a distinct fill and readable text. Selection remains visible when focus moves away.
- UI-43.2 Repair messages and validation errors retain text and a distinct warning treatment. Windows contrast themes supply the application colors while active.
- UI-43.3 The view selector uses pale green at a similar lightness to the pale bronze around the results. Grids use white for unselected rows, with soft-gold highlights for selected rows and sorted column headers. Text selections in Edit Music use the same gold. The sorted header marks the sort direction and retains column resizing.
- UI-43.4 The tier and toolbar buttons fill the same row directly below the title bar and grow together to fit longer labels. On Windows 11, the main window uses a pale warm title bar that lightens further when inactive. Windows contrast themes and earlier Windows versions use the system title bar colours.
