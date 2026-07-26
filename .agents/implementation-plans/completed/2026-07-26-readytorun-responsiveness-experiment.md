# ReadyToRun Responsiveness Experiment

**Status:** Completed — ReadyToRun adopted and released in 2.3.6  
**Created:** 2026-07-26  
**Last updated:** 2026-07-26  
**Owner/context:** Ruben / release startup and early-interaction responsiveness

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
- `docs/INSTALLATION.md`
- `docs/quality-requirements.md`
- Active data-scope plan:
  `.agents/implementation-plans/active/2026-07-23-library-data-scope-selector.md`
- Microsoft Learn:
  - [ReadyToRun deployment overview](https://learn.microsoft.com/dotnet/core/deploying/ready-to-run)
  - [`dotnet publish`](https://learn.microsoft.com/dotnet/core/tools/dotnet-publish)
  - [Single-file deployment](https://learn.microsoft.com/dotnet/core/deploying/single-file/overview)
- Skills: `implementation-plan`, then `plan-runner`, `code-review`, `ui-review`, and
  `documentation-refresh`

## Goal

Determine with reproducible evidence whether publishing Music Library as ReadyToRun improves
startup and early-interaction responsiveness on the owner's Windows workstation, then make
ordinary ReadyToRun the default release setting only if the measured and perceived result is
meaningfully better without unacceptable regressions.

## Non-Goals

- Do not use Native AOT. WPF, EF Core, reflection, and current application composition are outside
  the scope of this experiment.
- Do not enable trimming, single-file compression, Composite ReadyToRun, or disable tiered
  compilation in the first experiment.
- Do not change catalog, filesystem-scan, database, projection, or WPF behavior merely to make a
  publish comparison look better.
- Do not change the application version or replace the 2.3.5 installer until the experiment has
  passed its decision gate and the owner explicitly requests a release.
- Do not install experimental builds or modify the installed application automatically.
- Do not run the two variants simultaneously; Music Library's single-instance invariant remains
  in force.
- Do not treat broad Phase 3 regression thresholds as evidence that one variant is faster.

## Assumptions

- The supported release target remains self-contained, single-file `win-x64`.
- The owner values responsiveness more highly than a moderate installer/payload size increase.
- ReadyToRun can reduce JIT work, but it cannot improve time spent waiting for SQL Server,
  filesystem I/O, startup scanning, UI-thread work, or WPF layout.
- Microsoft documents that ReadyToRun can increase individual assembly size substantially and can
  sometimes lose part of its startup benefit through additional disk I/O and working-set cost.
- The current installer path is `installer/build-installer.ps1`; the Visual Studio path is
  `Properties/PublishProfiles/MusicLibraryInstaller.pubxml`. They must not drift if ReadyToRun is
  adopted.
- The existing Phase 3 UI tests use `MUSICLIBRARY_UI_TEST_MODE` and launch the executable copied
  into the test output. That is useful for regression detection but does not currently exercise an
  exact published artifact.
- Production-data startup runs a once-per-startup helper scan. Alternating variant order and
  multiple repetitions are required because database/filesystem cache state and scan progress can
  otherwise dominate one measurement.

## Current State

- Version 2.3.5 publishes Release, self-contained, single-file `win-x64`.
- Neither the installer script nor publish profile enables `PublishReadyToRun`.
- The release payload contains the application executable plus required native WPF/runtime
  libraries and is packaged by Inno Setup.
- The Visual Studio publish profile currently passes `-Runtime "$(RuntimeIdentifier)"` to
  `installer/build-installer.ps1`, but that script does not declare a `Runtime` parameter. The
  command-line release path used for 2.3.5 works; the Visual Studio after-publish path requires a
  focused compatibility correction before it can be treated as equivalent.
- Phase 3 covers startup, cached search, editor open/close/save, view selection, and large
  Folder Tree reopening, but uses intentionally generous regression ceilings and does not emit a
  paired baseline-versus-candidate report.
- The current working tree contains the accepted modern-performer/double-click feature and prior
  data-scope work. The experiment must preserve those changes and avoid unrelated cleanup.

## Desired End State

1. A baseline and ordinary-R2R payload are produced from the same source, version, runtime,
   self-contained mode, and single-file settings into separate experimental directories.
2. The exact published executables can be targeted by the performance harness without copying or
   rebuilding them as ordinary IL output.
3. A bounded report records payload size, publish time, startup latency, and representative
   early-interaction timings over repeated paired runs.
4. The owner can compare the two variants sequentially against the real catalog without
   installing either one.
5. ReadyToRun becomes the default release setting only after automated evidence and owner
   acceptance support it.
6. If the difference is noise, negative, or materially increases early I/O/working set, the
   current release configuration remains unchanged and the experiment is closed honestly.

## Behavior-Preserving Boundary

- Both variants must use identical application code, version metadata, runtime identifier,
  self-contained mode, single-file mode, configuration, user settings, SQL database, and
  filesystem behavior.
- No measurement-only switch may alter application scheduling, data volume, projection, or command
  behavior.
- `MUSICLIBRARY_UI_TEST_MODE` remains test-only and must not be used as the sole basis for the
  production decision.
- Experimental outputs must not overwrite `artifacts/publish/win-x64` or
  `artifacts/installer/MusicLibrarySetup-2.3.5.exe`.
- No experimental `appsettings.json` may be shipped.

## Intentional Changes If Adopted

- Release publishing enables ordinary ReadyToRun for `win-x64`.
- Publish warnings for unresolved ReadyToRun dependencies are surfaced during packaging.
- Installer payload and build time may increase.
- The Visual Studio publish profile, repository installer script, packaging tests, installation
  documentation, and current agent context record the adopted setting and measured tradeoff.

## Risks And Mitigations

### Misleading benchmark

**Risk:** OS file cache, SQL cache, background scan state, antivirus, and first-run extraction or
image loading make one variant appear faster by chance.

**Mitigation:** use repeated runs, discard explicit warm-up runs, alternate variant order, report
individual values plus median and spread, and keep other desktop activity quiet.

### Measuring the wrong binary

**Risk:** the test project rebuilds or copies a normal executable, so the R2R comparison is false.

**Mitigation:** make the exact candidate executable path explicit, validate its existence and
published configuration, and include the path in test/report output.

### Optimizing only synthetic startup

**Risk:** UI-test fixtures show a JIT benefit that disappears under the real SQL catalog and
startup scan.

**Mitigation:** require a second, owner-observed alternating comparison against the real
production configuration.

### Payload and I/O regression

**Risk:** added native code increases disk reads, working set, download size, or installer size
enough to offset the JIT saving.

**Mitigation:** record output size, installer estimate or actual candidate size, process working
set where practical, and reject the setting when responsiveness does not justify the cost.

### Publishing drift

**Risk:** command-line installer builds use R2R while Visual Studio publishing does not, or vice
versa.

**Mitigation:** first correct and test the existing unsupported `-Runtime` argument boundary, then
add explicit packaging checks covering both entry points.

### Dirty-worktree interference

**Risk:** the experiment overwrites accepted source changes or stable 2.3.5 artifacts.

**Mitigation:** inspect the diff before every stage, edit only listed files, use separate artifact
directories, and never clean/reset unrelated work.

## Decision Gate

The experiment uses ordinary non-composite ReadyToRun:

```text
PublishReadyToRun=true
PublishReadyToRunShowWarnings=true
PublishReadyToRunComposite=false
```

ReadyToRun should be adopted only when all of the following are true:

1. The R2R variant has no functional, launch, or publish warnings that indicate missing
   dependencies or unsupported code.
2. Repeated exact-artifact measurements show a consistent improvement in startup or early
   interaction, not a one-run outlier. As a working evidence threshold, prefer at least a 10%
   median improvement or a smaller improvement that is repeatedly perceptible to the owner.
3. No measured interaction is consistently worse by more than ordinary run-to-run noise.
4. Payload/installer growth is recorded and accepted.
5. The owner judges the real-catalog R2R variant at least as responsive throughout the first
   startup minute.

If these conditions are not met, retain the present non-R2R release configuration. Composite R2R
is not an automatic fallback; it requires a separate decision because Microsoft documents much
larger size and build-time tradeoffs and recommends it for narrower scenarios.

## Stage 1 — Make Exact Published Artifacts Measurable

**Type:** Test infrastructure  
**Status:** Completed

### Goal

Extend performance verification so it can launch an explicitly selected published
`MusicLibrary.exe` and produce useful timing evidence without changing normal Phase 3 behavior.

### Affected Files

- `MusicLibrary.Tests/Phase3PerformanceSmokeTests.cs`
- A small focused measurement/report helper under `MusicLibrary.Tests/` or `scripts/`, chosen after
  inspecting the least invasive existing test-output pattern
- Focused tests for path selection and report aggregation

### Steps

1. Add an opt-in environment variable or test option naming the exact application executable.
   Default Phase 3 runs must continue to use `AppContext.BaseDirectory`.
2. Fail clearly when the override is missing, not an executable, or resolves to the test output
   unexpectedly during an artifact comparison.
3. Capture individual elapsed values for:
   - process launch to usable main view;
   - first representative view change;
   - first editor open and close;
   - cached search after warm-up.
4. Add a bounded report containing variant name, executable path, run number, elapsed values, and
   process working set where practical.
5. Keep assertions event/state-based. Do not add arbitrary sleeps or replace current regression
   thresholds with machine-specific micro-budgets.
6. Unit-test pure aggregation/report formatting separately from UI automation.
7. Add a focused packaging characterization proving how the publish profile passes its fixed
   `win-x64` runtime to the installer script; correct the existing unsupported `-Runtime`
   invocation with the smallest compatible change before relying on that entry point.

### Must Remain Unchanged

- Existing Phase 3 invocation and its seven regression checks.
- UI-test database fixture behavior.
- Production startup and telemetry; this is test-side measurement only.
- The supported release runtime remains exactly `win-x64`.

### Verification

- Focused non-UI tests for executable-path resolution and aggregation.
- Existing Phase 3 run against its default executable when the desktop is free.
- One explicit-path smoke run against a baseline published executable.

### Risks

- Test output may silently hide timing details.
- Process working set is noisy and must be treated as supporting evidence, not a correctness claim.

**Rollback:** remove the opt-in artifact path and report helper; production is untouched.  
**Stop/review criteria:** measuring an explicit payload would require production-only diagnostic
code or weakening single-instance behavior.  
**Documentation impact:** none beyond plan completion notes.  
**Automatic continuation:** Yes, except before desktop UI automation.

### Stage Result

- Added `PerformanceArtifactTarget` so Phase 3 can opt into an exact published executable through
  `MUSICLIBRARY_PERFORMANCE_APP_PATH`, with an explicit variant label and clear invalid-path
  failures.
- Added machine-readable `PERF|...` output for all seven Phase 3 measurements, including elapsed
  milliseconds, working set, variant, and exact executable path.
- Added four pure tests covering default/explicit path resolution, missing artifacts, and
  invariant report formatting.
- Corrected the pre-existing Visual Studio publish-profile mismatch by removing the unsupported
  `-Runtime` argument; the profile and script remain explicitly pinned to `win-x64`.
- Extended installer packaging coverage across the publish profile boundary.
- Focused verification passed 7/7:
  `dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter
  "FullyQualifiedName~PerformanceArtifactTargetTests|FullyQualifiedName~InstallerPackagingTests"
  /nodeReuse:false -p:UseSharedCompilation=false`.
- Exact-artifact UI smoke is deferred to Stage 3 because it requires the Stage 2 payloads and a
  free desktop.
- User action: **No blocking user action.**

## Stage 2 — Produce Side-By-Side Baseline And R2R Payloads

**Type:** Experimental publishing  
**Status:** Completed

### Goal

Create two comparable standalone payloads without changing or overwriting the stable installer
path.

### Affected Files And Artifacts

- A repository-owned experimental publish script or narrowly scoped parameters on the existing
  installer script
- `artifacts/experiments/readytorun/baseline/`
- `artifacts/experiments/readytorun/r2r/`
- Experimental manifest/report containing commands, hashes, sizes, versions, and publish duration

### Steps

1. Publish the baseline with the current Release/self-contained/single-file/win-x64 settings.
2. Publish R2R from the same source with `PublishReadyToRun=true`,
   `PublishReadyToRunShowWarnings=true`, and composite explicitly false.
3. Use fresh, separate output directories and do not run Inno Setup yet.
4. Verify both executables report identical 2.3.5 product/file versions.
5. Verify neither output contains `appsettings.json`.
6. Record file lists, total byte size, executable size, SHA-256, and publish duration.
7. Preserve full R2R warnings in the experimental report.

### Must Remain Unchanged

- Stable 2.3.5 publish and installer artifacts.
- Release version metadata.
- Source behavior.

### Verification

- Both variants launch in UI-test mode.
- Packaging/file-list comparison contains only expected ReadyToRun-related differences.
- `git diff --check`.

### Risks

- Restore/network access may require the already established host-network permission.
- R2R compilation can materially increase publish time and output size.

**Rollback:** remove the ignored experimental artifact directories; source release configuration
remains unchanged.  
**Stop/review criteria:** R2R publish produces unresolved dependency warnings, launch failure, or
unexpected content/configuration differences.  
**Documentation impact:** record experimental commands/results only; do not claim adoption.  
**Automatic continuation:** Yes.

### Stage Result

- Added `scripts/Build-ReadyToRunExperiment.ps1` to publish isolated baseline and ordinary
  non-composite ReadyToRun payloads, retain publish logs, validate cleanup targets, and build a
  clearly named experimental installer without touching the stable release directories.
- Both variants used Release, self-contained, single-file `win-x64` settings and identical
  version/application source. Neither payload shipped `appsettings.json`.
- Baseline payload size was 157,736,032 bytes; ReadyToRun payload size was 174,537,312 bytes, an
  increase of 10.65%.
- The prior stable 2.3.5 installer was 48,698,691 bytes; the experimental ReadyToRun installer was
  54,705,150 bytes, an increase of approximately 12.33%.
- Experimental artifacts and old installers were removed by the owner after the release decision.
- User action: **No blocking user action.**

## Stage 3 — Run The Automated Paired Comparison

**Type:** Performance verification  
**Status:** Not run — desktop-availability gate was not confirmed

### Goal

Compare the exact baseline and R2R payloads under controlled UI-test data.

### Steps

1. Warn the owner and wait for explicit confirmation that the desktop is free.
2. Ensure no Music Library instance is running.
3. Run one warm-up launch per variant.
4. Run at least five measured repetitions per variant, alternating order between repetitions.
5. Record all raw timings; report median and spread rather than only the fastest result.
6. Compare startup, first view change, editor open/close, cached search, and working set.
7. Run the complete Phase 3 suite against the candidate artifact at least once.
8. Audit and stop only test-created `dotnet`, `MusicLibrary`, and `VBCSCompiler` processes.

### Must Remain Unchanged

- Existing test thresholds and event-driven waits.
- The real catalog and per-user production configuration.

### Verification

- Every measured run reaches the same usable states.
- No candidate regression breaches the established Phase 3 budgets.
- Report includes both raw and summarized values and exact artifact hashes.

### Risks

- Antivirus or unrelated desktop work may invalidate a run.
- UI automation focus interference can create false failures.

**Rollback:** discard the measurement report and rerun under controlled conditions; no production
configuration changed.  
**Stop/review criteria:** variance is too high to distinguish the variants or automation cannot
target the exact artifacts reliably.  
**Documentation impact:** update the plan completion log with evidence.  
**Automatic continuation:** No. Review measurements before changing the release path.

### Stage Result

- The exact-artifact target and machine-readable Phase 3 output are implemented and covered by
  pure tests.
- The paired UI-automation comparison was not run because this stage requires an explicitly free
  desktop and no such confirmation was received during the experiment.
- This is retained as a documented verification gap rather than being reported as a pass. The
  release decision instead used the owner's real-catalog result in Stage 4.
- User action: **No blocking user action for the accepted release.** The harness remains available
  for a later controlled comparison.

## Stage 4 — Owner Real-Catalog A/B Test

**Type:** Manual verification + decision  
**Status:** Completed

### Goal

Determine whether the improvement is perceptible and durable under the actual SQL catalog and
startup scan.

### Steps

1. Provide clearly named baseline and R2R standalone launch paths.
2. Close every Music Library instance before each launch.
3. Alternate variants across at least two cycles each rather than testing all baseline launches
   first.
4. For each launch, judge:
   - time until the initial selected view is usable;
   - responsiveness of view/scope/folder-tree selection during the first 30 seconds;
   - editor opening;
   - whether clicks are delayed or lost;
   - responsiveness after the startup scan settles.
5. Record the owner's preference plus any candidate-only failure.
6. Apply the Decision Gate.

### Must Remain Unchanged

- Do not install either experimental payload.
- Do not alter catalog or user settings solely for the comparison.
- Allow the normal startup scan to behave normally.

### Risks

- Scan and cache state can dominate a single launch; alternating repetitions are mandatory.

**Rollback:** close the experimental executable and continue using installed 2.3.5.  
**Stop/review criteria:** owner cannot distinguish the variants, R2R is worse, or either variant
behaves differently.  
**Documentation impact:** record acceptance or rejection and rationale.  
**Automatic continuation:** No. Owner decision is required.

### Stage Result

- The owner installed and exercised the experimental ReadyToRun build against the real catalog.
- The owner reported that the experiment “looks like a success” and estimated that it removed
  roughly half a second from startup.
- No ReadyToRun-specific functional or early-interaction regression was reported.
- The owner explicitly approved using ReadyToRun for future official installers.
- User action: **Accepted.**

## Stage 5 — Adopt Or Reject ReadyToRun

**Type:** Decision + conditional implementation  
**Status:** Completed — adopt path

### Adopt Path

If the Decision Gate passes:

1. Add `PublishReadyToRun=true`, `PublishReadyToRunShowWarnings=true`, and explicit non-composite
   behavior to `Properties/PublishProfiles/MusicLibraryInstaller.pubxml`.
2. Add the equivalent properties to `installer/build-installer.ps1`.
3. Extend `MusicLibrary.Tests/InstallerPackagingTests.cs` so both release entry points must agree.
4. Preserve Release, self-contained, single-file, and `win-x64`.
5. Do not bump the version or build a replacement installer until separately requested.

### Reject Path

If the Decision Gate fails:

1. Leave both release entry points unchanged.
2. Record the measured result and reason for rejection.
3. Remove only disposable experimental artifacts when the owner approves cleanup.
4. Recommend profiling the remaining startup/interaction path rather than trying Composite R2R
   without evidence.

### Verification

- Focused installer-packaging tests.
- Required solution build.
- Complete non-UI suite.
- If adopted, exact R2R publish with warnings enabled and one complete Phase 3 run when desktop is
  free.

**Rollback:** revert the three explicit R2R publish properties and packaging checks; application
code remains unchanged.  
**Stop/review criteria:** the two publishing entry points cannot be kept equivalent or the
candidate installer differs from the accepted experimental artifact.  
**Documentation impact:** `README.md` only if useful; always update `docs/INSTALLATION.md`,
`.agents/context/progress.md`, `.agents/context/HANDOFF.md`, and this plan.  
**Automatic continuation:** Yes after the owner has made the adopt/reject decision.

### Stage Result

- Added `PublishReadyToRun=true`, `PublishReadyToRunShowWarnings=true`, and
  `PublishReadyToRunComposite=false` to both official release entry points.
- Preserved Release, self-contained, single-file, and `win-x64` settings.
- Corrected the Visual Studio publish-profile boundary so it no longer passes the unsupported
  `-Runtime` argument to the fixed-runtime installer script.
- Extended packaging tests so the publish profile and installer script must remain aligned.
- At the owner's subsequent request, bumped source and installer metadata to 2.3.6 and built the
  official ReadyToRun installer:
  `artifacts/installer/MusicLibrarySetup-2.3.6.exe`.
- The official installer is 54,711,222 bytes with SHA-256
  `2CC8B186A7A75FEF6963D607BE4E18077168C8BA126BE9FFFF04DDF024EDCE65`.
- The published app reports file version `2.3.6.0` and product version `2.3.6`; the installer
  reports version `2.3.6`; no `appsettings.json` is shipped.
- User action: **Install and smoke-test the official 2.3.6 package.**

## Stage 6 — Review, Documentation, And Closeout

**Type:** Review + documentation + cleanup  
**Status:** Completed

### Steps

1. Run `code-review` over measurement-path and packaging changes.
2. Run `ui-review` over the exact-artifact automation path and manual instructions.
3. Run `documentation-refresh` so claims distinguish experimental evidence from adopted release
   behavior.
4. Re-run `git diff --check`, inspect status, and preserve unrelated dirty-tree changes.
5. Move this plan to `.agents/implementation-plans/completed/` with raw result summary and final
   decision.

### Completion Criteria

- Evidence is reproducible from documented commands.
- The stable release configuration reflects the decision.
- No experimental claim is presented as a general performance guarantee.
- No test/build process remains.

**Rollback:** documentation can be corrected without changing the measured artifacts or release
decision.  
**Automatic continuation:** Yes.

### Stage Result

- Code review corrected startup timing labels, retained publish warnings, disabled reusable MSBuild
  nodes in the experiment path, validated report delimiters, and contained working-set lookup
  failures. No unresolved High/Critical or relevant Medium finding remains.
- UI review found no production UI behavior change; the only gap is the truthfully deferred
  exact-artifact Phase 3 automation.
- Documentation records the adopted release setting, accepted size tradeoff, owner-observed
  improvement, and the non-guaranteed nature of that result.
- Focused artifact/packaging checks pass 9/9. The complete non-UI suite passed 531/531 before the
  metadata-only bump and final release-setting adoption. The final solution build has zero warnings
  and errors.
- `git diff --check`, artifact content/version checks, and the process audit are clean.
- User action: **No blocking user action.**

## Verification Strategy Summary

- Pure tests for path selection, timing aggregation, and report formatting.
- Existing installer-packaging tests.
- Required Release solution build and complete non-UI suite.
- Exact-artifact Phase 3 comparison on a free desktop.
- File/version/hash/content comparison for both payloads.
- Alternating owner A/B test against the real catalog and startup scan.
- Full diff/process audit.

## Decision Points And Open Questions

### Resolved for the first experiment

- Use ordinary ReadyToRun, not Composite ReadyToRun.
- Keep self-contained, single-file `win-x64`.
- Do not trim or disable tiered compilation.
- Compare standalone outputs before touching the stable installer.
- Require both automated and owner-perceived evidence.

### Owner decision required after Stage 4

- Adopt R2R despite its measured payload/build-time increase, or retain the current publish mode.
- If the result is close, the recommended default is to retain the simpler current publish mode
  and profile the real bottleneck.

No product decision is required before Stages 1 and 2. Desktop availability is required before
Stage 3.

## Final User Test Instructions

**Prerequisites**

- No Music Library process is running.
- SQL Server and configured audio roots are available as on an ordinary startup.

**Actions**

1. Install `artifacts/installer/MusicLibrarySetup-2.3.6.exe`.
2. Launch Music Library and wait until the initial view is usable.
3. During the first 30 seconds, switch among two ordinary views, one data scope, and one Folder
   Tree view; open and close one editor.
4. Confirm normal catalog data, startup scan behavior, playback commands, and editor opening.

**Expected success**

- Version 2.3.6 shows the same catalog and behavior as the accepted 2.3.5 feature state.
- Startup and early interaction are at least as responsive as the accepted experimental
  ReadyToRun build.

**Failure/safety result**

- Any data difference, launch failure, missing command, delayed/lost click, or worse settled-state
  behavior should be reported before publishing the installer externally.
- The installer does not replace or remove the SQL catalog or per-user settings during uninstall.

**Artifacts to inspect**

- `artifacts/installer/MusicLibrarySetup-2.3.6.exe`
- SHA-256 `2CC8B186A7A75FEF6963D607BE4E18077168C8BA126BE9FFFF04DDF024EDCE65`

**Cleanup**

- Close Music Library after the smoke test. User settings and SQL data are intentionally retained.

**Post-completion user test: mandatory.**

## Completion Log

- 2026-07-26: Plan created after inspecting the current release profile, installer script,
  installer packaging tests, Phase 3 performance suite, architecture/quality guidance, active
  data-scope plan, and official Microsoft ReadyToRun/single-file publishing guidance.
- No source, publish configuration, installer, or runtime behavior changed during planning.
- 2026-07-26: Exact-artifact selection/reporting and isolated baseline/R2R publishing were added.
  The experiment recorded +10.65% payload and approximately +12.33% installer size.
- 2026-07-26: Automated paired UI measurements were not run because the desktop-free gate was not
  confirmed. The owner tested the ReadyToRun package against the real catalog, observed roughly a
  half-second startup improvement, and approved adoption.
- 2026-07-26: Both official release entry points now use ordinary non-composite ReadyToRun with
  warnings enabled. Version 2.3.6 was built as
  `artifacts/installer/MusicLibrarySetup-2.3.6.exe`; focused checks pass 9/9, the preceding complete
  non-UI suite passes 531/531, the final solution build is clean, and no test process remains.
