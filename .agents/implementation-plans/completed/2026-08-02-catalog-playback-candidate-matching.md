# Catalog Playback Candidate Matching

**Status:** Completed  
**Created:** 2026-08-02  
**Last updated:** 2026-08-03  
**Owner/context:** Ruben / improve ordinary catalog `Play disc` and `List files` targeting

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
- Skills: `implementation-plan`, then `plan-runner`, `code-review`, `architecture-review`,
  `ui-review`, and `documentation-refresh`

## Baseline

The owner has accepted the current 2.4.0 application and declared all older outstanding acceptance
actions closed. This feature begins from that accepted behavior. The older data-scope plan still
appears under `active/` in repository context and should be archived during the documentation stage;
its completed behavior must not be reopened or changed by this feature.

## Goal

When an ordinary MusicLibrary catalog row is selected, choose the earliest physical FLAC belonging
to the strongest credible filename match for that selected catalog entry. Compare the selected
entry's composer, track title, and opus against the already-loaded physical filenames in the
resolved disc occurrence or occurrences. If no candidate reaches a conservative confidence gate,
retain the current fallback: use the first eligible physical file in established physical order.

`Play disc` should hand that chosen file to Windows. `List files` should navigate to and select the
same chosen file so both commands remain coherent.

## Non-Goals

- Do not create, persist, or expose a catalog-track-to-physical-file relationship.
- Do not add `TrackId` to `AudioFileLocations` or change the database schema.
- Do not use the catalog `TrackIndex` or a filename's leading physical track number as an identity
  relationship.
- Do not scan, probe, tag-read, open, rename, or otherwise touch the audio filesystem while
  resolving a command target.
- Do not change scoped storage-role restrictions, deterministic `ALL` role ordering, folder
  eligibility, long-path player launching, or Windows default-player behavior.
- Do not infer that the external player queues later movements or the remainder of a disc.
- Do not introduce a translation dictionary, metadata/tag reader, machine-learning model, or new
  production dependency in the first implementation.
- Do not change Folder Tree's explicit exact-file `Play` behavior.

## Representative Owner Examples

The matcher must be characterized against the supplied real catalog rows and filenames:

1. Disc 1808, Händel:
   - `Concerto Grosso in D major "Fireworks music"` should prefer physical track 06,
     `Feuerwerksmusik ... Ouverture`, when conservative approximate text evidence supports it.
   - `Concerto Grosso no. 7 in B flat major`, opus `6.7`, should prefer physical track 01,
     `Concerto grosso op. 6 no. 7 ...`.
   - `Sinfonia in E minor (from "Messiah")` should prefer physical track 18,
     `Sinfonia e-Moll in E minor (aus Messias)`.
2. Disc 1801, Bach Brandenburg Concertos nos. 1, 2, and 3 should prefer physical tracks 01, 05,
   and 08 respectively. Later movements of the same work must tie behind that work's first file.
3. Disc 1663, Westhoff Violin Suites should prefer tracks 01, 07, 11, 15, 19, 23, and 27 for the
   unnumbered A-major suite and suites nos. 1 through 6.
4. Beethoven Piano Concerto no. 1 in C major, opus 15, should prefer physical track 01 even though
   the filename rearranges and expands the catalog wording.
5. Disc 1541 compilation rows should use composer plus title, with structured opus evidence where
   present, to select the corresponding first physical file. Examples include Albinoni track 01,
   Mozart track 02, Chopin track 03, Elgar opus 36 track 06, Bach track 08, and Tchaikovsky opus 71a
   track 09.

These examples are acceptance fixtures, not permission to hard-code disc IDs, composers, titles,
translations, or filenames.

## Current State

- `CatalogDiscAudioTargetResolver` in Presentation selects eligible disc occurrences by the current
  data scope and established root preference.
- It orders files by `PhysicalTrackIndex` and relative path and always returns the first file from
  the first eligible occurrence.
- `MainWindowViewModel` uses that same target for `Play disc` and `List files`; `Open folder` has a
  separate folder-only target.
- `AudioLocationSnapshotState` already contains catalog tracks and physical filenames. Its
  `AudioCatalogTrack` projection includes composer and title but not opus.
- Current documentation explicitly says no filename-similarity relationship exists and that the
  first eligible file is used. This feature intentionally changes only command-time candidate
  selection while retaining the no-relationship persistence invariant.

## Desired End State

1. `PRIME`, `NEW`, and `2nd SORT` restrict playable candidates to active files in the selected
   `MUSIC`, `INCOMING`, or `LESS GOOD` role; `ALL` supplies every retained role.
2. Every physical FLAC for the selected disc in that active scope is considered, including later
   split or repeated folder occurrences. In `ALL`, role priority breaks equal scores and determines
   the no-match first-file fallback only.
3. A pure Application matcher ranks filenames against canonical composer, title, and opus data for
   the selected internal `TrackId`.
4. An explicit conflicting work number or opus lowers or rejects an otherwise superficially similar
   candidate.
5. The earliest physical file wins among equally strong candidates, making a multi-movement work
   start at its first movement.
6. If no credible candidate exists, the existing first-file result is returned unchanged.
7. `Play disc` and `List files` use the same selected candidate; `Open folder` remains folder-scoped.
8. Matching performs no I/O and does not mutate or persist any data.
9. User-facing text describes a best matching file with a first-file fallback without claiming a
   verified catalog/physical mapping.

## Behavior-Preserving Boundary

- Preserve the no-cross-role restriction for `PRIME`, `NEW`, and `2nd SORT`.
- Preserve `ALL` deterministic role order (`MUSIC`, then `LESS GOOD`, then `INCOMING`) for equal
  matches and fallback, while intentionally allowing a stronger match in any retained role to win.
- Preserve path/status eligibility and deterministic folder/file ordering.
- Preserve command availability: one eligible selected catalog row and a retained playable file.
- Preserve exact-file Folder Tree playback, external-player invocation, long-path handling, media
  key routing, remembered double-click action, and exception/status handling.
- Preserve the shared SQL snapshot as the only source used during target selection.
- Preserve all database, backup, import, migration, and physical-inventory shapes except for adding
  non-persisted opus data to the in-memory snapshot catalog-track projection if required.

## Intentional Behavior Changes

- Ordinary catalog playback may start at a later physical file when it is the strongest credible
  match for the selected catalog entry.
- `List files` selects that same candidate instead of always selecting the disc's first file.
- Best-effort filename similarity becomes permitted for transient command targeting only. It does
  not establish, store, display, export, or imply a catalog-track/file relationship.
- Tooltips, user guidance, business rules, and UI behavior requirements will describe the new
  candidate-plus-fallback contract.

## Matching Policy Constraints

- Compare only the final filename stem; do not use parent folders as hidden matching evidence.
- Remove the leading physical track-number prefix before comparison so it cannot be confused with
  catalog work number or `TrackIndex`.
- Compare case- and diacritic-insensitively and treat punctuation/whitespace as separators.
- Normalize common structured forms such as `op. 15`, opus `15`, and catalog opus `6.7` versus
  filename `op. 6 no. 7`.
- For numeric or Roman catalogue values, allow whitespace between a scheme and its first value but
  treat whitespace after that value as the end of the identity. Only an attached suffix, a directly
  attached punctuation separator, or an explicit subnumber label may extend it. Parse `no`/`nr`/
  `number` labels case-insensitively, singular or plural, with optional periods; treat a plural
  labeled numeric range as inclusive without relaxing unlabeled whitespace termination. For the
  default opus scheme, allow the scheme word to be omitted only when such a label is present.
- Treat explicit work numbers, keys, and opus components as high-value evidence and explicit
  disagreement as negative evidence.
- Treat generic musical words such as `music`, `concerto`, `suite`, `major`, `minor`, `orchestra`,
  and movement labels as weak evidence when they occur alone.
- Permit conservative approximate comparison for meaningful words and compact phrases, including
  close cognate/spelling forms such as `Fireworks music` and `Feuerwerksmusik`; do not let a weak
  fuzzy score override a conflicting structured number.
- Composer evidence should accept normal and surname-first catalog formatting. A matching surname
  can strengthen title evidence but should not select among several works by that composer alone.
- Do not require composer text because many representative same-composer discs omit it from every
  filename.
- Preserve deterministic ordering. Equal match quality resolves by current physical file order and
  then current folder order.
- Keep the confidence threshold and scoring evidence testable and named; avoid unexplained magic
  numbers embedded in the Presentation resolver.

## Affected Areas

- `Application/Filesystem/AudioFilesystemModels.cs`
- new pure matcher under `Application/Services/` or `Application/Filesystem/`
- `Infrastructure/Persistence/AudioFileLocationRepository.cs`
- `Presentation/Services/CatalogDiscAudioTargetResolver.cs`
- `Presentation/ViewModels/MainWindowViewModel.cs`
- `MainWindow.xaml` tooltips
- focused matcher, resolver, ViewModel, XAML, and regression tests under `MusicLibrary.Tests/`
- `README.md`, `docs/USER_GUIDE.md`, `docs/PROJECT_GUIDE.md`, `docs/business-rules.md`,
  `docs/ui-behaviour.md`, `docs/quality-requirements.md`, and durable `.agents/context/` files

No database schema, migration, installer setting, backup version, or persisted UI key is expected.

## Stage 1 — Characterize And Implement Pure Candidate Matching

**Type:** Application implementation + focused unit tests  
**Status:** Completed  
**Goal:** Introduce deterministic, I/O-free matching policy independent of Presentation and Windows.

### Steps

1. Extend the in-memory `AudioCatalogTrack` snapshot projection with opus while preserving existing
   constructor compatibility where practical; populate it in Infrastructure's snapshot query.
2. Add a small Application-owned request/result model and pure candidate matcher.
3. Implement filename normalization, structured opus/work-number recognition, meaningful token
   evidence, conservative approximate evidence, contradiction handling, confidence gating, and
   stable tie-breaking.
4. Keep score/evidence internals available to tests or diagnostics without surfacing a numeric
   confidence claim in the UI.
5. Add table-driven tests for every owner example plus:
   - no credible match uses the supplied fallback;
   - title-only matching when composer is absent from filenames;
   - composer-plus-title compilation matching;
   - case and diacritic differences;
   - punctuation, hyphen, quote, and spacing variants;
   - `op.15`, `Op 36`, `71a`, and `6.7`/`op. 6 no. 7`;
   - conflicting `no. 1` versus `no. 2` and conflicting opus;
   - several movements tying to the earliest physical file;
   - physical leading numbers never matching catalog `TrackIndex`;
   - generic-word-only evidence failing the confidence gate.

### Verification

- Run only the new matcher test class.
- Run existing Application filesystem/model tests affected by `AudioCatalogTrack`.

### Rollback

Remove the isolated matcher and optional snapshot field; runtime behavior remains unchanged.

### Stop/review criteria

- Stop if the representative examples require hard-coded catalog values or a translation table.
- Stop if a credible threshold cannot distinguish explicit number conflicts from generic overlap.

**Documentation impact:** none until runtime integration.  
**Automatic continuation:** Yes, after focused tests pass.

### Stage result

- Added `AudioCatalogTrack.Opus` to the in-memory snapshot model and populated it from the existing
  track query; no schema or migration changed.
- Added pure Application `CatalogAudioFileCandidateMatcher` policy with filename-prefix stripping,
  case/diacritic folding, structured work/opus/key evidence, conservative contextual compound
  matching, explicit work/opus conflict rejection, confidence gating, and stable tie behavior.
- Added 27 focused tests covering all supplied Händel, Brandenburg, Westhoff, Beethoven, and
  compilation examples plus conflicts, fallback/no-match evidence, leading-number isolation,
  diacritics, and tie ordering.
- Initial verification exposed two bounded calibration issues: movement `1` after `op.15` was
  initially parsed as an unlabeled opus component, and `Fireworks music`/`Feuerwerksmusik` needed
  contextual compound evidence. Both were corrected without lowering the ordinary token gate.
- Verification passed:
  - matcher tests: 27/27;
  - matcher plus existing folder-transformation model coverage: 37/37.
- Deviations: none. No runtime command behavior changed in this stage.
- User action: No blocking user action.
- Next stage: integrate the matcher with scope- and preference-preserving target resolution.

## Stage 2 — Integrate Matching With Target Resolution

**Type:** Presentation integration + resolver tests  
**Status:** Completed  
**Goal:** Use the pure matcher within the user's active scope without changing scoped role
restrictions, eligibility, or deterministic fallback.

### Steps

1. Pass the selected internal `TrackId` into playable target resolution.
2. Resolve the matching canonical `AudioCatalogTrack` from the shared snapshot.
3. For scoped modes, gather eligible files only in the selected active role. For `ALL`, gather
   eligible files across every retained role and preserve role priority in candidate order.
4. Ask the Application matcher for a credible candidate; otherwise return the current first-file
   fallback.
5. Rename internal target properties that say `FirstFile` if they now represent the chosen file,
   avoiding stale semantics.
6. Leave `ResolveFolder` unchanged unless a chosen playback file necessarily identifies the folder
   returned by the playable target.
7. Add resolver tests for scope boundaries, stronger `ALL` matches across roles, role-priority ties,
   split occurrences, no-match fallback, and deterministic ties.

### Behavior that must remain unchanged

- A scoped command never falls back to another role.
- In `ALL`, role priority cannot outrank a stronger filename match; it applies to equal matches and
  the no-match fallback only.
- Missing, stale, unknown, or otherwise ineligible files cannot become candidates.

### Verification

- Run `CatalogDiscAudioTargetResolverTests` and the new matcher tests.

### Rollback

Call the existing first-file ordering path and retain the pure matcher unused or remove it.

### Stop/review criteria

- Stop if integration requires repository queries, filesystem access, or view-dependent composer
  reconstruction from `LibraryViewRow.Category`/`Subcategory`.

**Documentation impact:** deferred to Stage 4.  
**Automatic continuation:** Yes, after focused tests pass.

### Stage result

- Extended playable target resolution with the selected internal `TrackId` while retaining the
  existing overload as a first-file fallback path.
- The resolver now fixes the selected scoped role before matching, while `ALL` considers every
  retained role. It considers all eligible split/repeated occurrences in that active scope and
  returns the matched file's actual folder. Role priority orders equal `ALL` matches and fallback.
- Renamed target properties from stale `FirstFile` wording to `SelectedFile` wording.
- Added resolver coverage for later split-folder matches, no-match fallback, scoped no-cross-role
  behavior, role-priority ties, and a strong lower-role `ALL` match outranking a preferred-role
  fallback.
- Verification passed: matcher and resolver coverage 36/36.
- A test fixture initially used non-verbatim Windows paths and failed compilation; only the fixture
  escaping was corrected.
- Deviations: none. Main-window runtime selection still uses the compatibility overload until
  Stage 3 passes stable selected-track identity.
- User action: No blocking user action.
- Next stage: wire all ordinary playback routes and `List files` to the same selected candidate.

## Stage 3 — Preserve Command Coherence And UI Truthfulness

**Type:** Presentation/WPF behavior + tests  
**Status:** Completed  
**Goal:** Make every ordinary playback route and `List files` use the same candidate.

### Steps

1. Update `MainWindowViewModel` to resolve from the selected row's stable track identity.
2. Ensure button, `Ctrl+P`, media key, and configured ordinary-row double-click continue through the
   same `PlayDiscCommand` and therefore the same chosen file.
3. Ensure `List files` selects and positions the exact same chosen file, including a later split
   occurrence.
4. Update `Play disc` and `List files` tooltips to describe best-match selection and first-file
   fallback without claiming certainty.
5. Update existing ViewModel/XAML tests and add a scenario proving playback and Folder Tree
   navigation agree on the candidate path.

### Verification

- Run focused main-window command, resolver, Folder Tree selection, media/double-click routing, and
  WPF mechanics contract tests.
- No live player, file manager, or audio root may be accessed by automated tests.

### Rollback

Restore first-file target wording and selection while leaving unrelated command routing intact.

### Stop/review criteria

- Stop if `List files` cannot preserve its event-driven exact positioning contract for a candidate
  in a later occurrence.

**Documentation impact:** tooltips and accessibility-facing text change.  
**Automatic continuation:** Yes, after focused tests pass.

### Stage result

- `MainWindowViewModel` now passes the selected row's stable internal `TrackId` into playable target
  resolution. Button, `Ctrl+P`, media-key, and configured double-click behavior still share the one
  existing `PlayDiscCommand`.
- `Play disc` and `List files` now consume the same selected candidate path and folder occurrence.
- Updated both tooltips to describe best-match selection plus the first-file confidence fallback.
- Updated the main command scenario so Brandenburg no. 2 opens and lists physical track 05 rather
  than the first file for Brandenburg no. 1.
- Added XAML contract assertions for truthful best-match/fallback wording.
- Verification passed: matcher, resolver, browser/ViewModel command, interaction-settings, Folder
  Tree selection, and WPF mechanics coverage 155/155.
- Deviations: none.
- User action: No blocking user action.
- Next stage: run code, architecture, and UI review, then refresh durable documentation.

## Stage 4 — Review And Documentation Refresh

**Type:** Review + documentation  
**Status:** Completed  
**Goal:** Confirm layer ownership and replace the superseded no-similarity/first-file rules.

### Steps

1. Use `code-review` for scoring edge cases, false-positive safeguards, deterministic fallback,
   scope/preference preservation, and performance.
2. Use `architecture-review` because matching policy crosses Application snapshot data,
   Infrastructure projection, and Presentation target resolution.
3. Use `ui-review` for truthful wording and coherent Play/List behavior; no layout redesign is
   expected.
4. Apply accepted findings and rerun affected focused tests.
5. Use `documentation-refresh` to update stable rules, user guidance, architecture/current status,
   and the accepted 2.4.0 baseline. Archive the fully accepted older data-scope plan and remove
   stale outstanding-action/version statements without rewriting design history.

### Required documentation rule change

Replace the absolute prohibition in BR-14.3/related text with this boundary: physical inventory
remains disc-owned and filename numbers never become catalog identities, but ordinary catalog
commands may perform transient best-effort composer/title/opus matching to choose a starting-file
candidate. The result is neither stored nor described as a verified relationship.

### Verification

- Run `git diff --check`.
- Search for stale `first eligible FLAC`, `first physical file`, and absolute filename-similarity
  prohibitions; retain historical text only where explicitly labeled as superseded history.

### Rollback

Revert documentation with the runtime stage if the behavior is rolled back.

**Automatic continuation:** Yes, after reviews have no unresolved High/Critical findings.

### Stage result

- Code review found one conservative false-negative: a catalog opus such as `66` must remain
  compatible with a more-specific filename `Op 66 No.4`, while an explicitly different secondary
  number must still conflict. The matcher and two regression tests now distinguish those cases.
- Architecture review found no dependency or ownership drift. Matching is pure Application policy;
  Infrastructure only projects existing opus data into the immutable snapshot; Presentation owns
  scope/role target selection and WPF routing. There is no schema, migration, filesystem I/O, or
  persisted match.
- UI review found one wording improvement. Tooltips now say `best filename match` rather than
  implying a verified physical match, and both actions state the first-file fallback.
- Added a 500-file regression proving a credible late candidate is found while work remains bounded
  to one disc and the already-selected role tier.
- Documentation now records the candidate-plus-fallback contract in the README, user/project
  guides, business/UI/quality requirements, architecture, decisions, progress, handoff, and UI
  mechanics standard.
- The owner declared all prior outstanding actions closed. The former data-scope plan is marked
  completed and archived; stale active-gate and current-version wording is clarified without
  rewriting historical verification entries.
- Focused post-review verification passed 155/155. `git diff --check` reports no whitespace errors;
  only the repository's normal LF-to-CRLF warnings appear.
- Unresolved review findings: none.
- Deviations: none.
- User action: No blocking user action.
- Next stage: required build and complete non-UI verification, then owner production acceptance.

## Stage 5 — Full Verification And Owner Acceptance

**Type:** Verification + mandatory manual acceptance  
**Status:** Completed — automated verification and owner acceptance passed  
**Goal:** Prove safe fallback, representative accuracy, and no regression to playback boundaries.

### Automated verification

1. Run the required solution build:

   ```powershell
   dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false
   ```

2. Run the complete non-UI suite:

   ```powershell
   dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false
   ```

3. Warn the owner and wait for a desktop-free window before any Phase 2 WPF or Phase 3 run. Phase 2
   is warranted only if WPF behavior changed beyond tooltip/contract text; Phase 3 is warranted only
   if representative target resolution shows a measurable command-availability regression.
4. Inspect and stop only build/test processes clearly created by the verification run.

### Automated verification result

- Required solution build passed with 0 warnings and 0 errors.
- Complete non-UI suite passed 647/647 after all owner-reported acceptance corrections.
- Phase 2 WPF automation was not run because no WPF layout, focus, routing, or positioning mechanics
  changed; tooltip wording and existing mechanics contracts are covered by the non-UI suite.
- Phase 3 performance automation was not run because resolution remains an in-memory one-disc,
  active-scope operation and the focused 500-file late-candidate regression passes.
- Process audit found no remaining `dotnet`, `MusicLibrary`, or `VBCSCompiler` process.
- Owner production-library acceptance passed on 2026-08-03, including the final Haydn multi-role
  correction. The plan is complete.

### Owner-acceptance correction: bare numbered-work filenames

- The production Beethoven collection showed catalog `Sonata no. 20 in G major`, opus `49.2`,
  incorrectly choosing physical `Sonata 15`. The files are nested, but the exact failure was in the
  filename evidence: `Sonata 15` and `Sonata 20` use bare numbers, while the matcher recognized only
  labeled `no.`/`nr.`/`number` forms. `Sonata 15` then gained a weak generic `in` score that the
  correct filename lacked because its key exists only in the folder name.
- Added two reproducing tests before the correction. In isolated output they failed exactly as
  observed: the three-candidate example selected index 0 instead of index 1, and the conflicting
  Sonata 15 candidate incorrectly returned score 46 instead of no match.
- The catalog's labeled work number now also records its immediately preceding normalized work-type
  anchor. Candidate filenames may supply a bare number only immediately after that same anchor, so
  `Sonata 20` matches `Sonata no. 20` and `Sonata 15` conflicts. Arbitrary numeric tokens and
  `mov.1` remain unrelated. Parent-folder text remains excluded because the filename already carries
  sufficient structured evidence and expanding the evidence surface is unnecessary risk.
- Matcher coverage passes 32/32; the focused matcher/resolver/main-window/mechanics set passes
  157/157. Code review found no unresolved finding.
- Because the owner's running MusicLibrary locked normal Debug output, verification used isolated
  output and did not stop the application. The application-safe isolated build passes with 0
  warnings/errors. A first full isolated test run under `C:\Tmp` passed 606 product tests but 12
  source-inspection tests could not walk from that external assembly path back to the repository.
  Re-running from an isolated repository child preserved that test-harness assumption and passed
  the complete non-UI suite 618/618.
- Documentation now explicitly distinguishes catalog-anchored bare work numbers from arbitrary and
  movement numbers.
- User action: No blocking user action; repeat the Sonata 20 production check below.

The next production check exposed catalog `Sonata no. 7`, opus `10.3`, falling back to Sonata 1
because filename `Sonata No. 07` compared as textual work number `07` against catalog `7` and was
rejected. The owner also confirmed a collection-wide filename invariant: when a physical track
number is present it is the initial digit run, but no specific ` - ` delimiter follows it.

- Added failing fixtures for the exact Barenboim Sonata 1/7 filenames, zero-padded labeled and bare
  work numbers, plus initial physical prefixes followed by whitespace, `.`, `_`, or text directly.
- Structured work and opus number components now discard insignificant leading zeroes while
  preserving letter suffixes. Thus `07`/`007` equals `7`, while values such as `71a` remain distinct.
- Physical-prefix removal consumes the verified initial digit run and every following
  non-alphanumeric character until descriptive text begins. It does not depend on punctuation and
  also handles `07Beethoven...`; the prefix still must equal the supplied `PhysicalTrackIndex`.
- Parent folders remain excluded and no catalog `TrackIndex` relationship is introduced.
- Matcher verification passes 38/38; focused integration verification passes 163/163; the
  app-safe isolated build has 0 warnings/errors; complete non-UI verification passes 624/624.
- Code review found no unresolved issue. The isolated output was used so the owner's running
  application did not need to be stopped.
- User action: No blocking user action; repeat both Sonata 7 and Sonata 20 production checks below.

The next production check exposed Friedrich Gulda's catalog `Sonata no. 5 in C minor`, opus `10.1`,
falling back to the disc's Piano Concerto. The correct filename uses German compound
`Klaviersonate`, labeled `Nr. 5`, key `c-moll`, and dotted `op. 10.1`.

- Reproduction showed three independent conservative boundaries combining into no credible match:
  whole-token `sonata`/`klaviersonate` similarity was below threshold; punctuation-free opus tokens
  intentionally did not interpret a second number after `op` because it might be a movement; and
  the single `c` after `Nr. 5` was initially treated as a work-number suffix rather than the key.
- Dotted opus parsing now retains the original filename punctuation and accepts `op.10.1`, while a
  dedicated negative test proves `op.15 - 1. Allegro` is not opus 15.1.
- A close meaningful-title suffix inside a longer compound token contributes only when at least two
  structured work-number/opus/key signals also match. This admits `sonata`/`Klaviersonate` with all
  three Gulda signals without allowing broad substring evidence by itself.
- Work-number suffix handling now recognizes `A`–`H` followed by `major`/`minor`/`dur`/`moll` as a
  musical key, so `Nr. 5 c-moll` remains work number 5 plus key C minor.
- Matcher verification passes 41/41; focused integration verification passes 166/166; the isolated
  build has 0 warnings/errors; complete non-UI verification passes 627/627. Code review found no
  unresolved issue.
- User action: No blocking user action; repeat the Gulda Sonata 5 check below.

The next production check exposed Maurizio Pollini's Schubert `Sonata in A major`, catalogue
`D 959`, selecting movement II rather than movement I. The filename writes the Roman movement
directly after the catalogue number: `D 959 I. Allegro`.

- Reproduction proved normalized-token parsing treated the separated single-letter `I` as an
  attached catalogue-number suffix (`D 959i`), conflicting with the selected `D 959`. Multi-letter
  `II` was not treated as a suffix, so movement II remained eligible and won.
- Candidate catalogue-number parsing now retains source punctuation and adjacency for every scheme.
  An actually attached suffix such as `D 959a` remains significant, while whitespace-separated
  Roman movement markers remain movement text. Existing dotted opus and labeled-subnumber behavior
  is preserved.
- The owner clarified the collection-wide rule: whitespace may separate a scheme from its first
  numeric or Roman value (`D 959`, `Hob. XV`), but whitespace after that value completes the
  identity. A directly attached `.`, `,`, `_`, `-`, `/`, or `:` separator may introduce another
  component; an explicit `no.`/`nr.` label remains supported for examples such as `op. 6 no. 7`.
- Added the exact four-file Pollini fixture, negative `D 959a`/`D 959b` suffix coverage, direct
  punctuation variants, a whitespace-termination negative, and `Hob. XV - I.` Roman coverage.
- Matcher verification passes 47/47; focused integration verification passes 172/172; the isolated
  build has 0 warnings/errors; complete non-UI verification passes 633/633. Code review found no
  unresolved issue.
- User action: No blocking user action; repeat the Pollini Schubert D 959 check below.

The owner then clarified that explicit subnumber labels must remain flexible even though unlabeled
whitespace ends an identity: `Op. 6 no. 7`, `6 nr 7`, and plural ranges such as `6 nos 7-9` are
valid regardless of case and with or without label punctuation.

- `op`/`opus`, singular/plural `no`/`nr`/`number`, and their optional periods are parsed
  case-insensitively. For default opus numbering, the explicit subnumber label also permits the
  scheme word to be omitted (`6 nr. 7`); bare `6 7` remains unrelated.
- A plural labeled numeric range is inclusive evidence: `Op 6 Nos 7-9` matches catalog 6.7, 6.8,
  and 6.9, while 6.10 is an explicit conflict. This range rule does not relax unlabeled whitespace
  termination.
- Added mixed-case, punctuation-free, singular-label, plural-label, in-range, and out-of-range
  regression fixtures.
- Matcher verification passes 57/57; focused integration verification passes 182/182; the required
  solution build has 0 warnings/errors; complete non-UI verification passes 643/643. Review found
  no unresolved issue.

### Final User Test Instructions

**Prerequisites/setup**

- Use the normal production catalog and current SQL filepath snapshot after startup scanning has
  completed.
- Ensure Windows has the intended default `.flac` player.
- Keep the representative discs 1808, 1801, 1663, 1541, and the Beethoven example available.

**Actions and expected success**

1. Select each catalog entry represented in the supplied screenshots and invoke `Play disc`.
2. Confirm the player opens the first movement/file of the matching work, not merely physical track
   01 of the disc.
3. Invoke `List files` for the same row and confirm it selects the exact file that `Play disc` used.
4. Confirm Brandenburg nos. 1, 2, and 3 begin at 01, 05, and 08.
5. Confirm Westhoff suites begin at 01, 07, 11, 15, 19, 23, and 27.
6. Confirm compilation entries distinguish works using composer plus title and opus where present.
7. Select Stephen Kovacevich's Beethoven `Sonata no. 20 in G major`, opus `49.2`, and confirm
   `Play disc` opens `072 - Beethoven - Sonata 20 mov.1...`, not Sonata 15; confirm `List files`
   selects that same file.
8. Select Daniel Barenboim's Beethoven `Sonata no. 7 in D major`, opus `10.3`, and confirm
   `Play disc` opens `07 - Beethoven - Sonata No. 07...`, not Sonata 1; confirm `List files`
   selects that same file.
9. Select Friedrich Gulda's Beethoven `Sonata no. 5 in C minor`, opus `10.1`, and confirm
   `Play disc` opens `05 - Klaviersonate Nr. 5 c-moll op. 10.1...`, not the Piano Concerto;
   confirm `List files` selects that same file.
10. Select Maurizio Pollini's Schubert `Sonata in A major`, catalogue `D 959`, and confirm
   `Play disc` opens `05 - Schubert - Piano Sonata No. 20 in A major, D 959 I. Allegro.flac`, not
   track 06/movement II; confirm `List files` selects that same file.
11. Test one deliberately unmatchable catalog entry and confirm it still starts at the existing
   first-file fallback.
12. In `ALL`, select Haydn `Piano Trio no. 7 in D major`, catalogue `Hob. XV 7`, on disc 1581.
    Confirm `Play disc` opens CD-RIP `disc 5 - Trio 7, 8, 9, 11` track 01, not MUSIC disc 3 track
    40; confirm `List files` selects that same CD-RIP file.
13. Test a multi-role disc in scoped modes and `ALL`; confirm scoped modes never cross roles, while
    `ALL` may choose a stronger match in another retained role. Confirm role priority breaks only
    equal matches and determines the no-match fallback.
14. Exercise the button, `Ctrl+P`, media key, and ordinary double-click configured as `Play disc`;
   each route should choose the same candidate.

**Expected failure/safety result**

- A weak or ambiguous filename resemblance must not select a later arbitrary file; it must use the
  first-file fallback.
- A candidate with a conflicting work number or opus must not outrank the correct work.
- No command selection writes a mapping, changes SQL, scans the filesystem, or mutates files.
- Folder Tree `Play` continues to play the exact explicitly selected FLAC.

**Where to inspect**

- The file opened by the Windows player, the file selected by `List files`, the main-window status,
  and the active data-scope/root context.

**Cleanup/reset**

- No data or filesystem cleanup is required; close the external player when testing is complete.

Post-completion user test: mandatory.

## Risks And Mitigations

- **False positive starts at the wrong work:** require named evidence thresholds, reject structured
  conflicts, down-weight generic musical words, and retain first-file fallback.
- **Overfitting to screenshots:** use the examples as fixtures while keeping the algorithm generic
  and adding adversarial/negative cases.
- **Accidental catalog/file relationship drift:** keep matching pure, transient, unpersisted, and
  explicitly described as candidate selection only.
- **Scope or role regression:** restrict scoped modes before ranking; in `ALL`, rank every retained
  role while preserving role order for equal scores and fallback. Retain dedicated resolver tests.
- **Split-disc miss:** compare all eligible occurrences inside the active scope, then return the
  winning candidate's actual folder.
- **Movement chosen instead of work start:** use current physical ordering as the final tie-breaker.
- **Leading file number contaminates work-number matching:** strip it before comparison and never
  compare it to `TrackIndex`.
- **Performance in command `CanExecute`:** keep matching in memory, bound it to files for one disc
  in the selected scope, avoid regex backtracking and external dependencies, and add a
  representative large-disc regression case.
- **Stale UI wording:** rename internal `FirstFile` semantics and update tooltips/docs/tests in the
  same plan.

## Decisions And Assumptions

### Resolved from the request and current contracts

- First-file behavior remains the fallback.
- Composer, track title, and opus are the matching inputs.
- Matching chooses a reasonable candidate rather than asserting certainty.
- No persistent catalog-track/file mapping is created.
- `List files` uses the same candidate as `Play disc`, preserving the current coherence contract.
- Scoped role restriction remains stronger than filename match quality; in `ALL`, role priority is
  only the equal-score tie-breaker and no-match fallback order.
- Equal candidates use current physical order, so the first movement wins.
- Translation/cognate matching may be attempted conservatively, but a weak result must fall back.

### Open implementation calibration

The exact confidence thresholds and generic-word vocabulary should be established through the
owner examples plus negative fixtures during Stage 1. They are internal matching-policy details,
not persisted configuration. If the examples cannot be satisfied without unsafe false positives,
pause with the failing fixture evidence and request owner direction rather than lowering the gate
silently.

## Completion Criteria

- Every stage is complete with focused and full verification passing.
- Representative owner examples choose the expected starting files or an explicitly reviewed safe
  fallback.
- `Play disc` and `List files` agree on the exact chosen file.
- Weak/ambiguous cases deterministically retain first-file fallback.
- Scoped role restrictions, deterministic `ALL` ordering, exact Folder Tree playback, long-path
  launch, and external process safety remain intact; `ALL` intentionally considers every role.
- No database schema, backup format, persisted mapping, or filesystem mutation is introduced.
- Documentation truthfully distinguishes a transient candidate from a verified relationship.
- Mandatory owner acceptance passes.

## Completion Log

- 2026-08-02: Proposed from owner screenshots and matching catalog rows. No source code changed.
- 2026-08-02: Implemented and reviewed candidate matching; required build passes with 0 warnings and
  0 errors, focused verification passes 155/155, and the complete non-UI suite passes 616/616.
  Owner production-library acceptance remains open.
- 2026-08-02: Owner acceptance exposed bare `Sonata 15`/`Sonata 20` numbers. Added a catalog-anchored
  bare work-number correction and reproducing tests. Focused verification passes 157/157, isolated
  build is clean, and complete non-UI verification passes 618/618. Owner retest remains open.
- 2026-08-02: Owner acceptance exposed zero-padded `Sonata No. 07` and confirmed that the optional
  physical track digit run is always first but has no guaranteed delimiter. Numeric components now
  ignore leading zeroes; verified physical prefixes consume arbitrary following non-alphanumeric
  separators. Focused verification passes 163/163, isolated build is clean, and complete non-UI
  verification passes 624/624. Owner retest remains open.
- 2026-08-02: Owner acceptance exposed Gulda `Klaviersonate Nr. 5 c-moll op.10.1`. Added
  punctuation-aware dotted opus parsing, a two-structured-anchor gate for approximate compound-title
  suffixes, and key-aware work-number suffix handling. Focused verification passes 166/166,
  isolated build is clean, and complete non-UI verification passes 627/627. Owner retest remains
  open.
- 2026-08-02: Owner acceptance exposed `D 959 I.` being parsed as catalogue number `D 959i`, which
  rejected movement I while movement II remained eligible. The owner then clarified that whitespace
  after a numeric or Roman value always ends its identity; only attached suffixes, directly attached
  punctuation, or explicit subnumber labels extend it. Scheme-specific parsing now supports
  `10.1`, `12_2`, `23-2`, and `Hob. XV` without absorbing separated movements. Matcher verification
  passes 47/47, focused verification passes 172/172, isolated build is clean, and complete non-UI
  verification passes 633/633. Owner retest remains open.
- 2026-08-02: Owner clarified that explicit `no`/`nr` labels remain case-insensitive and
  punctuation-optional, including plural numeric ranges and forms that omit the default `op` word.
  Added inclusive `Nos 7-9` matching for catalog subnumbers 7 through 9 with an out-of-range
  conflict; unlabeled whitespace remains unrelated. Matcher verification passes 57/57, focused
  verification passes 182/182, the required solution build is clean, and complete non-UI
  verification passes 643/643. Owner retest remains open.
- 2026-08-02: Owner Haydn acceptance exposed that preselecting the preferred `ALL` role excluded the
  correct CD-RIP occurrence for disc 1581 and forced an unrelated MUSIC fallback. `ALL` now scores
  every retained role, while scoped modes remain strictly role-bound and role priority still orders
  equal matches and fallback. Stored `Hob. XV 7` now terminates after the Roman catalogue value so
  title work number 7 is matched separately against `Hob. XV - I.`. Matcher verification passes
  58/58, focused verification passes 184/184, the isolated required build is clean, and complete
  non-UI verification passes 645/645. Owner retest after rebuilding/relaunching remains open.
- 2026-08-03: Owner confirmed the final Haydn correction works and expects the important production
  cases are covered. Mandatory owner acceptance passed. Source and installer metadata were bumped
  to 2.4.1; packaging tests pass 4/4; the required solution build is clean; and the official
  unsigned ReadyToRun installer is `artifacts/installer/MusicLibrarySetup-2.4.1.exe`.
- 2026-08-03: Follow-up production testing exposed Haydn quartet filenames using comma opus
  subnumbers. Directly attached comma now participates exactly like the already supported punctuation
  separators: `op.20,5` conflicts with catalog `20.6`, while `op.20,6` matches. The exact track
  04/05 regression selects track 05. Matcher verification passes 60/60, the required build is clean,
  and complete non-UI verification passes 647/647. The rebuilt official unsigned ReadyToRun 2.4.1
  installer is 54,756,036 bytes with SHA-256
  `EA5A4AD1549AAA8E1CB1B4C2672BC4CCAEE1A30A8A6AE7D787181ED5DB4C7817`.
- 2026-08-03: Further Haydn trio testing exposed `no. C1` being treated as absent structured evidence
  against catalog `no. 10`, allowing a different work to clear the confidence threshold. Explicit
  letter-first identifiers such as `C1` and `f1` are now recognized case-insensitively, so their
  conflict vetoes the candidate. Confidently extracted key conflicts are also vetoes; missing key
  evidence remains neutral. German `B-Dur`/`B-Moll` normalize to English B-flat and German `H` to
  English B-natural so the stronger rule preserves valid German filenames. The installer remains
  unchanged by owner instruction. Focused matcher/resolver verification passes 80/80, complete
  non-UI verification passes 666/666, and the isolated required build has 0 warnings/errors.
- 2026-08-03: Owner acceptance passed and the complete matcher correction was released in 2.4.2.
  The official unsigned ReadyToRun installer is `artifacts/installer/MusicLibrarySetup-2.4.2.exe`
  (54,754,195 bytes; SHA-256
  `FEDDC7B1C17CF150792A9CA0BED393829CDC90B14058F3FF9A5D1FAB0CB3ACAE`). Packaging tests pass
  4/4, the complete non-UI rerun passes 666/666, and the Release solution build is clean.
