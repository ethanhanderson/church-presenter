# ChurchPresenter

`README.md` has the goal, the layout, the build commands and the features that are out of scope. The app is the project in `apps/windows/ChurchPresenter`. Work goes on `master`. The tag `old-app` marks the last commit of the first app, which this one replaced.

## Decisions

- Use only dummy data, public-domain hymns and KJV text.
- The Edit page is the design reference for canvas pages.
- Keep the app on the system theme. Take colors from ThemeResource brushes. UI built in code applies a Style, because a brush that code looks up does not change with the theme.
- Ctrl+1 and Ctrl+2 switch pages. Do not give them another use.
- Do not add layers, projects or frameworks without a reason that the user gave.

## Check a change

- Publish to a folder outside the repo and start `ChurchPresenter.exe` there. A crash writes `crash.log` next to the exe.
- Drive the changed feature with `winapp ui`. `winapp ui screenshot` draws menus and flyouts wrong, so judge their colors from a real screen capture.
- After each commit that reaches `master`, run `apps/windows/Install-Local.ps1` from that commit. The app in the Start menu must always be the last commit.
