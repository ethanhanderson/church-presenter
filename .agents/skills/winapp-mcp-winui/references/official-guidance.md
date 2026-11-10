# Official winapp CLI / WinUI launch guidance

ChurchPresenter agents wrap Microsoft’s **Windows App Development CLI** (`winapp`). The CLI is **public preview**; confirm flags with `winapp --help` and `winapp --cli-schema`. Scripts and this skill were checked against **winapp 0.3.2** (`winapp --version`).

## First-party sources

| Topic | URL |
|-------|-----|
| Overview + install | https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/ |
| Command reference | https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/usage |
| Debugging with package identity | https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/debugging |
| `winapp ui` | https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/ui-automation |
| .NET + `dotnet run` integration | https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/guides/dotnet |
| AI-assisted UI testing | https://learn.microsoft.com/windows/apps/develop/ai-assisted/testing |
| WinUI agent plugin (Copilot/Claude; not this Cursor skill) | https://learn.microsoft.com/windows/apps/develop/ai-assisted/winui-agent-plugin |
| Source / issues | https://github.com/microsoft/WinAppCli |
| Machine-readable CLI schema | `winapp --cli-schema` |
| Official agent skills (upstream) | https://github.com/microsoft/WinAppCli/tree/main/plugins/winapp/skills |

Install:

```powershell
winget install Microsoft.winappcli --source winget
```

GitHub Actions: [`setup-WinAppCli`](https://github.com/microsoft/setup-WinAppCli).

## Why `winapp run` (not the raw exe)

From [Debugging with Package Identity](https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/debugging):

- `winapp run` registers a **full loose-layout package** and launches via **AUMID** (or execution alias). Closest to production MSIX.
- `create-debug-identity` is **sparse identity** on a single exe. Prefer `winapp run` when the exe lives in the build output (this project).
- Launching the exe from `bin/` after `winapp run` **does not** give identity. Identity is tied to the activation path.
- `winapp run --no-launch` registers only; then start via AUMID (`start shell:AppsFolder\<AUMID>`) or alias — still not the raw exe.

ChurchPresenter scripts use **folder mode**:

```text
winapp run <bin/.../win-x64> --manifest <that folder>\AppxManifest.xml --executable ChurchPresenter.exe
```

`--executable` is required because `Package.appxmanifest` uses `$targetnametoken$.exe`. The **built** `AppxManifest.xml` is required because the WinUI/MSIX build injects the Windows App Runtime `PackageDependency` (do not hard-code a runtime version in docs; read the built manifest).

Learn also describes **project mode** (`winapp run .csproj -c Debug --arch x64`) and `dotnet run` via `Microsoft.Windows.SDK.BuildTools.WinApp`. This repo already references that NuGet package. **0.3.2 `winapp run --help` still documents folder input**, so agents keep using `Run-PackagedApp.ps1` after an explicit `dotnet build`.

## `winapp run` flags we use

Verified on 0.3.2 (`winapp run --help`):

| Flag | Script mapping | Notes |
|------|----------------|-------|
| `--detach` | `-Mode Detach` | Returns immediately; prints PID. CI/automation. |
| `--json` | Detach / NoLaunch | Parse PID/AUMID. Cannot combine with `--debug-output` or `--with-alias`. |
| `--debug-output` | `-Mode DebugOutput` | **Winapp is the debugger.** No VS/WinDbg at the same time. Cannot combine with `--detach`, `--json`, `--no-launch`. |
| `--symbols` | `-Symbols` | Only with `--debug-output`. Microsoft symbol server + WinUI stowed-exception triage. |
| `--clean` | `-Clean` / orchestrator `-CleanAppData` | Wipes LocalState/settings before redeploy. Default is preserve data. |
| `--no-launch` | `-Mode NoLaunch` | Register only. |
| `--unregister-on-exit` | `-UnregisterOnExit` | Foreground only; cannot combine with `--detach` / `--no-launch`. |
| `--manifest` | built `AppxManifest.xml` | |
| `--output-appx-directory` | `.agent-logs/winapp-layout` | |
| `--executable` | `ChurchPresenter.exe` | |
| `--args` | `-AppArgs` | App arguments. |
| `--verbose` | `-VerboseWinApp` | |

`--debug-output` filters WinUI/COM/DirectX noise on the console; the log file keeps everything. On crash it writes a minidump and analyzes managed stacks from PDBs. For WinUI `0xC000027B` stowed exceptions, `--symbols` resolves `Microsoft.UI.Xaml` dispatch frames ([Scenario E](https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/debugging#scenario-e-capture-debug-output-and-crash-diagnostics)). Optional: `WINAPP_DBGTOOLS_DIR` if symbol/DbgEng downloads are blocked.

## `dotnet run` vs agent scripts

Official [.NET guide](https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/guides/dotnet): with `Microsoft.Windows.SDK.BuildTools.WinApp`, `dotnet run` calls `winapp run` (identity). Properties include `WinAppRunDetach`, `WinAppRunDebugOutput`, `WinAppRunClean`, `EnableWinAppRunSupport`.

Agents still use `scripts/windows/*.ps1` because they must:

1. Stop `ChurchPresenter` first (running package locks AppX copy)
2. Build with `-p:Platform=x64`
3. Write `.agent-logs/last-run.json` for MCP / `winapp ui`
4. Default to `--detach --json`

Do not set `EnableWinAppRunSupport` to false unless you are deliberately debugging unpackaged behavior (`-p WindowsPackageType=None` is **not** this product).

## Unregister

```powershell
winapp unregister --manifest apps/windows/ChurchPresenter/Package.appxmanifest
winapp unregister --force   # different project tree
```

Only development-mode registrations. Store/MSIX installs are never removed.

## Visual Studio

The debugging guide: if you already use VS with a packaging project, F5 already registers identity. That is a **human** workflow. Agents use scripts so the user and the agent share one binary and one PID file.

## Do not

- `winapp init` in this repository (manifest and WinApp SDK packages already exist)
- `create-debug-identity` for normal ChurchPresenter verification (sparse; not a full loose layout)
- MCP `launch_app` on `ChurchPresenter.exe`
- Assume Learn-only verbs (`winapp ui send-keys`, `winapp unregister --prune`, project-mode `winapp run`) exist until `winapp --help` lists them
