# Tasks guide

`Nickelony.Toolkit.Tasks` runs a tool as a task and turns its output into problems, so the errors of a build,
a check, or a script compiler reach the user as a list that navigates to their place. A **task** names a
command with its arguments, folder, and environment. A **problem matcher** describes how each line of the
output becomes a problem with a file, a place, a severity, and a code, as the `problemMatcher` of Visual
Studio Code does. This guide owns the matcher model, the variables, the run, and the cycles of a background
task.

The package references `Nickelony.Toolkit.Subprocess`, `Nickelony.Toolkit.LocalPaths`, and
`Nickelony.Toolkit.AsyncCoordination`, and no UI framework and no editor package, so an application with no
code editor can use it alone.

## Example

A task with one matcher runs a script compiler on the active file and shows the problems it prints:

```csharp
using System.Text.RegularExpressions;
using Nickelony.Toolkit.Tasks;

var matcher = new ProblemMatcher
{
    Patterns =
    [
        new ProblemPattern
        {
            Regex = new Regex(@"^(?<file>.+)\((?<line>\d+),(?<column>\d+)\): (?<severity>\w+) (?<code>\w+): (?<message>.+)$"),
        },
    ],
};

var task = new TaskDefinition { Name = "compile", Command = "scriptc", ArgumentList = ["${file}"], Matchers = [matcher] };

TaskRunResult result = await new TaskRunner().RunAsync(
    new TaskRunRequest
    {
        Definition = task,
        Context = new TaskContext { WorkspaceFolderPath = projectFolder, FilePath = activeFile },
        OutputLineReceived = line => outputPanel.Append(line),
        ProblemsPublished = set => problemsPanel.Show(set.TaskName, set.Problems),
    },
    cancellationToken);
```

A tool that prints `lib/util.lua(2,3): error LUA1: unexpected symbol` gives one `ProblemMatch` with the
severity `Error`, the code `LUA1`, the line 2, the column 3, and the full path of `lib/util.lua` below the
working directory.

## Problem matchers

A `ProblemMatcher` is a description, so one instance serves any number of runs. It holds the `Patterns` that
read the lines of one problem, the `DefaultSeverity`, the `FileLocation` rule, and the `BaseDirectory` of its
file names, with an optional `Background` pair for a watch tool.

- **A group holds a field.** A `ProblemPattern` carries a regular expression, and a `...Group` member such as
  `FileGroup` or `MessageGroup` gives the name or the number of the group that holds a field of the problem.
- **Named groups need no mapping.** A member left `null` reads the group named `file`, `line`, `column`,
  `endLine`, `endColumn`, `severity`, `code`, or `message`, so a regular expression with those names needs no
  other setting.
- **A group that took no text sets nothing.** A group that did not take part in the match, or captured only
  white space, leaves its field `null`, and a captured value is trimmed.
- **The message is required.** A matcher rejects a pattern list in which no pattern holds the message, and a
  group reference that names a group the expression lacks, when it is constructed, so a mistake shows before a
  line arrives.
- **Numbers are positive.** A line or a column that is not a positive integer is absent, because a tool that
  prints `0` means that it does not know. A line and a column are one-based as the tool printed them, and a
  column counts UTF-16 code units.
- **A slow line is no match.** A match that exceeds the timeout of the regular expression counts as a line
  that does not match, so a pattern that backtracks badly never stops a run.
- **The severity is a word.** The matcher maps the words of the table below to a `ProblemSeverity`, ignoring
  case, and a missing or unknown word uses `DefaultSeverity`, which is `Error` unless the matcher says
  otherwise.

| `ProblemSeverity` | Words, ignoring case |
| --- | --- |
| `Error` | `error`, `err`, `fatal`, `fatal error`, `e` |
| `Warning` | `warning`, `warn`, `w` |
| `Information` | `info`, `information`, `note`, `hint`, `message`, `i` |

### Multi-line patterns

A tool that prints a file name once and then each problem of the file needs two patterns, with `IsLoop` on the
second. A tool that prints the parts of one problem on consecutive lines needs one pattern for each line:

```csharp
// a.lua
//   3:5  error  Unexpected global  no-global
//   7:1  warning  Missing comment  comment
Patterns =
[
    new ProblemPattern { Regex = new Regex(@"^(?<file>\S.*)$") },
    new ProblemPattern { IsLoop = true, Regex = new Regex(@"^\s+(?<line>\d+):(?<column>\d+)\s+(?<severity>\w+)\s+(?<message>.+?)\s{2,}(?<code>\S+)$") },
]
```

- **The last pattern completes the problem.** The earlier patterns capture fields, and the problem holds the union of
  the fields, a later pattern replacing a field of an earlier one.
- **A loop repeats the last pattern.** Each line that matches it completes one more problem with the fields of the earlier
  patterns, until a line does not match. Only the last of two or more patterns may loop.
- **A line that breaks a sequence starts the next one.** The matcher drops what the sequence captured and
  tries the same line against the first pattern, so a header after the problems of a file starts the next
  file. A problem line with no header before it is ignored.

### File names

The `FileLocation` rule decides how the file name that the tool printed becomes a full path. `BaseDirectory` is the folder
a relative name is relative to, and a matcher without one takes the working directory of its task.

| `ProblemFileLocationMode` | A name that is fully qualified | A name that is not |
| --- | --- | --- |
| `Absolute` | normalized as it is | names no file |
| `Relative` | normalized as it is | joined to the folder, after any leading separator is dropped |
| `AutoDetect` | used when the file exists | joined to the folder; when neither candidate exists, the first one that can be formed |

`AutoDetect` is the default. It tests the file system, so a name that opens with a separator, as a path relative to the
project root, still finds its file below the folder. A name that forms no path leaves `ProblemMatch.FilePath` `null`.

## Variables

The command, each argument, the working directory, each value of the environment, and the `BaseDirectory` of a
matcher may hold variables, written `${name}`. `TaskRunner` expands them with the `TaskContext` of the
request, and `TaskVariableExpander.Expand` expands any string the same way and returns a
`TaskVariableExpansion` that lists the names nothing defined.

| Variable | Value |
| --- | --- |
| `workspaceFolder`, `workspaceFolderBasename` | `TaskContext.WorkspaceFolderPath` and its last name |
| `file`, `fileDirname`, `fileBasename`, `fileBasenameNoExtension`, `fileExtname` | `TaskContext.FilePath` and its parts |
| `relativeFile` | the file relative to the workspace folder, which needs both |
| `pathSeparator` | the directory separator of the platform |
| `env:NAME` | the environment variable, from `TaskContext.EnvironmentVariables` or else the process; empty when it is not defined |
| any name in `TaskContext.Variables` | the value of the host, which wins over the variables above |

> [!WARNING]
> An unresolved variable stops the run. A variable whose source the context lacks, such as `${file}` with no
> active file, makes `RunAsync` return `TaskRunOutcome.UnresolvedVariables` with the names in
> `UnresolvedVariables`, and nothing starts. `${env:NAME}` never stops the run: it expands to an empty string when
> the environment does not define the variable.

- **A value is used as it stands.** The value of a variable is not expanded again, and a `${` with no closing brace is text.
- **The host adds variables.** A name may hold a colon, so `Variables["config:tabSize"]` supplies `${config:tabSize}`.

## Running a task

`TaskRunner.RunAsync` expands the variables, starts the tool through an `IProcessRunner` with both output streams
redirected and the input closed, and reads every line through the matchers while the tool runs. The working directory
is the one the task names, or else the workspace folder of the context, or else the folder of the host.

- **The callbacks run on the thread pool, one at a time.** `OutputLineReceived` runs on the thread that drains a
  stream, and `ProblemsPublished` runs there for each cycle of a background task and on the thread that ends the
  run for any other task. A lock keeps the lines of standard output and standard error in one order, so a callback
  never runs twice at once.
- **A callback returns promptly.** The run waits for it, because the thread that calls it drains the pipe or ends
  the run, and a callback that touches the UI marshals to the UI thread.
- **A callback that throws does not stop the run.** Its exception goes to the `reportFault` that the runner
  was constructed with, which runs on the thread of the callback and one call at a time, so it returns promptly and
  marshals to the UI thread itself.
- **A run that ends publishes the problems.** A task that is not a background task publishes one
  `TaskProblemSet` when the tool exits, whatever its exit code is, and an empty set when it found nothing.
- **A set replaces the earlier one.** A host that lists problems replaces the earlier problems of `TaskName`
  with the set as a whole, so a fixed problem disappears.
- **The result says how it ended.** `TaskRunResult.Outcome` is a `TaskRunOutcome`: `Exited` with an
  `ExitCode`, `Canceled`, `StartFailed` with the `Exception`, or `UnresolvedVariables`. `Problems` holds the
  last set the run published.
- **A background task needs its cycle patterns.** `RunAsync` rejects, with an `ArgumentException`, a
  `TaskDefinition` whose `IsBackground` is set when no matcher has a `Background` pair, before anything starts.

> [!WARNING]
> A canceled run publishes no set at its end, because the output it read is incomplete, so the problems that
> the host held before the cancellation stay, including the complete cycles that a background task published.
> A start that fails publishes nothing either.

### Background tasks

A watch tool never exits, so its output brackets each pass with a begin line and an end line. A matcher names
them in a `BackgroundPatternPair`, and a `TaskDefinition` with `IsBackground` set reads its output in cycles:

```csharp
Background = new BackgroundPatternPair
{
    Begin = new Regex(@"^\[watch\] start"),
    End = new Regex(@"^\[watch\] end"),
}
```

- **An end line publishes the cycle.** The set of one cycle replaces the set of the cycle before it, so a pass that finds
  nothing clears the task.
- **A begin line starts a cycle over.** The problems of an abandoned cycle and the state of the multi-line patterns are
  dropped. A marker line holds no problem, and an end line with no cycle open is ignored.
- **Lines before the first begin line are not read.** `ActiveOnStart` opens a cycle when the tool starts, for a tool that
  prints no begin line before its first pass.
- **The open cycle is dropped when the run ends.** A host stops a background task by canceling its token, and the problems
  of the last complete cycle stay.

## Reading output without running a tool

A host that compiles in its own process reads the lines itself. `ProblemMatcher.FindProblems` reads a whole output, and
`CreateSession` returns a `ProblemMatchSession` that reads one line at a time and holds the state of the patterns between
two lines. A session serves one run and is not safe for several threads.

```csharp
foreach (ProblemMatch problem in matcher.FindProblems(compilerOutput.Split('\n'), projectFolder))
    Console.WriteLine($"{problem.Severity} {problem.FilePath}:{problem.LineNumber} {problem.Message}");
```

## The editor bridge

The records of the package name no editor type. `Nickelony.CodeKit.Editor.Tasks` files a `TaskProblemSet` in the
`ProblemTracker` of the editor, so the problems of a task group by source and file beside the diagnostics of a language
server, and each set replaces the earlier problems of its task. The [editor problems and diff guide](EditorProblemsAndDiffGuide.md#problems-of-a-task)
describes the call and what a line and a column become.
