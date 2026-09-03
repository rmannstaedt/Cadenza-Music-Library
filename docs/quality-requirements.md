# MusicLibrary Quality Requirements

This document describes quality and performance requirements for user-visible behaviour in the WPF application.

## QR-01 — Common UI actions should resolve quickly

- QR-01.1 Common UI actions should normally complete in less than 1 second on a representative development machine with a representative local database.
- QR-01.2 Common UI actions include opening the application to a usable state, selecting a view, searching within already-loaded data, opening and closing the editor, and saving ordinary edits.
- QR-01.3 If an action cannot complete within 1 second, the application should push remaining work to a background thread and provide visible feedback that work is in progress.
- QR-01.4 Automated tests may use a more generous regression threshold to avoid flaky results caused by normal machine load.
- QR-01.5 A newer ordinary view, search, or editor-lookup request must cancel superseded request-specific work. Expected supersession cancellation is silent, and stale completion must not publish rows, status, lookup suggestions, or errors.
- QR-01.6 A newer library data-scope request must prevent cached, streamed, preloaded, or background Folder Tree results from an older scope from publishing. Scope changes use in-memory/SQL snapshot data and must not start filesystem work.
- QR-01.7 Functional correctness must not depend on a fixed elapsed delay, dispatcher-pass count, scheduler turn, or wall-clock resolution. Asynchronous UI and test workflows must use observable state, explicit completion/generation signals, or event-driven predicates; timeouts remain diagnostic/cancellation boundaries. Shared test polling uses a monotonic clock and may scale its circuit-breaker timeout through `MUSICLIBRARY_TEST_TIMEOUT_MULTIPLIER`. Deliberate debounce intervals, artificial test-mode work, process-cleanup limits, and Phase 3 performance budgets remain separately classified.
- QR-01.8 Ordinary catalog loads publish one complete current result rather than transient preview or partial batches. A filepath snapshot notification must wait for an older in-flight scoped load before comparing the latest requested-view membership. A redundant notification must neither cancel nor republish that load; when membership changed, the complete current rows remain visible until atomic replacement.

## QR-02 — Persistence tests should protect data integrity risks

- QR-02.1 Save workflows that intentionally span multiple persisted records should have focused automated coverage for rollback or no-partial-save behaviour where practical.
- QR-02.2 Transaction-oriented persistence tests should use an isolated temporary database, not the live music catalog.
- QR-02.3 Explicit retry tests should cover uncertain successful commits with fresh EF contexts where replay could duplicate or misreport catalog data.
- QR-02.4 At least one isolated integration test should migrate representative data from an older schema through the current EF migration chain.
- QR-02.5 Native backup export must read all payload tables inside one consistent SQL transaction and retain atomic destination-file replacement.
- QR-02.6 Noncritical UI-state and column-width JSON writes must use same-directory staging and atomic replacement so a failed write preserves the previous complete file.
- QR-02.7 Destructive cleanup of retained filepath observations must re-read and validate every selected root/path/Disc ID/status inside one transaction. Mixed folder/file targets either complete together or leave all observations unchanged, and integration tests must prove catalog preservation plus folder-child cascade behavior.
- QR-02.8 Normal modified `Disc` and `Track` persistence stamps must advance strictly beyond the entity's retained `LastModified`, even when consecutive writes observe the same UTC clock value or the clock moves backward. Backup restore and incremental import continue to preserve explicitly supplied timestamps.

## QR-03 — Filesystem views remain responsive and non-destructive by default

- QR-03.1 Opening Folder Tree, switching its panes, and opening an editor must use the shared last-known SQL snapshot and must not initiate filesystem enumeration or probing. The independent once-per-startup background scan may still be running.
- QR-03.2 Folder Tree projection and publication must run outside blocking UI work and publish pane rows in bulk. Grouped row virtualization must remain enabled for real catalog scale.
- QR-03.3 Preparing Folder Tree workspaces and scanning configured roots must not delay ordinary startup. Browser initialization never awaits Folder Tree preparation; snapshot loading runs off the WPF dispatcher even when Folder Tree is the restored startup view. Its loading surface must remain animated and non-modal, navigation must remain immediately usable, and late completion must not change the current view. Only the active Folder Tree workspace is prepared on demand, prepared workspaces alone react to shared snapshot changes, and the once-per-startup scan begins only after the main window is shown in an isolated low-priority worker process.
- QR-03.8 Startup and manual scan batches must not overlap. Every manual filepath-refresh surface and the Presentation refresh boundary must reject refresh while startup scanning is running. Startup progress, partial root failure, cancellation, and completion must remain typed and truthful; an unavailable root must not abort independent roots. Running progress must not trigger full snapshot materialization or bound-row projection, and WPF progress delivery must be coalesced below input priority. Terminal completion refreshes the interactive process's shared SQL snapshot once.
- QR-03.4 Catalog/import persistence completes independently from read-snapshot publication. A publication failure after commit must remain a truthful nonfatal warning and must never cause the durable mutation to be retried or reported as unsaved.
- QR-03.5 Normal interactive startup must acquire single-instance ownership before constructing the host or touching the database/filesystem. A second launch exits without initialization work.
- QR-03.6 Snapshot warning observers must be isolated individually; one failing observer must not escape publication or prevent later observers from receiving the warning.
- QR-03.7 Forgetting stale/missing observations commits before snapshot publication. Publication failure is a visible nonfatal warning and must not retry or reinterpret the committed database cleanup as failed.
- QR-03.9 A persisted non-`ALL` startup scope must not display unfiltered catalog rows while filepath membership is unavailable. Snapshot loading remains off the WPF dispatcher, its status is non-modal, and ordinary navigation remains usable.
- QR-03.10 Scoped Folder Tree projection must not leak active rows from another storage role merely because the same catalog disc participates in the selected data set. `ALL` remains the only mode that projects every physical role together.

## QR-04 — Explicit filesystem and process actions fail safely

- QR-04.1 Automated file-manager, default-music-player, folder-transformation, and managed-notes tests must use fakes or disposable temporary roots and must never access the live audio roots.
- QR-04.2 Managed-notes inspection must stream existing content for marker/hash evidence rather than buffering an unbounded file, and writes must use same-directory staging plus immediate evidence revalidation.
- QR-04.3 File-manager reveal must shell-open only the validated target folder and use no process arguments; a physical-file target resolves to its containing folder. Default-player invocation must use the Windows shell-open action for exact physical paths shorter than 260 characters. At 260 characters or more it must resolve the current association executable without persisting or changing it, then directly launch that executable with the untouched physical path as exactly one structured argument. Shell-open succeeds when Windows accepts the request without throwing, even if it reuses an existing application and returns no new process wrapper; direct executable launch retains its stricter non-null process requirement and reports association or process-start failure truthfully.
- QR-04.4 Only the once-per-startup scan, explicit refresh, or later explicitly approved transformation commands may access the audio filesystem. Backup import must never access or mutate it.
- QR-04.5 Filesystem and migration integration tests must use disposable roots/databases and must not write to the live `F:` audio library.

## QR-05 — Folder transformation planning fails closed

- QR-05.1 Transformation policy is pure Application logic; Windows enumeration is an Infrastructure inspection adapter, and the WPF preview contains no execution responsibility.
- QR-05.2 Planning must reject ambiguity, collisions, reparse points, boundary escape, changed FLAC inventory, nested selections, invalid components, and over-limit paths rather than guessing or partially approving them.
- QR-05.3 Preview entries carry a stable identity and complete inventory fingerprint so the journaled executor can revalidate the exact ready state before mutation.
- QR-05.4 Automated planning and preview tests use synthetic state or disposable temporary directories and must never rename or write beneath the configured live audio roots.

## QR-06 — Folder transformation execution remains recoverable and truthful

- QR-06.1 Application policy owns preflight, deterministic ordering, fail-fast state transitions, verification, recovery, and reverse eligibility. Infrastructure owns only Windows mutation and journal/location persistence; Presentation never calls `Directory.Move`.
- QR-06.2 The operation journal is durable before the first mutation, and SQL location reconciliation occurs transactionally only after verified target state.
- QR-06.3 Recovery must not guess, start pending work, or replay a rename. Ambiguous, missing, changed, or dual source/target state is recorded as failure for manual attention.
- QR-06.4 Disposable-filesystem coverage must include success, stale preview, target collision, open-handle failure, partial fail-fast execution, interruption, retry, recovery without replay, and reverse. SQL integration coverage must use an isolated temporary database.

## QR-07 — Button actions remain discoverable and keyboard-safe

- QR-07.1 Every WPF button must expose a concise tooltip that explains its action. A tooltip may name a keyboard shortcut only when that window actually implements the shortcut, and disabled buttons must still expose their tooltip.
- QR-07.2 Main-window disc-action shortcuts must remain contextual and must not intercept ordinary text-entry behavior such as `Ctrl+V` paste. Folder Tree and catalog actions must share `Ctrl+P`/`Ctrl+O` only with the semantics documented for the active surface.
- QR-07.3 Disc-scoped catalog command availability, scope filtering, storage-role ordering, and filename-candidate resolution must use the shared last-known SQL snapshot without probing the filesystem. Candidate scoring must remain deterministic, confidence-gated, and bounded by retained files for the selected disc in the active scope: one role for `PRIME`/`NEW`/`2nd SORT`, all retained roles for `ALL`. Exact-path validation remains inside the explicit external action.
- QR-07.4 Media-key capture must remain main-window scoped and non-greedy: an input is handled only after contextual playback executes. A handled native `WM_APPCOMMAND` must return `TRUE` so Windows does not forward it to another media application. Native capture applies in both modes; standard mode may additionally accept the WPF key event, while alternate mode is native-only.
