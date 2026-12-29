# ChurchPresenter

`README.md` states the goal, the layout and the known gaps. The app is one WinUI 3 project in `apps/windows/ChurchPresenter`. Work goes on `master`. The tag `old-app` marks the last commit of the first app, which this one replaced.

## Rules

- Use only dummy data, public-domain hymns and KJV text.
- Do not add SongSelect, CCLI reporting, Planning Center, MultiTracks, ProContent, Resi, Syphon, licensing, seats or activation.
- Keep the app on the system theme. Take colors from ThemeResource brushes. UI built in code applies a Style.
- Ctrl+1 and Ctrl+2 switch pages. Do not give them another use.
- The Edit page is the design reference for canvas pages.
- Warnings are errors. Fix the cause; do not suppress the warning.
- Do not add layers, projects or frameworks without a reason that the user gave.

## Build and check

1. Build: `dotnet build apps/windows/ChurchPresenter/ChurchPresenter.csproj -c Release -p:Platform=x64`.
2. Publish to a folder outside the repo, then start `ChurchPresenter.exe` there.
3. Drive the changed feature with `winapp ui` (UI Automation). Confirm that no `crash.log` appears next to the exe.
4. For visual changes, capture the window with `winapp ui screenshot` and read the image. Popups (menus, flyouts) can draw wrong in these captures.
