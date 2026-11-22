# Coding Standards

Use this file for day-to-day implementation standards, local code quality, comments, verification, and safe editing habits.

For architecture and layer ownership rules, also read:

* `.agents/standards/architecture-principles.md`

## General Editing Rules

* Inspect current files before editing.
* Keep changes scoped to the user request.
* Preserve existing behavior unless the user explicitly asks to change it.
* Prefer existing patterns and names.
* Keep classes small and bounded.
* Add abstractions only when they remove real duplication or clarify ownership.
* Prefer composition over inheritance.
* Use structured APIs/parsers instead of ad hoc string manipulation where reasonable.
* Use `rg` for searching.
* Do not modify generated build output.
* Do not change C# code during documentation-only tasks.
* Do not perform broad formatting churn unrelated to the requested change.
* Do not rename symbols, files, views, or categories casually.
* Avoid speculative rewrites.
* Prefer small, reviewable diffs.

## C# Style

* Prefer clear names over clever names.
* Prefer straightforward control flow.
* Prefer explicit types when they improve readability.
* Use `var` where the type is obvious from the right-hand side or existing project style already does so.
* Keep methods focused and reasonably short, but do not split methods mechanically.
* Extract helpers when they clarify intent, isolate repeated logic, or separate responsibilities.
* Avoid hidden side effects.
* Avoid global mutable state unless there is a clear ownership reason.
* Avoid broad base classes unless there is a concrete repeated behavior and a valid “is a” relationship.
* Prefer focused services/collaborators over large utility classes.
* Keep nullable handling explicit and safe.
* Do not silence warnings without understanding why they occur.

## MVVM And WPF Practices

* Keep ViewModels responsible for presentation state, commands, selected state, and coordination.
* Keep WPF code-behind limited to WPF mechanics.
* Do not move business rules into `MainWindow.xaml.cs`.
* Do not move WPF controls or UI framework types into Domain or Application.
* Prefer binding-friendly properties and commands over direct view manipulation, unless the work is truly WPF mechanics.
* Treat result-grid mechanics, typed jump, scrolling, keyboard routing, and visual-tree measurement as sharp-edged WPF areas.
* When changing WPF mechanics, preserve current user-visible behavior unless explicitly asked to change it.

## Error Handling And Validation

* Prefer explicit validation where invalid user or import data is expected.
* Do not hide exceptions silently unless there is a deliberate user-facing fallback.
* Keep validation rules in the appropriate layer.
* Do not let persistence exceptions become normal control flow.
* When adding error handling, consider the user-visible result and whether logging or feedback is needed.

## Persistence And Import

* Keep EF Core, SQL Server, migrations, repository implementations, CSV import, and database migration in Infrastructure.
* Keep repositories persistence-focused.
* Do not put UI grouping, display, column layout, or WPF mechanics into repositories.
* Preserve import assumptions unless explicitly changing import requirements.
* Be careful with catalog identifiers and persisted UI keys.

## Comments and XML Documentation

- Give each authored C# class, interface, enum, and record a short `//` header explaining its responsibility and why it exists. Include nested types, authored migrations, and test helpers.
- Put a short `//` comment above a public method when its purpose or caller expectations need explanation. Cover meaningful side effects and guarantees. A trivial method with a clear name and body can stand on its own.
- Use inline comments to explain non-obvious algorithms, transformations, invariants, data ownership, and ordering decisions. Explain which constraint a future change needs to preserve and why.
- Use concise XML documentation when IntelliSense or generated API documentation needs to expose an important public contract or safety guarantee.
- Review affected comments and data-flow descriptions whenever behavior, data ownership, or sequencing changes. Update or remove stale explanations in the same change.


Add comments that explain:

* why code exists
* non-obvious intent
* non-obvious framework behavior
* WPF mechanics and pitfalls
* architectural boundaries
* domain invariants
* intentional workarounds
* assumptions future changes must preserve

Avoid comments that merely repeat what the code says.

Good comments are especially useful near:

* typed-jump behavior
* WPF scrolling and virtualization
* dynamic `DataGridColumn` rebuilding
* column-width persistence
* tree hit testing
* cross-layer contracts
* import/parsing edge cases
* domain identifiers such as `Disc.Id` versus `Disc.DiscIndex`

Keep comments short and maintain them with code changes.

A stale comment is a bug.

When changing code near an existing comment, verify that the comment is still accurate.

When introducing non-obvious logic, add a short explanatory comment.

Do not add decorative comments, obvious comments, or line-by-line narration.

Use XML documentation comments for important public interfaces, cross-layer contracts, and services whose ownership could otherwise be misunderstood.

Do not add boilerplate XML comments to obvious classes, properties, or methods.

## Verification

Run after meaningful code changes:

```powershell
dotnet build "Cadenza Music Library.slnx" /nodeReuse:false -p:UseSharedCompilation=false
```

If the running app locks normal output DLLs, use:

```powershell
dotnet build src\Cadenza\Cadenza.csproj -p:OutDir=C:\Tmp\CadenzaBuild\ /nodeReuse:false -p:UseSharedCompilation=false
```

Run the complete non-UI suite with node reuse and shared compilation disabled so the test run does not interfere with the desktop or leave `.NET Host` or Roslyn compiler server processes behind:

```powershell
dotnet test tests\Cadenza.Tests\Cadenza.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false
```

Before running `Phase2WpfUiAutomationTests`, `Phase3PerformanceSmokeTests`, or an unfiltered command that includes either collection, warn the project owner and wait for confirmation that the computer is free. FlaUI sends real keyboard and mouse input, so concurrent desktop use can make otherwise-correct UI tests fail.

For documentation-only changes:

* do not run a build unless source files or project files were changed
* check for stale documentation paths and references instead

After full or UI automation test runs, check for leftover processes:

```powershell
Get-Process | Where-Object { $_.ProcessName -in @('dotnet', 'Cadenza', 'VBCSCompiler') }
```

If leftovers exist, inspect command lines before stopping anything. Stop only processes clearly created by the build/test run, such as MSBuild node-reuse `dotnet.exe` processes, Cadenza UI-test app instances, or Roslyn `VBCSCompiler.exe` instances from the .NET SDK. Do not kill generic `conhost.exe` processes unless their parent/command line clearly identifies them as build/test leftovers.

For WPF result-grid, typed-jump, scrolling, navigation, or column-width changes, also manually consider:

* grouped views
* flat views
* upward typed jump
* downward typed jump
* first-category jumps
* nested grouped views
* user column resizing
* persisted column widths
* startup/restored UI state

## Review Expectations

Before finishing, check:

* whether the change stayed within the requested scope
* whether existing behavior was preserved
* whether layer boundaries remain valid
* whether new abstractions are justified
* whether comments remain accurate
* whether verification was run or explicitly skipped with a reason
* whether documentation or `.agents/context/*` should be updated

If the change reveals broader architecture drift, recommend:

* `architecture-review` skill

If the change reveals structural friction that may justify refactoring, recommend:

* `refactor-planning` skill
