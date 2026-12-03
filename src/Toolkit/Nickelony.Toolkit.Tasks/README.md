# Nickelony.Toolkit.Tasks

**Tasks and problem matchers** for any application, in the
[`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family: a task runs a tool with variables such as
`${file}` and `${workspaceFolder}`, and matchers turn the lines of its output into problems with a file, a
place, a severity, and a code.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Tasks.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Tasks)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The model follows the `problemMatcher` and the tasks of Visual Studio Code, so a compiler whose output is the
only source of its diagnostics shows its errors in a list that navigates to their place. The package runs the
tool through
[`Nickelony.Toolkit.Subprocess`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Subprocess/Nickelony.Toolkit.Subprocess/README.md)
and names no editor.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Tasks --prerelease
```

```csharp
using System.Text.RegularExpressions;
using Nickelony.Toolkit.Tasks;

var matcher = new ProblemMatcher
{
    Patterns = [new ProblemPattern { Regex = new Regex(@"^(?<file>.+)\((?<line>\d+),(?<column>\d+)\): (?<severity>\w+) (?<code>\w+): (?<message>.+)$") }],
};

var task = new TaskDefinition { Name = "compile", Command = "scriptc", ArgumentList = ["${file}"], Matchers = [matcher] };

TaskRunResult result = await new TaskRunner().RunAsync(
    new TaskRunRequest
    {
        Definition = task,
        Context = new TaskContext { WorkspaceFolderPath = projectFolder, FilePath = activeFile },
        ProblemsPublished = set => problemsPanel.Show(set.TaskName, set.Problems),
    },
    cancellationToken);
```

A multi-line pattern with a loop reads a tool that prints a file name once and then its problems:

```csharp
Patterns =
[
    new ProblemPattern { Regex = new Regex(@"^(?<file>\S.*)$") },
    new ProblemPattern { IsLoop = true, Regex = new Regex(@"^\s+(?<line>\d+):(?<column>\d+)\s+(?<severity>\w+)\s+(?<message>.+)$") },
]
```

## Remarks

- **Named groups need no mapping.** A group named `file`, `line`, `column`, `endLine`, `endColumn`,
  `severity`, `code`, or `message` is read as that field, and a `...Group` member of `ProblemPattern` names
  another group by name or number.
- **A set replaces the one before it.** `ProblemsPublished` receives the problems of a run when the tool
  exits, or of each cycle of a background task at its end line, so a host replaces the earlier problems of
  the task as a whole. A canceled run publishes no set at its end, so the problems that the host held before
  the cancellation stay, including the complete cycles of a background task.
- **A watch tool has cycles.** A `BackgroundPatternPair` names the begin and the end line of a pass, and a
  `TaskDefinition` with `IsBackground` publishes at each end line.
- **An undefined variable stops the run.** `RunAsync` returns `TaskRunOutcome.UnresolvedVariables` and starts
  nothing.
- **The callbacks run on thread-pool threads.** They run one at a time, and a host that touches a UI marshals
  to its UI thread.

The [tasks guide](https://github.com/Nickelony/Toolkit/blob/main/docs/TasksGuide.md) owns the matcher model,
the variables, and the background cycles.

## License

MIT © 2018-2026 Kewin Kupilas.
