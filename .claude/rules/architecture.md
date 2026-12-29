# Architecture and code

"Layout" in `README.md` says what each folder holds. The class comments hold the contracts (`Requires:`, `Ensures:`). Read them before you change a class, and keep them true.

## Keep these true

- **Live state:** Change what the screens show only through the methods of `LiveState`, so that locks and history see each change.
- **Edits:** Each edit of content is one step in `UndoStack.Edit`. Changes from agents go through `Commands/Editor.cs`.
- **Saving:** `AppLibrary` finds what changed and saves it, so an edit needs no save call. Only `Storage` opens the database, and `Storage` uses no interface types.
- **Stored content:** The model classes are the file format. Do not change the number of a stored enum value. A renamed property needs `[JsonPropertyName]` with the old name. A new property that names other content needs a line in `ContentLinks.Visit`. A schema change needs a new migration; do not edit an old one.
- **Drawing:** Only `PlanBuilder` decides how something looks. It runs on the UI thread and makes a `FramePlan` of values that never change. Output threads read plans only, never the live state or XAML objects.
- **Agents:** Add a new kind of content to `Commands/Kinds.cs`, so that `cpres` can use it too.

## Conventions

- State classes derive from `Observable`. Pages use `x:Bind`, with functions in `Controls/Ui.cs` for colors and visibility. There is no MVVM package and no dependency injection.
- Split a large class by topic into partial files, as in `LiveState.Order.cs` and `ShowPage.Library.cs`.
- Put a test in the file of its area in `ChurchPresenter.Tests`. Use a library in a temp folder, not a mock. A test that opens `AppLibrary` or changes other shared state needs `[DoNotParallelize]`.
- Run one test class with `dotnet run -- --filter "ClassName~GroupTests"` in the test folder.
