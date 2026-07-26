# Long-Path Default-Player Launch

**Status:** Completed — mandatory owner acceptance pending  
**Created:** 2026-07-26  
**Last updated:** 2026-07-26  
**Owner/context:** Ruben / catalog and Folder Tree FLAC playback

## Related Guidance

- `AGENTS.md`
- `.agents/context/architecture.md`
- `.agents/context/decisions.md`
- `.agents/standards/architecture-principles.md`
- `.agents/standards/coding-standards.md`
- `.agents/standards/ui-mechanics.md`
- `docs/PROJECT_GUIDE.md`
- `docs/ui-behaviour.md`
- `docs/quality-requirements.md`
- Microsoft Learn: `AssocQueryStringW` and `ASSOCSTR_EXECUTABLE`
- Skills: `implementation-plan`, then `plan-runner`, `code-review`,
  `documentation-refresh`, and focused `ui-review`

## Goal

Make explicit FLAC playback work when the resolved physical path reaches or exceeds Windows'
traditional 260-character boundary, without copying, renaming, linking, or otherwise modifying the
audio library.

## Non-Goals

- Do not add an internal audio player.
- Do not store or hard-code Resonic, VLC, or any other player executable.
- Do not change which physical file a catalog disc resolves to.
- Do not associate catalog tracks with physical files.
- Do not alter playback for normal-length paths.
- Do not change the Windows default application.
- Do not change SQL data, filesystem observations, or audio files.
- Do not build another installer or bump the version unless separately requested.

## Assumptions And Confirmed Evidence

- The selected catalog row and SQL filepath mapping are correct.
- Live read-only SQL inspection confirms Disc IDs 1–4 resolve to their own first physical files.
- The failing actual paths are 272–341 characters; working Bartók Disc 5 is 164 characters and
  working Disc 7 is 258 characters.
- The existing shell-open call returns without exception even though Resonic silently ignores the
  overlong path, leaving the prior track playing.
- Resonic rejects the `\\?\` extended-path prefix.
- Resonic successfully opens the 341-character Tchaikovsky path when its current executable is
  launched directly and the path is supplied as one structured `ProcessStartInfo.ArgumentList`
  item.
- Windows exposes the current file association executable through `AssocQueryStringW` with
  `ASSOCSTR_EXECUTABLE`; Microsoft documents that some associations may not have an executable.

## Current Problem

`DefaultMusicPlayerService` always asks `WindowsExternalProcessLauncher` for a Shell-open of the
physical FLAC. Shell execution can report only that the handoff itself did not throw. At the legacy
path-length boundary the associated player may ignore the target, yet Music Library reports
`Handed the physical file...`, which is both ineffective and untruthful.

## Desired End State

- Existing normal-length playback continues to Shell-open the exact FLAC through Windows.
- For paths of 260 characters or more, Music Library resolves the current Windows association's
  executable at command time and starts it directly with the original physical path as one
  structured argument.
- The resolved player path is never persisted.
- A missing/non-executable association produces a clear failure instead of a false success.
- Catalog and Folder Tree playback share the corrected `DefaultMusicPlayerService` behavior.

## Ownership And Affected Areas

- `Application/Abstractions/`: narrow association-executable resolution contract if needed.
- `Infrastructure/Filesystem/DefaultMusicPlayerService.cs`: normal versus long-path launch policy.
- `Infrastructure/Filesystem/WindowsExternalProcessLauncher.cs`: structured direct execution stays
  the sole process-start boundary.
- New Windows-only association resolver under `Infrastructure/Filesystem/`.
- `App.xaml.cs`: composition only if the resolver is injected through a contract.
- `MusicLibrary.Tests/DefaultMusicPlayerTests.cs`: launch-policy and exact-argument regression.
- Focused resolver tests under `MusicLibrary.Tests/`.
- `docs/ui-behaviour.md`, `.agents/context/progress.md`, and `.agents/context/HANDOFF.md`.
- No schema, migration, configuration, or installer-format change.

## Behavior-Preserving Boundary

- `File.Exists` remains the pre-launch physical safety check.
- Normal paths continue to use the existing shell association and current success message.
- Direct executable launches still require a real process wrapper.
- The exact resolved FLAC remains the only playback argument.
- Reveal/Open folder, notes, rename, import, backup, editing, and data-scope behavior remain
  unchanged.
- No player executable is stored in settings, SQL, or backup data.

## Intentional Behavior Changes

- Long FLAC paths bypass Shell-open after resolving the current default association executable.
- Long-path success may use a distinct truthful message explaining that the default application was
  launched directly.
- If Windows cannot expose an executable for the current association, playback fails with recovery
  guidance rather than reporting a successful handoff.

## Risks And Mitigations

### Association has no executable

**Risk:** packaged/COM associations may not return `ASSOCSTR_EXECUTABLE`.

**Mitigation:** treat this as a contained long-path failure with a clear message. Preserve Shell-open
for every normal path. Do not guess or persist an executable.

### Association requires command-specific switches

**Risk:** resolving only the executable omits optional association command switches.

**Mitigation:** pass only the exact file as one structured argument, which is the validated contract
for the owner's player and the least privileged generic fallback. Do not parse or execute an
untrusted command-string template. Contain launch failure and report it.

### Argument splitting or injection

**Risk:** spaces, commas, semicolons, ampersands, or quotes in filenames could be split or treated as
command syntax.

**Mitigation:** use `ProcessStartInfo.ArgumentList`, never a concatenated command line or shell
string. Add regression coverage with a long Unicode/punctuation-heavy filename.

### Normal playback regression

**Risk:** a broad replacement of Shell-open could alter working associations.

**Mitigation:** select direct association launch only at `physicalFilePath.Length >= 260`; retain
the current normal-path request exactly and test both branches.

### Layer drift

**Risk:** Win32 association lookup leaks into Presentation or Application policy.

**Mitigation:** keep P/Invoke and registry/Windows semantics in Infrastructure. Presentation
continues to call `IExternalAudioPlayerService` only.

## Stage 1 — Characterize And Add The Association Resolver

**Type:** Test + implementation  
**Status:** Completed

### Goal

Provide a narrow Windows-owned way to resolve the current executable for a file extension.

### Steps

1. Define the smallest contract required by `DefaultMusicPlayerService`.
2. Implement it with Unicode `AssocQueryStringW`, `ASSOCSTR_EXECUTABLE`, and the `open` verb.
3. Handle two-pass buffer sizing and HRESULT failures without throwing across the service boundary.
4. Reject blank extensions, blank results, non-rooted paths, and executables that do not exist.
5. Make the native call injectable or isolate its result handling enough for deterministic tests.

### Must Remain Unchanged

- No settings or stored player path.
- No shell command-string parsing.
- No default-association mutation.

### Verification

- Focused resolver tests for success, missing association, undersized-buffer/retry behavior where
  applicable, and invalid returned paths.
- Read-only manual probe confirms `.flac` resolves to the currently selected player.

**Rollback:** remove the resolver and contract; production playback is unchanged.  
**Stop/review criteria:** resolving the current association would require reading or executing an
arbitrary command template rather than obtaining an executable path.  
**Documentation impact:** none until behavior is wired.  
**Automatic continuation:** Yes.

### Stage Result

- Added the narrow Application-owned `IFileAssociationExecutableResolver` contract.
- Added `WindowsFileAssociationExecutableResolver` in Infrastructure using Unicode
  `AssocQueryStringW`, `ASSOCSTR_EXECUTABLE`, the `open` verb, and two-pass buffer sizing.
- The resolver rejects blank extensions, absent associations, failed native results, relative
  paths, missing executables, and oversized buffer reports without persisting any result.
- Added deterministic native-seam tests for successful Unicode resolution, normalization, absent
  association, invalid/missing executables, and second-call failure.
- Focused verification passes 5/5:
  `dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter
  "FullyQualifiedName~WindowsFileAssociationExecutableResolverTests" /nodeReuse:false
  -p:UseSharedCompilation=false`.
- **No blocking user action.** Plan runner continues automatically to Stage 2.

## Stage 2 — Route Only Long Paths Through Direct Structured Launch

**Type:** Implementation  
**Status:** Completed

### Goal

Use the resolved default player executable for overlong FLAC paths while preserving ordinary
Shell-open behavior.

### Steps

1. Add the association resolver to `DefaultMusicPlayerService` through explicit composition.
2. Keep the existing missing-file check first.
3. For paths shorter than 260 characters, issue the existing Shell-open request unchanged.
4. For paths of 260 characters or more:
   - resolve the current executable from the file extension;
   - issue a direct request whose target is that executable;
   - add the original physical file as exactly one `ArgumentList` entry.
5. Return truthful success/failure messages for both branches.
6. Wire production composition without changing UI-test substitution behavior.

### Must Remain Unchanged

- Catalog selection and `CatalogDiscAudioTargetResolver`.
- Folder Tree exact-file selection.
- Direct-launch process-wrapper requirement.
- No physical filesystem mutation.

### Verification

- Focused service tests prove:
  - normal path remains Shell-open with no arguments;
  - 259 characters remains normal;
  - 260 characters uses the resolved executable;
  - the long path is one exact argument;
  - association resolution failure and direct-launch failure are truthful;
  - missing files never resolve or launch.

**Rollback:** remove only the long-path branch; the normal path is independently preserved.  
**Stop/review criteria:** the implementation needs a hard-coded player, temp copy/link, drive
mapping, or audio-file mutation.  
**Documentation impact:** update after integrated verification.  
**Automatic continuation:** Yes.

### Stage Result

- `DefaultMusicPlayerService` now keeps the exact existing Shell-open request for paths shorter
  than 260 characters.
- At 260 characters or more, it resolves the current association executable at call time and sends
  the untouched physical filename as one `ProcessStartInfo.ArgumentList` item through the existing
  direct-launch boundary.
- Long-path association and direct-launch failures return explicit failure text rather than the
  former false-positive handoff message.
- Production composition registers the Windows resolver; UI-test mode still substitutes the
  complete audio-player service and remains isolated.
- Added boundary and failure coverage proving 259 remains Shell-open, 260 switches to direct,
  punctuation-heavy paths remain one exact argument, missing files never resolve/launch, and
  association/direct-launch failures are contained.
- Focused playback/resolver/target verification passes 22/22:
  `dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter
  "FullyQualifiedName~DefaultMusicPlayerTests|FullyQualifiedName~WindowsFileAssociationExecutableResolverTests|FullyQualifiedName~CatalogDiscAudioTargetResolverTests"
  /nodeReuse:false -p:UseSharedCompilation=false`.
- **No blocking user action.** Plan runner continues automatically to Stage 3.

## Stage 3 — Integrated Verification And Review

**Type:** Verification + review  
**Status:** Completed

### Steps

1. Run focused DefaultMusicPlayer, association-resolver, playback-target, and WPF mechanics tests.
2. Run the required solution build.
3. Run the complete non-UI suite.
4. Run `code-review` over the Windows/native boundary, path threshold, argument safety, and failure
   contracts.
5. Run focused `ui-review` for truthful status text and unchanged command availability.
6. Run `documentation-refresh`.
7. Run `git diff --check` and audit build/test processes.

### Desktop Gate

Phase 2 UI automation is optional for this service-boundary fix and must not be run without the
owner confirming the desktop is free. The mandatory final proof is the real long-path manual test.

**Rollback:** revert the resolver, composition, long-path policy, tests, and documentation as one
contained change.  
**Stop/review criteria:** build/test regression, native-resource error, wrong player resolution, or
normal-path request drift.  
**Documentation impact:** `docs/ui-behaviour.md`, progress, handoff, and this plan.  
**Automatic continuation:** Yes, except before any UI automation.

### Stage Result

- Focused playback, association-resolver, and catalog-target verification passes 22/22.
- Shared ordinary/Folder Tree WPF mechanics verification passes 66/66 without starting the
  application or taking desktop focus.
- The required solution build succeeds with 0 warnings and 0 errors.
- The complete non-UI suite passes 541/541.
- `code-review` found no unresolved correctness, contract, argument-safety, ownership, or
  verification issue. The long-path regression data was strengthened to include spaces, Unicode,
  apostrophes, ampersands, and punctuation while still proving one exact argument.
- Focused `ui-review` found status truthfulness improved and command availability/MVVM ownership
  unchanged. No XAML or interaction mechanics changed.
- `documentation-refresh` updated the formal UI, quality, project-guide, decision, progress, and
  handoff descriptions to distinguish normal Shell-open from long-path direct launch.
- `git diff --check` reports no whitespace errors. The process audit found no running `dotnet`,
  `MusicLibrary`, or `VBCSCompiler` process.
- Phase 2 UI automation was not run because this service-boundary fix did not change UI mechanics
  and no new desktop-free confirmation was requested. The mandatory real-player test remains
  owner-run after completion.

## Verification Strategy

- Pure deterministic resolver-result tests.
- Unit tests recording exact `ExternalProcessRequest` target, mode, and arguments.
- Existing playback-target tests to protect Disc.Id/file resolution.
- Required solution build and complete non-UI suite.
- Owner manual test against:
  - Disc 4 (341-character first file);
  - Bartók Disc 5 (normal path);
  - Disc 7 (258-character boundary-near normal path);
  - one Folder Tree long-path file if available.

## Decision Points And Open Questions

No blocking product decision remains:

- The owner confirmed direct structured launch works.
- The player must remain the current Windows default and must not be stored.
- The fix must not mutate or alias the audio filesystem.
- The recommended threshold is `>= 260`, matching the reproduced boundary: 258 works and 272+
  fails.

## Final User Test Instructions

**Prerequisites**

- Build containing the fix is running.
- Resonic remains the Windows default application for `.flac`.
- The normal audio roots and SQL catalog are available.

**Actions**

1. In `PRIME > Music > index`, double-click Disc 4's first visible Tchaikovsky row.
2. Confirm Resonic switches to the Tchaikovsky file rather than continuing the prior track.
3. Double-click Bartók Disc 5 and confirm normal playback still works.
4. Double-click Disc 7 and confirm the 258-character normal Shell-open path still works.
5. In Folder Tree, double-click a physical file whose full path is at least 260 characters.

**Expected success**

- Every selected target opens the correct physical file.
- Long paths use the current default player without a `File not found` status.
- Music Library reports success only after a real direct process launch or normal shell handoff.
- Normal paths behave exactly as before.

**Failure/safety result**

- If Windows cannot expose an executable for the association, Music Library explains that the
  long-path target could not be launched; it does not claim success.
- No test changes, copies, renames, links, or deletes any audio file.

**Artifacts/state to inspect**

- Music Library status line.
- Resonic current file/title and status bar.
- No SQL or filesystem artifact is expected.

**Cleanup**

- Stop playback normally. No temporary file, association, drive mapping, or setting requires
  cleanup.

**Post-completion user test: mandatory.**

## Completion Log

- 2026-07-26: Plan created after reproducing the issue against the live catalog, confirming correct
  internal `Disc.Id` and filepath associations read-only, measuring the path-length boundary,
  rejecting the unsupported `\\?\` form, and proving that a direct structured argument launches
  the 341-character Tchaikovsky path successfully in the current default player.
- No source code, SQL data, configuration, association, or audio file was changed during diagnosis
  or planning.
- 2026-07-26: Implemented the current-association resolver and boundary-specific launch policy,
  completed code/UI review and documentation refresh, and passed focused 22/22 plus 66/66,
  complete non-UI 541/541, and clean solution-build verification. The post-completion owner test
  remains mandatory.
