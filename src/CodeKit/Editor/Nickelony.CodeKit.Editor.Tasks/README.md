# Nickelony.CodeKit.Editor.Tasks

**The problems of a task in the problems list of an editor**, in the [`Nickelony.CodeKit`](https://github.com/Nickelony/Toolkit) family: the problems that one run of a task found replace the earlier problems of that task in a `ProblemTracker` as a whole.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.Editor.Tasks.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.Editor.Tasks)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package references `Nickelony.CodeKit.Editor` and [`Nickelony.Toolkit.Tasks`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Nickelony.Toolkit.Tasks/README.md), and no UI framework. The records of the tasks package name no editor type, so this package is the one place that knows both.

## Getting started

```sh
dotnet add package Nickelony.CodeKit.Editor.Tasks --prerelease
```

```csharp
using Nickelony.CodeKit.Editor.Problems;
using Nickelony.CodeKit.Editor.Tasks;
using Nickelony.Toolkit.Tasks;

var tracker = new ProblemTracker();

TaskRunResult result = await new TaskRunner().RunAsync(
    new TaskRunRequest { Definition = compileTask, ProblemsPublished = problems => tracker.SetTaskProblems(problems) },
    cancellationToken);
```

## Remarks

- **The task name is the source.** A set replaces every problem of that source, so a problem the tool stops reporting disappears, and an empty set clears the task.
- **The problems live beside those of a document.** `SetTaskProblems` replaces no problem that `SetDocumentProblems` set, so a build and a language server can both report on one file.
- **A line and a column become zero-based.** A problem with no file lists under the task name.
- **The callback runs on the pool.** A host that lists the groups in a UI posts the call to its UI thread.

The [editor problems and diff guide](https://github.com/Nickelony/Toolkit/blob/main/docs/EditorProblemsAndDiffGuide.md#problems-of-a-task) owns the conversion.

## License

MIT © 2018-2026 Kewin Kupilas.
