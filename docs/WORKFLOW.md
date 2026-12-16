# Development workflow

## Local setup

Use Windows x64, Git and the .NET 10 SDK selected by [global.json](../global.json). Run PowerShell from the checkout root. A runtime-only system installation can mask a user-installed SDK. In that case, use this session-only adjustment.

```powershell
$localSdk = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet'
if (Test-Path (Join-Path $localSdk 'sdk\10.0.404')) {
    $env:PATH = "$localSdk;$env:PATH"
}
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
dotnet --version
git status --short --branch
```

The setup check found SDK 10.0.404 in that location. No machine-wide PATH change is needed.

## One task at a time

1. Read the [roadmap](ROADMAP.md) and check the active branch and working tree. Start from the first ready task within the requested scope. Use a short branch such as `gt-01-replay-parser` from up-to-date `main`. A T3 worktree can supply that branch automatically.
2. Write the expected result before implementing. For a parser, compare exact ordered IDs. For a saved edit, close and reopen a real temporary database. For UI work, exercise the visible result with keyboard and mouse.
3. Build the smallest working change. Keep host-specific behavior inside the appropriate adapter. Keep tests offline, with hand-built fixtures and temporary storage. Separate opt-in live evidence from repeatable checks.
4. Run the focused tests first, then the solution checks below. Inspect the diff, tracked files and logs for personal information. Update the roadmap and report anything unverified.
5. Commit related code, tests, lock files and documentation together. A local handoff should identify the branch, commit, evidence and next step. When publishing a change is requested, open a focused PR against `main` with the task ID, user impact, verification and limitations. Keep release publication separate.

## Build and test

The planning baseline contains an SDK pin only. **GT-01 will create the solution.** The following commands are the intended checks, to be verified and updated during GT-01. Use central package pins, nullable reference types, warnings as errors, package lock files and xUnit v3 with Microsoft.Testing.Platform.

For initial package resolution or intentional dependency changes run `dotnet restore GameTierList.slnx --force-evaluate` once and inspect the lock files. For a normal checkout use these steps, stopping on failure.

```powershell
dotnet restore GameTierList.slnx --locked-mode
dotnet build GameTierList.slnx --no-restore
dotnet test --solution GameTierList.slnx --no-build
git diff --check
git diff --cached --check
```

Record the number of tests actually executed and any skips. A successful build alone says nothing about the Replay cases. When configuring Windows CI, mirror the locked commands with read-only repository permissions and no provider secrets. Add packaging after GT-06. No hosted jobs or release triggers are configured at bootstrap.

## Data flow and recovery

- **Import** — Decode an immutable source snapshot, then show a preview. On confirmation, resolve each Steam AppID to a stable local game ID. Persist the original year, source order and optional statistics with the snapshot. Repeat imports should present changes before applying them.
- **Curate** — Collection entries reference games and own selection, display order, chosen art and title overrides. Search and filters change the view. A board starts with included entries in Unranked and pins its own titles, art and placements. A game can appear once per board and on several boards.
- **Save** — Use one writer, SQLite transactions, foreign keys and explicit positions. Only a committed revision is saved. Suspend dependent edits on failure and let the user retry or restore the durable state. Undo and redo go through the same checks.
- **Enrich** — Preserve games without metadata. Use a title fallback such as `Steam App 902`. Validate images before caching and check the active request before applying a result. Optional providers must work independently. Keep credentials outside databases and archives.
- **Export** — Render from a saved revision, including entries outside the viewport. Validate temporary output before replacing an existing file. For project imports, verify size limits, relative paths, schema, domain invariants and images in staging before installation.

## Ready for a local release

From a clean writable folder on a Windows machine without a development SDK, launch the packaged app, import a test year, curate, rank, restart offline and export. Verify keyboard navigation, scaled display, a missing cover, interrupted save and a failed export over an existing file. Record results for that exact package and check redistributable notices.
