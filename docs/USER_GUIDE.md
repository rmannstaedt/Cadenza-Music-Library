# Cadenza User Guide

Cadenza helps you catalog a personal music collection on Windows. Use it to record discs and works, compare recordings by their credits, and find FLAC files in the folders you already use.

## Contents

- [What Cadenza does](#what-cadenza-does)
- [Getting started](#getting-started)
- [Browse your catalog](#browse-your-catalog)
- [Edit the catalog](#edit-the-catalog)
- [Folder Tree and audio filepaths](#folder-tree-and-audio-filepaths)
- [Play music and open folders](#play-music-and-open-folders)
- [Maintain audio folders](#maintain-audio-folders)
- [Manage Genres](#manage-genres)
- [Library backups](#library-backups)
- [Text size and user settings](#text-size-and-user-settings)
- [Keyboard browsing](#keyboard-browsing)
- [Troubleshooting](#troubleshooting)
- [Glossary](#glossary)

## What Cadenza Does

Cadenza uses petrol green and bronze, with the Windows system palette when a contrast theme is active.

A disc can represent a CD, a Blu-ray, or a file-based release. It has a title, a catalog number, and one or more catalog tracks. A catalog track can describe a whole work, a song, or another entry you want to find separately. For instance, you can record a symphony as one catalog track and keep its movements in four FLAC files.

| Part of the library | Where it lives | What you use it for |
| --- | --- | --- |
| Disc and track records | The live SQL Server catalog | Titles, credits, genres, notes, and catalog numbers |
| Audio files | The Windows folders you configure | Listening to recordings in your default FLAC player |
| Filepath observations | The live SQL Server catalog | Finding folders and FLACs that Cadenza has seen during a scan |
| Window and browsing preferences | Your Windows user profile | Text size, column widths, window position, and the selected view |
| Native library backup | A `.cadenza.json` file you export | Restoring or transferring catalog records and supported filepath information |

The **CD** column and the editor's **Disc index** field show the same catalog number. Folder Tree also calls it the **Disc ID**. Cadenza uses that number in recognized folder names. The audio files inside a recognized folder belong to the disc folder, so one catalog work can span several files and a disc can span several folders. [Recognized folder names](#recognize-a-disc-folder)

## Getting Started

### Install and open Cadenza

1. Run the Cadenza Windows x64 installer and start **Cadenza** from the Start Menu.
2. Have a reachable SQL Server instance ready. SQL Server Express and LocalDB are options, as is a SQL Server instance on another machine. The LocalDB server name shown by default is a suggestion for a workstation where LocalDB is installed.
3. Connect through **Database Setup**. On startup, Cadenza creates or migrates the catalog when the SQL login has the required permissions.
4. Open the empty catalog or import an existing one. To find your first entry after setup, select **ALL → Music → index**.

The installer includes the .NET runtime for the desktop app. The installation guide covers SQL permissions, setup examples, and upgrades. [Installation guide](INSTALLATION.md)

### Database Setup

Cadenza opens **Database Setup** on first startup when it has no saved connection, or if the configured connection fails. To reopen it later, choose **Settings → Select SQL server...** or **Start Menu → Cadenza → Database Setup**.

| Field or action | What to enter or expect |
| --- | --- |
| **SQL Server** | The server or instance name you use for this catalog |
| **Database** | The catalog database name, often `Cadenza` |
| **Authentication** | **Windows Authentication** by default, or **SQL Server Authentication** if your server requires a SQL login |
| **User name** and **Password** | The SQL login details when you use SQL Server Authentication |
| **Encrypt connection** | Connection encryption. New remote connections use certificate validation |
| **Trust a self-signed server certificate** | An explicit compatibility option for a known server that requires it |

Choose **Test connection**, then **Save** after a successful test. Testing checks that the login can reach the server. Normal startup still needs permission to read and write the catalog, create it when needed, and apply schema migrations. Restart Cadenza after saving a changed connection.

**Cancel**, **Escape**, and closing the setup dialog cancel any pending connection test or database list request. A verified **Save** writes the settings. A saved SQL password is protected for the current Windows user and reused on restart. Cadenza upgrades a previously saved password to the protected format on startup. If Windows cannot open the password, enter it again in **Database Setup**.

Each catalog has one writable Cadenza workstation profile, including when the SQL Server is remote. To use the catalog on another workstation, follow the transfer workflow. [Move to another workstation](#move-a-catalog-to-another-workstation)

### Startup CSV Import

If the configured SQL database has no discs, Cadenza asks for an initial import file. Choose a native JSON backup or a supported legacy catalog CSV. To build a library from scratch, cancel the prompt. Cadenza opens an empty catalog and asks again next time if you still have no discs.

After import, edit the catalog in Cadenza. The SQL database is the live library. For records in an existing catalog, choose the replacement or incremental import action according to what you want to change. [Library backups](#library-backups)

### Add your first disc

1. Select **ALL → Music → index**, then choose **New disc** or press **Ctrl+D** in the main window.
2. In **Disc title**, enter the release or collection name. For the first catalog track, enter a **Title** and choose a **Genre**.
3. Add a composer or performer if the chosen genre requires a credit. Enter the credits you expect to search for later, such as an orchestra, conductor, or featured soloist.
4. Choose **OK** to save the disc with its first track. To save and immediately enter a second track on the same disc, press **Ctrl+N** in the editor instead.

For a CD collection, you can stop here and keep cataloging. To link a copy of the audio, note the new disc number and configure the folder where you keep its FLACs. [New Disc](#new-disc) · [New Track](#new-track)

### Connect your first audio folder

1. Choose **Settings → Manage Genres**. Select a genre and choose **Edit**. Use **Folders without genre** if the folder should contribute audio without assigning a genre to its discs.
2. Add the full Windows path of your source folder and select a tier. Review the change and apply it, then close **Manage Genres**.
3. Under that source, give the disc folder a recognized name that contains the disc's catalog number. If its number is `123`, examples are `0123 Schubert Recordings` and `Schubert Recordings #0123`.
4. Once the startup scan finishes, open **ALL → Music → folder tree → FILES** and choose **Refresh tab**. Look for the disc and its FLAC files. If the audio appears under **Unknown**, check the number and folder name, then refresh.

A fresh catalog starts with no enabled sources. Once a source is configured, subsequent starts include it in the background scan. [Manage Genres](#manage-genres) · [Read the Folder Tree tabs](#read-the-folder-tree-tabs)

## Browse Your Catalog

### Main Window

![Cadenza’s composer and opus catalog view with the separate Edit Music window open.](images/cadenza-catalog-editor.png)

*The composer and opus view remains visible while Edit Music shows the selected recording.*

| Area | What you use it for |
| --- | --- |
| Tier selector above the left pane | Choose **ALL** or a single storage tier |
| Navigation tree on the left | Open a genre, a catalog view, or **folder tree** |
| Search and commands above the results | Find entries and act on the current selection |
| Results in the center | Browse, sort, select, and open catalog rows or physical files |
| Status line along the bottom | Read the current selection or the result of an action |
| Settings button at the lower left | Manage genres, backups, the database connection, text size, and help |
| Error panel next to Settings | Read source and catalog repair messages that can persist across views |

### Choosing Views

Select a genre to open its **index**. Use the triangle to expand or collapse its available views, then choose a child item to open that specific view. **Music → index** gives you a starting point across genres. Within a grouped view, use the category and subcategory headings to see the context for a row.

| If you want to | Open |
| --- | --- |
| Survey the whole catalog | **ALL → Music → index** |
| Compare recordings of a composition | A Composition genre's **composer - opus** or **composer - work title** view |
| Follow a conductor, orchestra, performer, or instrument | The corresponding view where the genre offers it |
| Browse albums by artist | A Disc genre's **performed by** view |
| Check a source or locate a FLAC | **Music → folder tree** or a visible genre's **folder tree** |

Composition genres offer work-oriented groupings. Disc genres offer an index and a performer view alongside Folder Tree. For Disc genres, the ordinary index and performer views display the composer in place of a blank performer where applicable. The editor still shows the saved credit fields. [Choose a genre type and credit rule](#choose-a-genre-type-and-credit-rule)

### Choosing The Library Data Set

The selector begins with **ALL**, followed by the enabled limiting tiers. The labels below are the defaults. You can change the three labels in **Manage Genres → Tiers**.

| Default label | Which catalog entries it shows |
| --- | --- |
| **ALL** | The complete catalog, including discs with no filepath information |
| **PRIME** | Discs with a known location in the curated tier, historically called `MUSIC` |
| **NEW** | Discs with a known location in the staging tier, historically called `INCOMING`, plus discs with no active location anywhere |
| **2nd SORT** | Discs with a known location in the secondary tier, historically called `LESS GOOD` |

An enabled source makes its tier available, even when the source is offline. Limiting tiers show **Music** and the genres with enabled sources there. **ALL** lists every active genre. If the destination tier lacks the current genre or view, Cadenza opens the corresponding **Music** view when possible, or **Music → index**.

A disc can appear in every tier where it has an active folder. Within that disc, the selected tier omits a catalog track only when Cadenza confidently finds its audio in another enabled tier and has no confident match in the selected one. Uncertain tracks stay visible. A disc with only stale, missing, or absent path evidence can still appear in **NEW**. It needs an eligible staging path for a file action in that tier.

A tier switch uses the last-known SQL filepath inventory. Search, counts, typed jump, and Folder Tree follow the new selection. A view that remains available keeps its search and ordering. Cadenza looks for the same track in the destination first, then for the first visible entry on the same disc. If the disc is absent, the selection clears, the results return to the top, and the status line explains what happened. The chosen tier is remembered on restart and falls back to **ALL** if that tier has since been disabled.

Editing, editor suggestions, the editor's filepath list, settings, backup, and import operate across the catalog. A scoped startup view can show **Loading filepath data in the background…** before it displays the complete results. The scan can update the displayed tracks or genres when it finishes.

### Result View

- Click a row to select it. Drag across rows, **Shift**-click, or use **Shift+Up** and **Shift+Down** to select a range for **Edit selection...**.
- Click a visible column header to sort within the current group or subgroup, then click it again to reverse the direction.
- Drag a column edge to make a long title or credit easier to read. Cadenza remembers widths for each view.
- Check the active tier, view title, search text, and bottom status line if a recording you expected to see is outside the current results.

### Searching

Type in the search box or press **Ctrl+F** to focus it. Results update as you type. Search ignores case, accepts words in any order, and requires each word to appear in the searchable details for the result. A query can combine terms from different fields. Names, work and disc titles, opus, disc number, credits, notes, and other catalog details can contribute to a match.

For the example below, type `Schubert 759` in a view that includes those recordings. Add a conductor's surname to narrow the results. To widen the scope, switch to **ALL → Music → index** and search again.

![The PRIME composer and opus view filtered by Schubert 759, with one recording selected.](images/cadenza-guide-search.jpg)

*The search shows several recordings of D 759. The conductor and orchestra columns help distinguish them.*

Choose **Clear** or press **Escape** while the search box has focus to restore the current view's full results. To jump through already visible rows using the first letters or digits, leave the search field and type in browsing mode. [Keyboard browsing](#keyboard-browsing)

## Edit the Catalog

### Opening The Editor

Select a catalog row and press **Enter** or use **Editor**. You can also set **Settings → Double-click action → Open in editor**. From Folder Tree, double-click a linked file or select it and press **Enter**. Where filename evidence distinguishes one catalog track, the editor selects that track. Otherwise it opens the disc's first catalog track.

The editor is a separate window. Arrange it so the catalog stays visible, then focus the results to inspect successive rows with the arrow keys. The editor can follow the selection without taking keyboard focus. When a selection change would leave a draft that needs a decision, Cadenza asks what to do with it. [Unsaved Changes](#unsaved-changes)

### Editing A Track Or Disc

The upper part of the editor holds disc fields. Track fields begin below the divider. **Music notes** and **Disc notes** are near the bottom. The status line identifies the state, such as **Editing track**, **New track (unsaved)**, or an edit spanning several tracks.

![Edit Music for disc 1820 showing its catalog number, selected track, credits, filepaths, and notes.](images/cadenza-guide-edit-music.jpg)

*The selected Schubert track belongs to disc 1820. The editor shows its track credits and notes alongside the two retained disc-folder paths.*

| Edit scope | Fields |
| --- | --- |
| Disc | **Disc title**, **Disc index**, **Media**, **Label**, **Sound quality**, **Filed under**, **Disc notes**, and applicable audio-format details |
| Track | **Genre**, **Composed by**, **Title**, **Opus**, **Conductor**, **Orchestra**, **Performed by**, and **Music notes** |

1. For an individual track correction, edit its track fields directly.
2. Choose **Edit disc** to enable the ordinary disc fields. Shared disc changes affect the disc that holds those tracks.
3. For an intentional catalog-number change on a saved entry, use **Edit disc ID**. Review the destination number and the disc title it represents. [Move tracks to another disc](#move-tracks-to-another-disc)
4. Choose **OK** or press **Ctrl+Enter** to save valid changes and close. A validation error marks the fields that need attention. Leave the editor open, correct them, then save again.

A saved disc needs a disc title and at least one track. A saved track needs a title, an active genre, and a composer or performer when its genre requires one. Disc numbers are positive and unique. Normal deletes leave old disc numbers retired. [Choose a genre type and credit rule](#choose-a-genre-type-and-credit-rule)

When at least one row from the edited disc remains visible in an ordinary catalog view, saving can select and reveal the saved track while keeping its disc in context. If you deliberately browse away until the disc is out of view, later saves leave you where you are. Cadenza keeps your search, sorting, view, and tier. To return deliberately to the edited disc, use **go to disc** beside the **Disc index**. It resolves any unsaved changes, closes the editor, opens **Music → index**, clears the active search, and positions the disc in the results.

#### Media and audio details

| Media or format | Fields and behavior |
| --- | --- |
| **CD** | Default media. Selecting it clears the audio-format fields |
| **file** or **blu-ray** with a blank **Format** | Use a blank format when it is unknown. Clearing it also clears the dependent fields |
| **Lossless** | **Bit depth** and **Sample rate** |
| **Lossy** | **Codec**, **Bit rate**, and **Sample rate** |

Switching between **file** and **blu-ray** keeps compatible values. These fields describe the disc. To see where the files live, use the read-only **Disc filepaths** section of a saved disc. **Open folder** opens the path in Windows, and the refresh icon checks the disc across enabled sources.

#### Use editor suggestions

Editable credit and filing fields accept free-form text. Suggestions come from saved data and filter as you type. Matching ignores case and accents while preserving the spelling of the value you accept. **Filed under** and **Composed by** can match a composer's normal or surname-first form. Choosing a suggestion records the normal name in the field.

Use the mouse or **Up** and **Down** to choose a suggestion, then press **Enter** or **Tab**. With an open list and no explicit choice, either key takes the first visible suggestion. The **Genre**, **Media**, and audio-format selectors use the available choices.

### New Disc

Choose **New disc** or press **Ctrl+D** in the main window. From the editor, **Ctrl+D** saves the current valid entry before opening a new-disc draft.

A selected entry can provide useful template values. The new disc title, opus, filing label, label, sound quality, and both notes fields start blank. If Cadenza carries over the track title, check that it describes the first work on the new release. The new disc title receives focus so you can enter it immediately. Cadenza assigns the next catalog number when the new disc is saved. A full catalog replacement resets the numbering from the imported data.

### New Track

Select a track from the disc you want to use, then choose **New track** or press **Ctrl+T** in the main window. In the editor, **Ctrl+N** saves the current valid edit and prepares another track on the same disc.

The new track inherits useful template fields. Its title is selected for quick replacement and its opus starts blank. Check the genre and credits for each new work. **OK** saves the new track and closes the editor. If you also edited disc fields while adding a track, the new track and disc changes save together.

If the status says **Save unconfirmed. Save again to check the same entry**, keep the editor open and use save again. Cadenza retains your draft and checks for the original entry before inserting one.

### Edit Selection

Use **Edit selection...** when several tracks need the same change, such as a corrected performer credit. Select the desired rows and check the editor's track and disc counts before editing.

1. Select the rows, then choose **Edit selection...**.
2. Change the shared fields you intend to update. The selection workflow applies the fields you edit. To revise a track's **Title** or **Opus**, open that track individually.
3. Review the selection and choose **OK**. The selected changes, any related disc updates, and an approved destination disc save together.

#### Move tracks to another disc

For a saved track or selection, use **Edit disc ID** to enable the compact **Disc index** field. **Edit disc** is the control for ordinary disc metadata.

- Enter an existing number to move the selected tracks to that disc.
- Enter an unused number to create a destination disc from the source details when the selection allows it.
- Review both the source and destination before saving. A source disc that has no tracks left is removed as part of the saved move. A disc that still has tracks stays in the catalog.

A catalog move changes SQL records. If you also rearrange corresponding audio folders, keep the folder names consistent with their intended disc numbers and refresh the affected sources. [Move, split, or copy a disc folder](#move-split-or-copy-a-disc-folder)

### Performed By Field

Enter one performer per line in **Performed by**. Cadenza saves the list with semicolons between names. Click into the field and check the selection before typing. Initial focus can select all existing names, which makes it easy to replace a list or inadvertently replace one you meant to keep. To add a person, place the cursor where you want the new line.

### Unsaved Changes

**Close**, **Escape**, closing the app, or choosing another record can prompt you about the current draft. Use **Save** to apply it, **Discard** to proceed without the draft, or **Cancel** to return to editing. If a save fails validation, the editor stays on the current record for correction.

### Deleting

Use **Delete track...** inside the editor and read the confirmation before proceeding. If the selected tracks are the last ones on a disc, the confirmation also identifies the disc that will be removed. Cadenza then closes the editor and reloads the results near the deleted music when possible.

Deletion removes catalog records. To recover deleted entries, use a suitable catalog backup. [Library backups](#library-backups)

## Folder Tree And Audio Filepaths

Open **Music → folder tree** for all enabled sources in the current tier, including **Folders without genre**. Open a genre's **folder tree** to see its assigned sources in that tier. **ALL** includes enabled sources across tiers. A file in a source without a genre keeps its disc's saved catalog genre.

### Recognize a disc folder

1. Find the catalog number shown under **CD** in the catalog or **Disc index** in the editor.
2. Put the audio beneath a folder inside an enabled source. Use a four-digit number from `0001` to `9999`, padded with leading zeros if needed. Use one of the two forms below.
3. Refresh the affected source. If the number matches a saved disc, Folder Tree lists the FLACs under that folder occurrence. Several physical files can be stored under one disc or its subfolders.

| Form | Example |
| --- | --- |
| Four-digit number and a title | `0123 Schubert Recordings` |
| Title followed by a hash and four digits | `Schubert Recordings #0123` |
| Split disc with a lowercase segment suffix | `0123a Schubert Recordings` and `0123b Schubert Recordings` |

Use a space between the leading token and the title, or between the title and the trailing hash. A parenthetical number belongs to the title. A name exposing more than one catalog identity can be reported as ambiguous. File numbers such as `01 -` describe the order of the physical files and can help verify a relocation. The catalog track order remains independent.

### Read the Folder Tree tabs

| Tab | What it shows | What to do |
| --- | --- | --- |
| **FILES** | Known disc folders and FLACs in this tier and genre | Select an exact file to play, or select a file or folder to open its location |
| **MISSING** | Confirmed missing paths and last-known files from an unavailable source | Reconnect the source or locate the moved folder, then refresh. Use **Forget selected...** for confirmed-missing observations you intend to remove |
| **ERRORS** | Catalog or backup filepath issues in this scope | Select a row to read the reason. Press **Enter** or double-click a row with a catalog entry to open **Edit Music** |
| **Unknown** | Loose FLACs or numbered folders without a matching catalog disc | Check the folder's Disc ID and shape. A selected playable FLAC can still be opened directly |

**FILES** groups by Disc ID and folder path. Under **ALL**, headings include the storage role so folders from different tiers are distinguishable. Click **CD track**, **File path**, or **Status** to sort within a group.

![The FILES tab filtered by Disc ID 1820 with one D 759 FLAC selected in the incoming source.](images/cadenza-guide-folder-tree.jpg)

*In ALL, searching Folder Tree for disc 1820 brings its physical files into view. The highlighted row is one D 759 movement in the incoming folder.*

**Unknown** is shared by all genres within the selected tier. It groups rows by source and folder. An unavailable source keeps its last-seen rows and is marked unavailable. When a successful refresh establishes a match, the file appears in **FILES**. **Unknown** closes when its last row clears. When the active **MISSING** tab clears, Cadenza returns to **FILES**. A restored **Unverified** path or a **Stale** path from a remap needs a local scan to establish its current status.

An **ERRORS** row can show an unsafe restored path for diagnosis. File actions require a usable path. Use the reason to decide what to repair. **ALL → Music → folder tree** includes issues with an unknown genre. [Read the red error panel](#read-the-red-error-panel)

### Refresh audio locations

After the main window opens, a background worker checks enabled sources once. Folder Tree reports scan progress while you work with the last-known SQL information. If that information is still loading, Folder Tree shows **Loading filepath data in the background…** and navigation remains available. Opening a view, switching tabs, or opening **Edit Music** uses the stored inventory. Use a refresh to check a later filesystem change.

| Control | What to select and what it checks |
| --- | --- |
| **Refresh selected** | Select a disc's folder or file and check that disc |
| **Refresh tab** | Check the sources for the current pane. On **Unknown**, this covers the enabled sources in the tier, or all enabled tiers under **ALL** |
| **Refresh filepaths** in **Edit Music** | Check the saved disc across enabled sources. The editor can show all retained locations for the disc |
| **Cancel** in Folder Tree | Request cancellation of the manual refresh that is running |

Manual refreshes become available after the startup scan finishes. If **Unknown** is absent and you want to check a tier's sources, use **Music → folder tree → FILES → Refresh tab**. A completed scan can reveal newly matched files, confirm a missing path, and update the repair messages.

A temporarily unavailable source keeps its last-known observations. For an explicitly configured folder, check its full path, including the drive or share. An inherited genre subfolder can count as empty if its parent is reachable and that subfolder is absent. Reconnect or restore the path before refreshing. **MISSING** can show the last-seen files as **missing (root unavailable)**.

### Detach and reattach a pane

Choose the staging tier, named **NEW** by default. Double-click a **FILES** or **Unknown** tab header to open its pane in its own window. You can also use the tab's **Detach** command where available. To put the pane back, drag its window over the main tab strip, close the detached window, or choose **Reattach**.

![The detached Unknown pane listing unmatched FLACs from NEW, with Reattach at the upper right.](images/cadenza-guide-detached-unknown.jpg)

*A detached Unknown pane keeps the staging file list in its own window. Reattach returns it to the main tab strip.*

## Play Music and Open Folders

| Starting point | Choose | Result |
| --- | --- | --- |
| One catalog row with an eligible file | **Play disc** or **Ctrl+P** | Hands a starting FLAC for the selected disc to Windows |
| One catalog row with eligible locations | **List files** or **Ctrl+L** | Opens the appropriate Folder Tree view and selects a starting file |
| One catalog row with an eligible folder | **Open folder** or **Ctrl+O** | Opens the preferred eligible disc folder |
| One physical FLAC in Folder Tree | **Play** or **Ctrl+P** | Hands the exact selected file to Windows |
| One folder or FLAC in Folder Tree | **Open folder** or **Ctrl+O** in the main window | Opens the selected folder or the file's containing folder |

Windows uses the default application for `.flac` files. If the status reports a successful handoff, Windows accepted the play request. The player controls playback and its queue. Windows also chooses the configured file manager for **Open folder**. Cadenza checks paths when you invoke a command. If the listed file has since moved, refresh the corresponding view.

### Start with a particular recording

1. Open the relevant catalog view or start with **ALL → Music → index**.
2. Search for the recording and select one row. If the same disc has audio in several tiers, choose the tier you want to use.
3. Choose **List files** to inspect the candidate in Folder Tree.
4. Select the exact physical file you want and choose **Play**. To inspect the directory in Windows, choose **Open folder**.

If **List files** opens Folder Tree without selecting a file, type the disc number in the Folder Tree search box and choose the file directly. Switch to **ALL** to look across enabled tiers. [Folder Tree example](#read-the-folder-tree-tabs)

In a limiting tier, catalog audio commands use that role. A fallback **NEW** entry with no active staging location can be browsed and edited, but needs a staging location for these file actions. To look across enabled sources, choose **ALL**. **List files** can route a source without a genre through the general **Music** Folder Tree.

### How Cadenza chooses a starting file

**Play disc** and **List files** compare eligible FLAC filenames with the selected catalog row's composer, title, and opus. In **ALL**, Cadenza compares eligible candidates across tiers. Curated, secondary, then staging priority breaks ties and determines the first-file fallback. If the filename evidence is inconclusive, Cadenza uses the first eligible file and reports the playback fallback in the status line. **Open folder** uses the first preferred eligible folder.

When a disc has active folders in several tiers, the status line may warn that Cadenza cannot confidently locate the selected work in the current tier. Uncertain catalog rows can remain visible. Use **List files** to see the suggestion, or open Folder Tree and select an exact FLAC. The filename comparison is a temporary starting-point choice. Files remain cataloged with their disc folder.

#### Filename examples

| Evidence | How it affects the choice |
| --- | --- |
| Initial physical track numbers | Cadenza ignores a recognized leading file number when comparing the work |
| Work numbers | `Sonata no. 7` can match `Sonata No. 07`. `Sonata 20` and `Sonata 15` describe different works |
| Letter-first work numbers | Explicit identifiers such as `no. C1` and `no. f1` compare case-insensitively. Different identifiers count as conflicting evidence |
| Opus and ranges | `6 nr. 7` can identify the same work as `Op. 6 No. 7`. `Op 6 Nos 7-9` can include 6.7, 6.8, and 6.9 |
| Catalog identifiers and movements | `D 959 I. Allegro` contains catalog identifier `D 959` and a separate movement marker. Direct punctuation and attached suffixes can be part of an identifier, as in `D 959a` |
| Key and close title matches | An explicit conflicting key or number rules out a candidate. Missing information is neutral. German `B-Dur` means B-flat major and German `H` means B-natural. A title embedded in a compound such as `Klaviersonate` needs strong supporting evidence |

Use explicit labels such as `Op.`, `No.`, or `Nr.` where they help distinguish works. A bare pair such as `6 7` leaves the opus unresolved. Work labels such as `no`, `nr`, and `number` accept singular or plural forms. A space after a catalog number ends that identifier, while attached punctuation can join components such as `10.1` or `23-2`. Cadenza compares the file name to choose a starting point. To confirm a particular recording or movement, check the physical filename in Folder Tree.

## Maintain Audio Folders

### Move, split, or copy a disc folder

| Change you make in Windows | How to prepare and check it in Cadenza |
| --- | --- |
| Move a folder | Keep its Disc ID. Refresh the source genre's Folder Tree. If the old folder disappeared, Cadenza checks other enabled roots for that ID |
| Split a folder | Give each part a distinct lowercase suffix such as `0123a` and `0123b`. Refresh the affected sources to show both folders under the same disc |
| Copy a folder for a separate disc | Create a new catalog disc and give the copied folder its new Disc ID. Refresh to verify the association |

When moving a disc, keep the physical track numbers if you want Cadenza to verify the relocation automatically. It compares the complete number set across the old and new folders, including split parts. When the old paths are confirmed missing and every numbered file has a distinct replacement, Cadenza can retire the old observations.

When you reorganize subfolders within the same disc folder, track numbers can change. The scan can clear the old observations if it pairs every missing FLAC with a distinct current file by work and movement, with compatible performer credits. Common abbreviations such as `Gm` can match `G minor`. An ambiguous or incomplete set remains available for review.

### Verify a move to another genre

Folder Tree refresh, the startup scan, and **Refresh filepaths** in the editor check for genre moves. Keep every split part in the intended destination genre. A verified move requires the complete disc in one destination genre and tracks that meet the destination credit rule. An unavailable source, conflicting Disc IDs, a missing part, a placement across several genres, or mixed saved genres prevents automatic verification.

If the placement is verified but a track lacks a required credit, Cadenza keeps the saved genre and shows the disc in the destination **index** and **FILES** so you can repair it. Open the destination's **ERRORS** tab, read the reason, and open **Edit Music** on the affected row. Fill in the required credit and refresh the folders. A row with a missing composer can still appear in the **index** or a view that can use its other credits.

### Forget a confirmed-missing observation

1. Open the affected tier and genre's **MISSING** tab.
2. Select the confirmed-missing file or folder observations you intend to remove and choose **Forget selected...**.
3. Review the listed paths. Removing a folder observation also removes its child file observations. Removing a missing file beneath an active folder affects only that file's observation.
4. Confirm the removal and check the result.

This action cleans up last-known SQL observations. The catalog and audio remain intact, and a later scan can rediscover a physical location that still exists. For an offline source, reconnect and refresh first so you can distinguish an unavailable path from a confirmed removal.

### Write managed notes beside the audio

1. Select one or more retained disc folders in Folder Tree and choose **Notes...**.
2. Review every proposed target and its status. The preview shows the full Markdown content, including disc notes and catalog-entry notes in catalog order.
3. Choose **Write notes** to publish eligible files. Cadenza checks the folder and any existing notes again before it writes.

![The managed notes preview showing a target ready to create, its execution status, and the generated Markdown.](images/cadenza-guide-managed-notes.jpg)

*Check the target row and the complete generated document before choosing Write notes.*

New files use the name `Cadenza Notes.md`. Cadenza can update an existing managed `MusicLibrary Notes.md` in place. An existing file needs Cadenza's managed marker to be eligible for replacement. A blocked target shows its reason. In a batch, the first write failure stops later targets and the result distinguishes completed, failed, and unstarted writes.

Managed notes appear in the audio folder after an explicit write. Keep them with your audio-folder backup if you want to preserve the exported files. Your disc and track notes in the catalog are included in a native library backup.

### Preview and apply a folder-name conversion

You can convert a recognized folder between the leading and trailing-hash naming forms while keeping its Disc ID and optional split suffix.

1. Select physical rows in Folder Tree. Cadenza makes one preview entry per disc folder even if you select several files from it.
2. Choose **Convert selected to #dddd format...** or **Convert selected to leading dddd format...**.
3. Review the original and proposed paths and the **Ready** or **Blocked** status for each folder. Select one folder to inspect its detailed checks and files. Click the selected folder again to return to all entries. A block can come from an unavailable or stale location, an ambiguous ID, a name already in the requested format, a target collision, or other path and inventory checks.
4. Pause external synchronization tools and close applications holding the folders. Choose **Perform rename** when the ready entries are the ones you intend to change. The preview is read-only until you invoke this action.

![The folder conversion preview with a Ready folder selected, a long-path warning, and affected file rows.](images/cadenza-guide-rename-preview.jpg)

*Selecting a folder in the preview shows its planning checks, path-length warning, and affected files.*

**Perform rename** includes every **Ready** entry. Cadenza rechecks the whole ready set before it begins. If the evidence changed, reopen a fresh preview. During execution it renames one folder at a time, verifies the target, and updates the SQL paths. Existing targets are protected. Execution stops at the first failure and preserves each completed outcome.

### Recover or reverse a rename

Cadenza journals folder operations in SQL. After an interrupted or uncertain result, restart Cadenza so it can inspect the original source binding, both exact paths, and the expected inventory. Restore access to the original location if it is offline or was remapped. Use **Retry folder recovery** in Folder Tree when it becomes available.

Recovery can finalize a verified rename that already happened. For a completed operation, **Preview reverse...** prepares a separate reviewed rename back to the previous naming form. Inspect its ready and blocked entries before running it.

If a rename, refresh, or import completed with a warning about reloading the display, check the reported operation outcome. The last published paths can remain visible until you refresh or restart. Reopen or refresh the view to see committed data.

## Manage Genres

Choose **Settings → Manage Genres**. The dialog opens on **Genres**. Its tabs manage related parts of the same catalog.

| Tab | What you configure |
| --- | --- |
| **Genres** | Genre definitions, types, credit rules, associated audio sources, and navigation order |
| **Tiers** | The names for the curated, new arrivals, and secondary tiers |
| **Folders without genre** | Full source paths that participate in a tier while keeping each disc's saved catalog genre |

A draft needs to be applied or discarded before you switch tabs or start another change. Applying reloads the saved values on the same tab. Close the manager to refresh the main navigation. Cadenza remembers this dialog's size on the workstation.

![Manage Genres with Classical selected, showing its Composition type, credit rule, and three source folders.](images/cadenza-guide-manage-genres.jpg)

*The Classical genre summary shows its saved credit rule and a separate source folder for each of its three tiers.*

### Choose a genre type and credit rule

| Setting | Effect |
| --- | --- |
| **Composition** | Adds views by composer, conductor, orchestra, performer, instrument, composer and opus, composer and disc title, and composer and work title |
| **Disc** | Adds the performer view beside **index** and **folder tree**. **Sounds & Other** uses this type |
| **Require composer or performer** | A track needs at least one of these credits before it can be saved |
| **Composer and performer may both be blank** | Tracks can be saved with both of those fields empty |

Use **Add** for a new definition and **Edit** to change an existing one. Renaming keeps the track assignments and saved view settings. Changing the type updates the available views. When the previous view is absent after a type change, Cadenza falls back to that genre's **index**.

### Add or change source folders

1. On **Genres**, select a genre and choose **Edit**. Open **Folders without genre** to configure sources that are shared across the catalog.
2. Assign the full folder path to the intended tier. You can add several folders for the same genre and tier.
3. Choose **Review change** and check the active paths, offline folders, and other effects. Choose **Apply changes** when correct.
4. Close the manager and refresh the affected Folder Tree sources after the startup scan has finished.

For nested sources, the most specific configured folder owns the file. Moving a path to a different tier or genre deactivates its previous binding and retains the previous observations. **Inactive source history** shows each retained tier and path combination once for the selected genre or for folders without a genre.

On upgrade, Cadenza retains committed SQL source settings. It can adopt the former intake as a **NEW** source when its ownership is clear. If adoption needs review, the red error panel identifies the path to inspect. A fresh catalog begins with zero enabled sources.

### Rename tiers or reorder genres

- On **Tiers**, give the three tier roles distinct names. Choose **Review names**, then **Apply names**. **ALL** still gives you the complete catalog.
- On **Genres**, drag a genre or spacer above or below another item. You can also use **Move up**, **Move down**, **Alt+Up**, or **Alt+Down**. Add or remove `*` spacers to group related genres, then choose **Apply order**. **Music** stays first.

### Retire a genre

Select the genre, choose **Delete**, and review the consequences. Choose another genre for its tracks or select **Leave tracks Unassigned**. The review identifies track and disc counts and the source bindings that will become inactive.

Unassigned tracks remain visible in **Music → index** and in **Music → folder tree → ERRORS**. Open **Edit Music** to assign an active genre when ready. Use **Discard draft** to return to the saved settings before you apply.

### Configuration CSV

Use **Export CSV…** on **Genres** for the active source folder list. It writes UTF-8 with a byte-order mark and three quoted, semicolon-delimited columns.

~~~csv
"TierName";"GenreName";"SourcePath"
"PRIME";"Classical";"D:\Audio\Classical"
"NEW";"";"D:\Audio\Incoming"
~~~

Use one row per folder. Enter an existing genre name or leave **GenreName** blank for a folder without a genre. Blank rows are ignored. The import accepts semicolons or commas. Set genre menu order in the **Genres** list.

**Import CSV…** treats the file as the complete source list. An unfamiliar tier name needs to be matched to a current tier. Review every addition, reassignment, and deactivation before you apply. A path left out of the file is proposed for deactivation. A header-only configuration CSV therefore proposes deactivating all active sources.

**Reset to default** reviews the original genre and tier names, menu order, and preset source folders under `F:\MUSIC`, `F:\MUSIC - LESS GOOD`, and `F:\CD-RIP`. The preset includes the `F:\CD-RIP\-incoming-` staging source. You can export the current sources from the review. Cadenza retains catalog records and displaced source history and asks where to assign tracks in retiring genres.

## Library Backups

Open the settings button at the bottom of the left pane. Choose the action that matches your goal.

| Goal | Command | What changes |
| --- | --- | --- |
| Save a catalog copy | **Export library backup...** | Writes a native `.cadenza.json` document |
| Bring supported additions or newer edits into an existing catalog | **Import new or modified library data...** | Applies reviewed changes from a native backup |
| Restore a complete catalog or seed an empty one | **Replace library from file...** | Replaces the current SQL catalog, after review and confirmation |
| Copy source-folder configuration | **Manage Genres → Export CSV…** | Writes the active source-folder list |

![The Cadenza Settings menu with backup export, full replacement, and incremental import at the top.](images/cadenza-guide-settings-menu.jpg)

*The three library backup and import commands are grouped at the top of Settings.*

A native backup reflects one consistent SQL state. Format 8 includes disc and track data, notes, portable identities, catalog numbering, genre definitions, tier names, navigation order, and supported observations of audio sources, disc folders, and files. Keep separate copies of the actual audio, any folder-side files, and the workstation settings you want to carry forward.

### Export a native backup

1. Choose **Settings → Export library backup...**.
2. Choose a destination for the `.cadenza.json` file.
3. Keep the export with the date or other description that will help you choose the right version for recovery.
4. For a workstation transfer or full restore, keep the export accessible from the receiving machine.

### Replace or restore the whole catalog

1. Export the current catalog if you want the option to restore it later.
2. Choose **Settings → Replace library from file...** and select a supported native backup or catalog CSV.
3. Read the preview. Check the disc and track counts, incoming genre settings, and any repair issues.
4. Confirm only when you intend to replace the catalog. If the input file or relevant SQL storage bindings changed since the review, reopen the preview.
5. After restore, review sources in **Manage Genres**. Apply the correct local paths and refresh Folder Tree to verify them and rebuild **Unknown**. Use **ERRORS** to inspect repairable credits, genres, or isolated filepath evidence.

A malformed file, unusable catalog identity, or empty or header-only catalog CSV leaves the current catalog in place. Native replacement preserves supplied catalog numbers and timestamps. Versions 7 and 8 preserve portable identities. Versions 6 and newer can restore usable filepath observations as unverified data until a local scan confirms them.

Format 8 can carry custom genres, credit rules, Unassigned tracks, sources with or without a genre, and usable tier labels and navigation order. Observations depend on a matching receiving source identity, path, tier, and optional genre. Foreign sources stay inactive until reviewed. Older backups retain the receiving catalog's presentation settings and fit the order to the restored genres. Re-export can carry original repair evidence that could not be stored as ordinary catalog fields or usable paths.

### Import additions and newer edits

1. Choose **Settings → Import new or modified library data...** and select a native library backup.
2. Review additions and newer edits. Select an entry to compare its current and proposed values, including notes.
3. Review folder and file inventory changes. The preview shows observations proposed for addition, retention, or marking as stale.
4. Resolve any legacy matches that rely on catalog numbers. Confirm a match only when you can identify the original record, then review the resulting changes again.
5. Apply the reviewed changes. If the file or relevant catalog data changed since the review, open a fresh preview.

The incremental importer uses stable portable identities and modification times. It lists Disc ID changes, track moves, and reuse of a track number by a different track for manual handling. It withholds related location changes when a match is unresolved and skips rows without a modification timestamp. A confirmed retry reports the original committed outcome. Use full replacement when you need to restore the entire catalog including the applicable presentation settings.

### Understand the two CSV formats

| CSV purpose | What the file contains |
| --- | --- |
| Legacy catalog import | Disc and track fields. Cadenza accepts the Lotus Notes-compatible layout and the headerless legacy v1 SQL export. Use Windows-1252, quoted fields, and semicolons |
| Manage Genres configuration | Active source folders with **TierName**, **GenreName**, and **SourcePath**. Export uses UTF-8. Import accepts semicolons or commas |

Legacy catalog CSV is a startup or replacement input. Cadenza assigns fresh track indexes and timestamps on CSV replacement. Native versions 3 through 8 can be used for replacement, and newer native backups preserve the stable identities needed for incremental update. [Initial import formats](INSTALLATION.md#initial-data-import)

### Move a catalog to another workstation

1. On the owning workstation, finish or recover folder operations, export a native backup, and close Cadenza.
2. On the receiving workstation, use **Database Setup** to select an empty SQL catalog with a different database name. Restore the native backup there.
3. Review the transferred source definitions in **Manage Genres**. Apply the receiving machine's full paths, then refresh Folder Tree.
4. Verify some discs, tracks, and playable files before you use the new catalog for day-to-day work.

The SQL Server can remain on a remote machine. The catalog's one writable Cadenza profile is a separate requirement. Keep the original catalog available until you have verified the transfer. [SQL setup and workstation transfer](INSTALLATION.md#moving-a-catalog-to-another-workstation)

### Upgrade from Music Library

Cadenza was formerly Music Library. An upgrade keeps the configured SQL database and copies missing preferences into the Cadenza profile. Legacy `.musiclibrary.json` backups and managed `MusicLibrary Notes.md` files remain usable. New backups and note files use the Cadenza names.

Before changing versions, keep the previous installer and suitable SQL and native backups. Use the installation guide if you need to roll back an upgraded schema or uninstall. [Upgrades and rollback](INSTALLATION.md#upgrading-and-rolling-back) · [Uninstall](INSTALLATION.md#uninstall)

## Text Size And User Settings

| Setting | What you can change |
| --- | --- |
| **Settings → Text size** | **Decrease**, **Reset**, or **Increase** text sizing. Changes apply immediately to application text and button labels. The selected offset from `-2` through `+4` is remembered |
| Column widths | Drag the column edges in your current view. Cadenza remembers each view's widths |
| **Settings → Double-click action** | Choose **Play disc** or **Open in editor** for ordinary catalog rows. **Play disc** is the compatibility default |
| **Settings → Alternate media key handling** | Use native Windows media commands when standard capture is unreliable |

For a catalog-linked file in Folder Tree, double-click or **Enter** opens **Edit Music**. Use **Play** for the exact file. With the main window active, the media play/pause key performs the same contextual action as **Ctrl+P**. A handled native media command is consumed by Cadenza. The alternate mode uses native commands, while standard mode also listens for the normal WPF media-key event.

Cadenza remembers window position, view, tier, double-click action, media-key mode, Folder Tree pane state, text size, and column widths in the Windows user profile. Local settings are under `%APPDATA%\visualtech.dk\Cadenza`. Windows stores the `.flac` player association. A catalog backup and a copy of local settings serve different purposes.

Choose **Settings → About Cadenza** to see the installed version. Choose **MIT License** there to read or copy the license text. **Settings → Quick Reference...** opens a reference window you can keep beside Cadenza. Choose **Settings → User Guide...** to open the illustrated PDF in your default Windows PDF viewer.

## Keyboard Browsing

Use these keys while the applicable window or browsing area has focus. Buttons or text-entry controls keep their own keyboard behavior.

### In the main window

| Key | Action |
| --- | --- |
| **Up** or **Down** | Move one row |
| **Page Up** or **Page Down** | Move one page |
| **Home** or **End** | Move to the first or last row |
| **Ctrl+Home** or **Ctrl+End** | Move to the first or last row and the leftmost horizontal position |
| **Left** or **Right** | Scroll the ordinary results horizontally |
| **Shift+Up** or **Shift+Down** | Extend an ordinary catalog row selection |
| **Ctrl+F** | Focus search and select its current text |
| **Escape** in search | Clear the search and return to browsing |
| **Enter** | Open the selected catalog row or a linked Folder Tree row in the editor |
| **Ctrl+D** | Start a new disc |
| **Ctrl+T** | Start a new track from the selected catalog row |
| **Ctrl+E** | Open the selected entry for editing |
| **Ctrl+P** or media play/pause | Play the selected disc or exact physical FLAC in the active view |
| **Ctrl+L** | List the selected catalog disc's files |
| **Ctrl+O** | Open the selected folder or file location |

### Jump by typing

In an ordinary grouped view, start typing a category name to jump to a match. In a flat view, type the beginning of a value in the first visible column. Each jump starts at the beginning of the current results. In Folder Tree, type the disc number without leading zeros to jump to its first matching row in the active pane. Click the search box or use **Ctrl+F** when you want to filter the view instead.

### In Edit Music

| Key | Action |
| --- | --- |
| **Ctrl+N** | Save the current valid edit and start another track on the same disc |
| **Ctrl+D** | Save the current valid edit and start a new disc |
| **Ctrl+E** | Enable ordinary disc-field editing where available |
| **Ctrl+Enter** | Save valid changes and close |
| **Escape** | Close, with an unsaved-changes prompt when needed |
| **Enter** or **Tab** with a suggestion list open | Accept the selected suggestion, or its first visible entry if you have made no selection |

## Troubleshooting

| Symptom | What to check |
| --- | --- |
| Cadenza opens Database Setup or fails to start | Check the server or instance name, connection, and SQL permissions. Use **Test connection**. For a remote encrypted connection, use a server name and certificate Windows can validate. [Database Setup](#database-setup) |
| The catalog belongs to a different workstation profile | Open it on the owning workstation or transfer through a native backup into an empty catalog for the new profile. [Move to another workstation](#move-a-catalog-to-another-workstation) |
| A track is missing from the current catalog view | Switch to **ALL → Music → index** and clear the search. Look for the disc number or title. Check whether the track has an active genre and credit appropriate to the view. [Choosing Views](#choosing-views) |
| A genre or tier is missing from the selector | Check the active tier. **ALL** lists all active genres. A limiting tier needs an enabled source, and its menu lists the genres with sources assigned there. [Manage Genres](#manage-genres) |
| A file or folder is under **Unknown** | Check the source, the anchored four-digit Disc ID, and whether a matching disc is saved. Rename the folder if needed, then refresh. [Recognize a disc folder](#recognize-a-disc-folder) |
| **MISSING** lists files from an offline drive | Reconnect the drive or share at the configured path and refresh. Last-known observations can remain visible while the source is down. [Refresh audio locations](#refresh-audio-locations) |
| **Play disc** or **Open folder** is unavailable | Select one catalog row with an eligible location in the current tier. Try **ALL**, or play a known physical FLAC directly from Folder Tree. [Play music and open folders](#play-music-and-open-folders) |
| The wrong movement opens or the player never appears | Use **List files** to inspect the starting point, then select the exact FLAC. Check the Windows default for `.flac` and verify the file still exists. [How Cadenza chooses a starting file](#how-cadenza-chooses-a-starting-file) |
| Save marks a field in red | Check the disc title, track title, active genre, required credit, and disc number. Correct the indicated fields and save again. [Editing a track or disc](#editing-a-track-or-disc) |
| A folder move left a genre repair message | Open the named tier and genre's Folder Tree **ERRORS** tab, fix the reported catalog values, and refresh the affected sources. [Verify a move to another genre](#verify-a-move-to-another-genre) |
| A rename stopped or its result is uncertain | Reconnect the original source and use startup recovery or **Retry folder recovery**. Read the recorded outcome before running a new rename. [Recover or reverse a rename](#recover-or-reverse-a-rename) |
| An import review expired or reports a match conflict | Reopen a changed input or catalog review. Check the exact conflicting disc or track. [Import additions and newer edits](#import-additions-and-newer-edits) |

### Read the red error panel

The panel beside **Settings** follows you across views. It can report an offline source or show a message such as `File errors in PRIME Baroque.` Select the indicated tier and genre, then open **folder tree → ERRORS**. If the message names **ALL**, select it. If it names **Music**, or the genre has no view in that tier, use the general **Music → folder tree** view. Select the row to see the complete reason and any available action.

You can select and copy part of the panel text with **Ctrl+C**. It scrolls if the list grows beyond its visible area and clears as the affected scopes have their issues resolved and Cadenza loads the refreshed state.

## Glossary

| Term | Meaning |
| --- | --- |
| **Disc** | The catalog record for a release or collection unit, with shared metadata and at least one track |
| **Disc ID**, **Disc index**, **CD** | The same user-visible catalog number where the interface uses these labels |
| **Catalog track** | A searchable work, song, or other entry saved under a disc |
| **Physical file** | A FLAC on disk, observed beneath a disc folder or listed as unmatched audio |
| **Source** | An enabled or retained full Windows folder path with a tier and optional genre |
| **Tier** | A named storage role you can use to scope browsing and file actions. **ALL** combines the catalog |
| **Observation** | A stored result from discovering a path or verifying its state, such as known, missing, or unverified |
| **Native library backup** | A JSON export of catalog data and supported settings and observations for library restore or transfer |
