# Official `winapp ui` (Microsoft CLI)

First-party UI Automation for any running Windows app, including WinUI 3. Docs: [UI Automation](https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/ui-automation) and [AI-assisted testing](https://learn.microsoft.com/windows/apps/develop/ai-assisted/testing).

Upstream skill: [winapp-ui-automation](https://github.com/microsoft/WinAppCli/blob/main/plugins/winapp/skills/winapp-ui-automation/SKILL.md).

ChurchPresenter wrapper (injects last-run PID as `-a`):

```powershell
pwsh -File scripts/windows/Invoke-WinAppUi.ps1 inspect --interactive
pwsh -File scripts/windows/Capture-ChurchPresenterScreenshot.ps1
pwsh -File scripts/windows/Capture-ChurchPresenterScreenshot.ps1 -CaptureScreen
pwsh -File scripts/windows/Capture-ChurchPresenterScreenshot.ps1 -Selector InspectorRotateQuarter
pwsh -File scripts/windows/Invoke-WinAppUi.ps1 invoke ShowSelectorItem
pwsh -File scripts/windows/Invoke-WinAppUi.ps1 status -Json
```

Equivalent raw:

```powershell
winapp ui inspect --interactive -a <pid-from-last-run.json>
```

## 0.3.2 commands (this machine)

`winapp ui --help` on 0.3.2 lists: `status`, `inspect`, `search`, `get-property`, `get-value`, `screenshot`, `invoke`, `click`, `set-value`, `focus`, `scroll-into-view`, `scroll`, `wait-for`, `list-windows`, `get-focused`.

Learn/main may also document `hover`, `drag`, `touch`, `pen`, `send-keys`, `record`, `yield`. Use them only if `winapp ui --help` shows them.

## Targeting

| Flag | Use |
|------|-----|
| `-a` / `--app` | Process name, window title, or **PID** (scripts pass PID) |
| `-w` / `--window` | HWND from `list-windows` — stable when titles change |

Prefer **AutomationId** when unique (ChurchPresenter shell ids like `ShowSelectorItem`). Otherwise use the slug from `inspect`/`search` (`btn-name-hash`). Plain text search is case-insensitive substring.

## Patterns that match this app

- **`invoke`** tries InvokePattern → TogglePattern → **SelectionItemPattern** → ExpandCollapsePattern. Use it for `SelectorBar` / `SelectorBarItem` tabs (same reason MCP uses `invoke_element`).
- **`click`** is mouse simulation for controls without invoke (column headers, some list items). Needs an unlocked interactive desktop.
- Prefer UIA-pattern verbs in automation (`inspect`, `search`, `invoke`, `set-value`, `wait-for`, `screenshot` without `--capture-screen`). Injection verbs fail with `no_interactive_desktop` on a locked session.

## Screenshots (primary visual path)

Use **`Capture-ChurchPresenterScreenshot.ps1`**, then **Read** the PNG it prints. Do not use WinApp MCP `take_screenshot*` as the default still (FlaUI/GDI is what has been failing: black frames, empty files, or Cursor’s HWND). Do not add Windows-MCP / Cursor Agent CLI computer-use for ChurchPresenter — they grab the desktop, not the packaged window, and they drop AutomationId control.

On winapp **0.3.2** (`winapp ui screenshot --help`):

| Flag | Use |
|------|-----|
| (default) | **Windows.Graphics.Capture** — DWM-composited surface; rounded corners; works while occluded. Fallback is PrintWindow. |
| `--focus` | Foreground the window first, keep WGC. Script: `-Focus`. |
| `--capture-screen` | Screen DC / BitBlt; includes flyouts/`ContentDialog` overlays; implies `--focus`; may include occluding windows (Cursor). Script: `-CaptureScreen`. |
| `<selector>` | Crop to an AutomationId / slug. Script: `-Selector`. |
| `-w` | HWND from `list-windows`. Script: `-WindowHwnd`. |
| `--json` / `-o` | Path + dimensions. The wrapper always writes under `.agent-logs/` unless `-Output` is set. |

If the wrapper exits 2 (`likelyBlank`), retry `-Focus`, then `-CaptureScreen` on an unlocked desktop.

## Other CLI notes

- **`list-windows`** then `-w` for file dialogs and extra output windows.
- Chain with **`;` not `&&`** in PowerShell (official: `&&` can deadlock on native stderr/ANSI).
- Set `$env:WINAPP_UI_WORKFLOW_ID` to a GUID for a multi-command workflow (`Invoke-WinAppUi.ps1` sets one per invocation). Call `winapp ui yield` when the CLI has it and you are done.

## WinUI 3 caveats (official)

- **`set-value` cannot write WinUI 3 `RichEditBox`** (Text pattern only). Type with `send-keys --via send-input` when present, else WinApp MCP `type_text` / `press_key`.
- Default `send-keys` post-message **does not reach windowless XAML**. Official guidance: `--via send-input` for WinUI 3, on an unlocked foreground desktop.
- File dialog filename box often has AutomationId `1148` — confirm with `inspect -w <hwnd> --interactive`.

## vs WinApp MCP

| | `winapp ui` | WinApp MCP (`winapp-mcp`) |
|--|-------------|---------------------------|
| Vendor | Microsoft | Third-party (`npx winapp-mcp`) |
| How agents call it | Shell / `Invoke-WinAppUi.ps1` | Cursor `CallMcpTool` |
| Launch ChurchPresenter | Never — attach to PID after `winapp run` | Never `launch_app` on the exe |
| Screenshots | **Primary** (`Capture-ChurchPresenterScreenshot.ps1` / WGC) | Last resort (`take_screenshot*`, FlaUI/GDI) |
| Debugger? | No | No |

Use one driver per flow to avoid fighting over focus. Both can run while `--debug-output` is attached because they are not debuggers.
