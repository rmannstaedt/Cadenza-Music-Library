# Filepath snapshot and startup scan deadlock

| | |
| --- | --- |
| Status | Completed |
| Created | 2026-11-23 |
| Last updated | 2026-11-23 |
| Baseline | `b88b7fe` |
| Trigger | Visual Studio stopped on a SQL deadlock during startup after storage folders were restored |

## Scope

Coordinate SQL filepath snapshot reads and scan reconciliation during startup, including when Folder Tree is the restored view. The screenshot shows the desktop snapshot deadlock at the file-observation query while it holds a serializable transaction over the earlier reads. The startup worker can reconcile the same tables at this point. That overlap is the failure path this change addresses.

Infrastructure owns the coordination. The desktop and worker share a database-scoped resource. A snapshot read takes a shared application lock, and a reconciliation takes an exclusive one before either touches catalog or filepath tables. Both locks belong to their SQL transaction. Keep serializable snapshot reads and retry the complete attempt in a fresh context. Keep directory enumeration outside the SQL lock. The fix needs no catalog migration or server option change. [SQL Server application locks](https://learn.microsoft.com/en-us/sql/relational-databases/system-stored-procedures/sp-getapplock-transact-sql)

## Stages

1. Add a disposable SQL regression that pauses a snapshot before its last query while a restored-root scan starts reconciliation. Observe the lock held by each transaction, then verify coherent observations before and after reconciliation.
2. Acquire the database lock at the start of both repository transaction types. Retain cancellation, rollback, and bounded command wait. Keep existing catalog writer admission and startup worker coordination intact.
3. Run the consistency, real worker, and folder move tests. Build the solution and run the full non-desktop suite. Review the SQL ownership boundary and align the project guide. Revert the repository change and its tests together if rollback is needed.

## Completion log

- The LocalDB regression observed no application lock before the fix. It now observes a shared lock in the snapshot and an exclusive lock in reconciliation. The writer waits while the reader is paused. The reader sees the earlier inventory and the next snapshot sees the restored root and both FLACs.
- All 33 focused tests passed, including the real worker process, scan recovery, and snapshot cancellation and retry tests.
- The solution built with zero warnings or errors. The full non-desktop suite passed 792 tests. The process audit found no test-created host or Cadenza process left running.

## Final User Test Instructions

Use an isolated profile, a disposable SQL catalog, and a temporary audio base with a recognized disc folder and FLAC. Start Cadenza and let it scan, then open that genre's Folder Tree and close the app. Rename the temporary base and reopen Cadenza. Confirm the root warning and the known file in MISSING. Close the app, restore the name, and start Cadenza under Visual Studio with the Folder Tree view saved. Check that the window stays usable and the file returns to FILES when the startup scan finishes. Repeat once to verify the same restart path. Close the fixture app and remove only the disposable catalog and test paths.

Post-completion user test: mandatory.
