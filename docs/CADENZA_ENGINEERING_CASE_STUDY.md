# Engineering decisions behind Cadenza

**Franz Ruben Mannstaedt · November 2026**

[Read the PDF](Cadenza%20Engineering%20Case%20Study.pdf)

Cadenza Music Library is a Windows desktop application for cataloging classical and modern music, and finding and playing the audio that belongs to it. It stores the catalog in SQL Server and scans my existing FLAC folders. It will play recordings, using my chosen Windows player, and open its folder in my usual file manager.

The project started as a replacement for a library I had been using in IBM Notes. I wanted to keep the catalog I already had, improve how I could browse it, and find the recording I meant to play among files stored in several places. I moved the catalog across through a CSV export and kept the audio files where they were. That made it important to distinguish a missing file from one on an unavailable drive.

I built Cadenza with Codex. I brought the requirements, the music collection, and the hands-on tests. I set the architecture and coding standards, decided which tradeoffs to accept, and chose when to test or package a build. Codex traced the implementation, proposed designs, wrote substantial portions of the application and its tests, and documented what it verified. When the application behaved differently on my computer, I brought the exact sequence and screenshots back into the work.

I also used Cadenza to develop the skills that guided Codex. I could see when a review had checked the wrong thing or a test had missed the sequence I used. Those observations gave me something concrete to change in the instructions for the next project or session.

![Cadenza’s composer and opus view behind its Edit Music window.](images/cadenza-catalog-editor.png)

*The same Schubert recording in the composer-and-opus view and the separate Edit Music window.*

## From a Notes export to a working catalog

I asked for a WPF application with a SQL Server backend and gave Codex a CSV exported from Notes. Early on I reduced the input to a smaller set for testing. I asked to get the data and the first EF migrations into place before developing the interface. The old format still matters when replacing or seeding a catalog. Its semicolon-delimited, quoted records use Windows-1252. Daily use takes place against SQL Server.

### Giving the records stable identities

My catalog numbers mean something to me. A disc’s `DiscIndex` is the unique number I see and use in recognized folder names. Its `Disc.Id` is the internal database key that existing tracks and folder observations reference. I wanted to be able to correct a catalog number without changing which record a track belonged to. Native backups later acquired portable disc and track identities so an incremental import could recognize records across catalogs.

One catalog track can describe a whole work. A symphony can therefore have one title, set of credits, and set of notes in Cadenza and four FLAC movements on disk. A recording can also occupy more than one folder or storage tier. The inventory records FLACs under disc-folder occurrences. When Cadenza needs a starting file, it evaluates the currently available evidence for the selected work.

### Assigning ownership in the code

| Layer | Responsibility |
| --- | --- |
| Domain | Disc and track entities, catalog identity, and metadata types |
| Application | Catalog queries, editing rules, validation, and view projection |
| Infrastructure | EF Core, SQL Server, migrations, imports, and Windows filesystem access |
| Presentation | View models, command state, selection, and view loading |
| WPF executable | Windows, bindings, keyboard and grid mechanics, and dependency wiring |

Keeping these responsibilities explicit gave us a way to discuss where a fix belonged. An opus sort rule belongs with projection. Bringing the selected row into the viewport is WPF work. The repository can supply a consistent read of both catalog and location evidence so those decisions use the same underlying state.

## Giving Codex a repeatable workflow

I wanted a new Codex session to be able to pick up the application from the repository. I often began by asking it to read the project guide, architecture, business rules, and WPF mechanics, then tell me what it understood before editing. The answer exposed misunderstandings while the cost of correcting them was still low. The read-first instructions live in `AGENTS.md`. The current state and handoff describe what was verified and what still needs attention.

I began keeping review and delivery instructions with the project as well. Early versions lived under `.ai/skills`. The current repository keeps named skills under `.agents/skills`, with a `SKILL.md` for each workflow and a supporting reference where the checklist needs more detail. I refined these instructions with Codex and carried them into other projects, including the Ledger.

| Skill | How I used it |
| --- | --- |
| Architecture review | Trace ownership and dependencies across the solution and examine where design drift made changes harder. |
| Code review | Follow defects and regressions through callers, persistence, framework behaviour, and tests. |
| UI review | Check visible state, keyboard and selection behaviour, command availability, and layout. |
| Implementation plan and plan runner | Agree the desired behaviour and verification before coding, then work through stages with evidence for each gate. |
| Refactor planning | State the existing behaviour and contracts that a structural change must preserve. |
| Documentation refresh and handoff generation | Check the guides against implementation and record decisions, results, and remaining work for the next session. |

A non-trivial plan gave me a place to decide consequences before Codex implemented them. In Manage Genres, for example, I tested the saved dialog and asked for global tier names, aligned source paths, and an overview I could inspect. We worked through the meaning of omitted CSV rows and which settings belonged in a portable file. As the CSV became a list of source mappings, I asked to remove navigation spacers from the export. By the end, the source CSV had three fields, while genre ordering remained an operation in the application.

## How I tested and revised the skills

### Start with the instructions themselves

I wanted the skills to carry the practices I would use in another project. While adapting them for AegisSync, I asked Codex to move older guidance into the `SKILL.md` format and check the references. I then asked for a reusable core and companion material for project-specific details. A code-review checklist can describe the kinds of failures to look for across applications. A repository can supply its own architecture, test commands, and acceptance rules. Codex checked that all eight skills passed the format validator and that their companion references resolved.

I also checked how the skills appeared in Codex after looking for them in the slash menu. That made discovery a separate check from having a well-written instruction file. The same separation helped when I subsequently designed a personal skill.

### See what the instructions do on real work

My strongest check was to use the skills in the application. In one batch-editing round I asked for an architecture review, then a whole-solution code review after the changes. I chose which findings to fix and requested a documentation refresh after the remaining issue. In a later review I approved a staged plan for four specific weaknesses. That let me look at the findings, their proposed scope, and the verification before implementation.

When a defect exposed a missing review check, I changed the instructions themselves. The editor incident in the next section led to an update in code review, UI review, the implementation plan and plan runner, and the WPF mechanics standards. The new instructions identify where the review needs to look and give it a sequence that can reproduce the risk. That is how I could tell whether the change to the skill would affect the next review.

### Continued Experimentation

Cadenza has proven useful as a testbed for new agent skills development. One of my upcoming agent skills, currently being tested on Cadenza and its companion project for Azure integration, is Tutor. Tutor is an interactive study helper and teaching skill built for general knowledge acquisition and in-depth study sessions. It integrates hands-on coding with explanations of what you are doing, why, and how.

## What a contaminated editor taught us

During testing I changed the orchestra on one recording, saved it, and opened a different recording to correct its composer. The second recording displayed the orchestra from the first. I closed the editor without saving and opened it again. The same wrong value appeared. I asked Codex to explain both the technical cause and why the review process had allowed it through.

An early correction guarded a deferred focus-loss callback, which was one possible write path. The investigation then found another route through an editable WPF `ComboBox`. Its suggestion collection could outlive the editor window. The collection view retained a current item, and WPF could restore that item as the new editor attached to the list. A two-way text binding with immediate source updates then wrote the restored value into the new editor model. Repository reads were fresh. The value was introduced as the editor was being bound.

Codex isolated the editable lookup state and made user typing or explicit suggestion acceptance the route that updates a field. We kept filtering, free-form text, and ordinary keyboard selection. The regression scenario began by creating the contaminating state in one record. It then opened another record, checked untouched fields, and closed and reopened the editor. The completed plan recorded 63 focused WPF mechanics checks and 685 non-UI checks for that correction. The installer still had its own owner-acceptance step.

### Putting the lesson into the next review

The updated check asks a reviewer to inventory every route that can write to the model. That includes binding triggers, current-item synchronization, commands, behaviours, and dispatcher callbacks. It asks which record owns the data at the moment of each write and whether the change came from user input or framework activity. Verification observes both the control and the model through the record transition.

That changed what I asked Codex to show me when calling an editor fix complete. A passing test that opens one clean record proves one useful thing. The contamination scenario needs a record that produces the state, a transition, and a second record that would reveal it.

I had used the same kind of test with the batch editor. I selected tracks from one disc, added tracks from another, then removed the first selection. The disc number cleared correctly when the selection became mixed. It stayed blank when the selection returned to one disc, although the Composer field recovered its shared value. The distinction mattered because I needed the editor to show which values were common to the tracks currently selected.

## Engineering around uncertain audio locations

I could test audio locations on my own collection in ways a fixture would have been unlikely to anticipate. In one session I temporarily renamed an entire source folder and saw scan warnings beside rows that still looked known. I also showed Codex a recording found in one tier while another tier reported an older occurrence missing. I wanted the display to tell me what had been checked and what the catalog had merely seen before.

We made those states explicit. An unavailable source retains its last successful observations. A successful scan can confirm that a file is missing at an observed location. Folder Tree places the evidence under the relevant storage scope, and **Unknown** collects unmatched audio across the tier. A catalog number can resolve to several folders, including split discs. The view and playback actions use that scope and evidence when presenting their choices.

To keep opening the catalog separate from checking the drives, Cadenza loads a versioned snapshot of the last-known locations off the WPF dispatcher. After the window opens, a supervised child process scans the enabled audio sources. The main process receives progress and refreshes the snapshot after reconciliation. I could keep browsing during the scan, and the final refresh preserved the visible rows until a replacement was ready when the result changed.

### Recovering a file operation

Renaming an audio folder crosses two systems. The filesystem move and the SQL update each have their own point of failure. Cadenza previews the old and new names, the affected files, and the evidence it used. On approval, it checks that evidence again, journals the operation, performs the move, verifies the destination, and records the resulting paths in SQL. Recovery can finish recording a verified move after interruption. A reverse operation receives its own preview and approval.

The same concern appears in incremental backups. Portable IDs help identify records when an export is opened in another catalog. A reused track number or a change that amounts to moving tracks requires particular care. The import review identifies updates it can apply and changes that need manual handling. I wanted the preview and the final record to agree about exactly what changed.

### Following a recording from search to playback

**List files** and **Play disc** use composer, title, and opus evidence to choose a credible starting file. The first eligible file is the fallback. The choice is transient. Folder Tree already represents a physical file, so **Play** there hands that exact selection to Windows. When the illustrated guide described the current behaviour and Quick Reference still said it selected the first file, I asked Codex to bring the two help surfaces into line.

## Reviewing architecture and measuring startup

### Making four small ownership changes

I asked Codex to do a whole-solution review and later approved a staged set of SOLID fixes. Catalog browsing and notes moved to a read contract, `IDiscReader`. Repair diagnostics moved into Application projection after Infrastructure had read the required data in one coherent SQL snapshot. Folder Tree gained a focused resolver for the catalog track to edit, while the shell retained responsibility for unsaved changes and window activation. The simulated rename service used by desktop tests learned to return the reverse preview that its UI advertised.

Each change had focused verification. The plan told Codex to preserve the database schema and the existing visible behaviour, apart from the intended test-fixture fix. That let me review concrete responsibilities and failure cases. The Release build associated with 2.5.3 passed 916 non-desktop tests. I confirmed my own checks before it was packaged.

### Comparing the same view on the same data

I timed the initial Music index on my own catalog and reported when a new build took longer to show its rows or cleared and repainted them. Codex separated the time spent reading and preparing data from the time spent displaying it. We also examined whether to store a tier on each disc. Measurements showed that folder and source membership was cheap to query, and it could already represent discs present in several tiers.

One optimization stored the default index display positions, updated them with the relevant catalog writes, and kept a fallback when a position was stale. The completed plan recorded five fresh Release processes per condition, alternating builds on the same disposable catalog copy and comparing row contents, grouping, and sort keys. The timed interval ran from process launch to the first populated WPF frame, with startup maintenance and scanning disabled for this comparison.

| Music index | Baseline median | Indexed median | Rows |
| --- | --- | --- | --- |
| ALL | 1,704.1 ms | 1,631.6 ms | 8,640 |
| PRIME | 2,654.4 ms | 2,543.9 ms | 7,104 |

Those are measurements of one change under those conditions. I also continued using the application on my own computer, where source scanning, saved layout, and other work can affect what I feel at startup.

## What had to pass before packaging

The project uses several sorts of tests. Application and ViewModel tests exercise rules and transitions directly. Disposable LocalDB integration tests cover migrations, backup and restore, and rollback. WPF mechanics tests exercise compiled controls and bindings. The FlaUI suite drives the running desktop, and the performance smoke tests use fresh processes. I also tested installed builds and the workflows I actually use.

For changes with a wider reach, I asked for a walkthrough I could run. The architecture acceptance plan uses a disposable Windows profile or VM, separate SQL catalogs, and copies of audio files. Its starting fixture has ten discs and thirteen tracks. The plan gives me actions and expected results, then points to controlled tests for harder failures such as losing the database acknowledgement after an import commits.

I made desktop availability an explicit gate. For the revised Manage Genres dialog, I told Codex when the computer was free and asked it to run live drag-and-drop tests before building 2.6.1. The first desktop run exposed an assumption in the automation. Selecting a partly clipped row scrolled the list. WPF accepted the drag, while the coordinates the test had measured earlier now landed on a different row. Codex made the test wait until both rows were fully visible before taking their coordinates. It also waited for Settings to become available after closing the dialog.

The rerun passed three live tests, covering a genre and a spacer drag as well as the surrounding navigation and editing checks. The 2.6.1 Release build passed 965 non-desktop tests. Codex then built the unsigned Windows x64 installer, checked both version stamps and the published worker startup, and kept the earlier installers. These checks cover separate parts of the release. They also leave room for my installed-app acceptance.

Later I checked that **User Guide** and **Quick Reference** worked in the installed app. I used screenshots to refine the palette, title bars, and the alignment of the tier and toolbar buttons. A tiny green strip above the tiers was obvious to me when zoomed in. The final 2.6.9 record includes an offscreen check of those bounds and 972 passing non-desktop tests. We refreshed the product flyer and all nine user-guide figures from that interface. The revised guide is in source for the next installer build.

## What I took from Cadenza

The most useful conversations started with something I could point to. A record showing the previous orchestra, an extra repaint, or a button that did not line up gave Codex a place to investigate. I could then decide what behaviour I wanted to preserve and what evidence would convince me we had fixed the problem. The architecture and tests made those decisions easier to carry into later work.

The skills became a practical way to keep those lessons. The editor defect gave us a more exact review procedure. The desktop drag failure gave us a better test. The availability gate clarified when the computer was free to drive and when I would do the final check. I later took the review, planning, and handoff workflows into the Ledger, where they could be applied to a different application.

I made Cadenza public with an illustrated guide and a two-page flyer that show my library. Before changing visibility, we removed the separate legacy catalog export from the old release and kept a verified local copy. The source, tests, and development guidance are now available to read alongside the product material.

### Engineering references

- [Public repository](https://github.com/rmannstaedt/Cadenza-Music-Library) and [architecture guide](https://github.com/rmannstaedt/Cadenza-Music-Library/blob/main/docs/ARCHITECTURE.md).
- [Repository instructions](https://github.com/rmannstaedt/Cadenza-Music-Library/blob/main/AGENTS.md), [skills](https://github.com/rmannstaedt/Cadenza-Music-Library/tree/main/.agents/skills), and [the WPF review update](https://github.com/rmannstaedt/Cadenza-Music-Library/commit/5f66ebeedc857c0eb0677b4e2095b6ce88c4d37a).
- [Editor isolation plan](https://github.com/rmannstaedt/Cadenza-Music-Library/blob/main/.agents/implementation-plans/completed/2026-09-03-editor-lookup-state-isolation.md), [SOLID remediation](https://github.com/rmannstaedt/Cadenza-Music-Library/blob/main/.agents/implementation-plans/completed/2026-11-25-solid-review-remediation.md), and [indexed startup comparison](https://github.com/rmannstaedt/Cadenza-Music-Library/blob/main/.agents/implementation-plans/completed/2026-11-25-indexed-music-display-order.md).
- [Architecture acceptance walkthrough](https://github.com/rmannstaedt/Cadenza-Music-Library/blob/main/docs/ARCHITECTURE_ACCEPTANCE_TEST_PLAN.md), [release verification notes](https://github.com/rmannstaedt/Cadenza-Music-Library/blob/main/.agents/context/progress.md), and [illustrated user guide](https://github.com/rmannstaedt/Cadenza-Music-Library/blob/main/docs/Cadenza-User-Guide-Illustrated.pdf).

*This account also draws on the original Notes migration conversation and the project chats “Run onboarding prompt,” “Review MusicLibrary project context,” “Review the full application code,” and “Explain why project skills are hidden.” The cross-project skills work draws on “Update documentation-refresh skill” and “Develop a Tutor skill.” Release figures refer to the recorded runs for their respective versions.*
