# Subprocess guide

`Nickelony.Toolkit.Subprocess` runs an external process to completion for compiler, formatter, linter, and
generator integration. This guide owns the batch-scoped design, the output-capture behavior, the request
validation, the outcome model, the handle lifetime, the options, the cancellation contract, the stop request of a
run that is canceled or times out, the child-process lifetime guard, and the read of the login-shell environment.

The package references no other package of this repository, so a host adopts process execution without an editor
or UI-framework dependency.

## Example

```csharp
IProcessRunner runner = new ProcessRunner();

ProcessRunResult result = await runner.RunAsync(
    new ProcessRunRequest
    {
        FileName = "dotnet",
        ArgumentList = ["--version"],
        RedirectStandardOutput = true,
        Timeout = TimeSpan.FromSeconds(10)
    },
    cancellationToken);

if (!result.Succeeded)
    Console.WriteLine($"{result.Outcome}, exit code {result.ExitCode}");
else if (result.StandardOutputTruncated)
    Console.WriteLine("The output was cut at the capture bound.");
else
    Console.WriteLine(result.StandardOutput);
```

`Succeeded` is `true` only for an `Exited` outcome with exit code 0, so a timeout, a cancellation, and a failing
exit code all take the first branch. [`SampleProcessRunner`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Processes/SampleProcessRunner.cs) runs the
command line of the sample settings through the runner.

## Batch-scoped by design

One request runs one process to a terminal outcome, and redirected standard output and error are drained while
it runs, so output larger than the operating-system pipe buffer cannot block the run. A run feeds its child a
fixed text or closes its input, as [Standard input](#standard-input) says, and a host reads output lines while the
run goes on, as [Streamed output](#streamed-output) says. A conversation with the child, where the host answers
what it reads, is out of scope.

## Output capture

Capture is bounded and can fail. After the exit is observed, the capture waits a bounded grace period for the
pipes to close. It reports the text as unavailable when a descendant keeps them open or the capture fails,
including a configured encoding that rejects a captured byte sequence. A host that runs a tool which starts
detached descendants sets `KillDescendantsWithRun` so the descendants end first, as
[Ending descendants with a run](#ending-descendants-with-a-run) describes.

A byte-order mark at the start of a redirected stream is not part of the captured text. The reader that the
runtime attaches to the pipe consumes the mark and decodes with the encoding the mark names, so a UTF-8 or
UTF-16 mark wins over the configured `StandardOutputEncoding` or `StandardErrorEncoding`, and the text never
starts with U+FEFF.

Each stream is bounded by default, so a tool that floods its output cannot grow the capture without limit.
`MaxCapturedCharactersPerStream` sets the bound and `null` removes it. The bound applies while the process
runs: the excess is discarded, the pipe keeps being drained, the process keeps running, and
`StandardOutputTruncated` or `StandardErrorTruncated` reports that the text is incomplete. A host that runs a tool
whose output can pass the default and needs all of it removes the bound.

Each redirected stream is drained until the child closes it, so a quiet child keeps its drain pending while the process runs.
The runtime's redirected pipes are synchronous, so each pending drain parks one thread-pool thread for as long
as the child is quiet. A host that runs many quiet children at once pays for those threads.

## Streamed output

A host that wants the output of a long run before it ends sets `StandardOutputLineReceived` or
`StandardErrorLineReceived` on the request. Each receives one line at a time and in order, without its terminator,
on a thread-pool thread, and the text after the last terminator arrives when the stream closes:

```csharp
var request = new ProcessRunRequest
{
    FileName = "dotnet",
    ArgumentList = ["build"],
    RedirectStandardOutput = true,
    StandardOutputLineReceived = line => progress.Report(line),
};
```

- The callback sees every line, including the ones the capture bound discards, and the result captures as before.
- The pipe is drained on the thread that calls the callback, so a slow callback slows the child down.
- A callback that throws ends the callbacks of that stream and does not stop the run or the capture.
- A line past the length the member documents arrives in pieces, so a stream without line terminators cannot grow
  the buffer without bound.

## Standard input

A child that does not get a redirected input inherits the input of the host, so a child that reads its input
waits for the user and a run without a timeout never ends. `CloseStandardInput` closes the input when the child
starts, and `StandardInput` writes a text to it and then closes it. A request that sets neither inherits the input.
The text is sent as UTF-8 without a byte-order mark, a child that exits before it reads the text does not fail the
run, and a shell launch cannot redirect the input, so the runner rejects it.

## Ending descendants with a run

A tool can start a descendant that outlives it and keeps the redirected pipes open, so the run reports its output as
unavailable and the descendant runs on. A canceled or timed-out run ends the process tree by default, as
[Stopping a run](#stopping-a-run) describes, and a run whose process exits normally leaves its descendants running
unless `ProcessRunnerOptions.KillDescendantsWithRun` is set:

```csharp
var runner = new ProcessRunner(new ProcessRunnerOptions { KillDescendantsWithRun = true });
```

On Windows the runner puts each process of `Run` and `RunAsync` in a job object of its own and releases the job once the
process has exited or been terminated, before it reads the output. The operating system then ends every descendant that
the process started after the assignment, so the pipes close and the capture completes. A descendant therefore loses
output it would still have written.

- A server that the tool starts and shares with other clients ends too, such as the compiler server and the build
  nodes of `dotnet build`, together with any compilation of another client in progress. A host turns off node reuse
  and shared compilation for such a tool, or leaves the option off.
- The option does not apply to `Start`, whose caller drives the lifetime.
- A descendant that the process started before the runner assigned it to the job is not in the job.
- The run proceeds without the job when the operating system refuses the assignment.
- The job also ends a process whose termination the run could not confirm.
- On other platforms the option has no effect.

## Request validation

The runner throws `ArgumentException` for these combinations before it launches anything:

- shell execution with redirection or environment overrides,
- both argument shapes set (`RawArguments` and `ArgumentList`),
- an encoding without the matching redirection.

## Outcomes

A run reports how it ended as one `ProcessRunOutcome` value on its `ProcessRunResult`, not as correlated flags:

| Outcome | Meaning |
| --- | --- |
| `NoProcessHandle` | No process was produced to wait for. Shell execution can start the target without returning a handle. |
| `CanceledBeforeStart` | The token was already canceled when the run was requested, or was canceled by the time a launch that returned no handle completed. |
| `Exited` | The process exited and the exit was observed. |
| `TimedOut` | The timeout ended the wait, and termination was attempted. |
| `Canceled` | Cancellation ended the wait. The process was asked to stop and terminated unless it exited within the stop grace period, and `StoppedGracefully` tells which. |
| `StartFailed` | The operating system refused to start the process, and nothing was launched. `Exception` holds the `Win32Exception`. |

`ExitCode` is `null` when the exit was not observed. `Unknown` is the zero value, so a result built without an outcome
never reads as a run that ended; no run ends as it.

`ProcessRunOutcome`, `ChildProcessBindOutcome` and `LoginShellEnvironmentOutcome` can grow, so a host that switches over
one keeps a default branch. For a run, that branch assumes that the process did not exit normally, and reads `Exception`
and `Succeeded` for the rest.

A `Win32Exception` from the start, such as a missing executable or working directory or a denied access, is a result
and not an exception, so a host reads `Outcome` and `Exception` instead of wrapping the call in a `try`. Every other
start failure throws: `InvalidOperationException` when the process API rejects the start settings as misuse or
cannot wait on the started process, and `PlatformNotSupportedException` when the platform cannot start processes.
`IProcessLauncher.Start` throws the `Win32Exception`, because it has no result to put it in.

`Run` and `RunAsync` dispose the process handle before they return, and disposal does not terminate the process.
A `TimedOut` or `Canceled` run whose termination was not confirmed within the kill-confirmation grace period can
therefore leave the process running. Such a result reports its `ProcessId` and carries no exit code and no
captured output.

## Driving the lifetime

`IProcessLauncher.Start` returns an `IProcessHandle` for a caller that drives the process itself. It throws
`ArgumentException` for shell execution, because a shell launch produces no process handle, and disposing the handle
does not terminate the process. `ProcessRunner` implements `IProcessLauncher` beside `IProcessRunner`, so a consumer
that only waits for an outcome types against `IProcessRunner` and its fake needs no handle.

A fake writes `RunAsync` alone: `Run` has a default body that blocks the calling thread on it, and `ProcessRunner`
implements `Run` itself. An implementation whose `RunAsync` resumes on the context of the caller, such as an `await`
without `ConfigureAwait(false)`, deadlocks when `Run` is called on a UI thread through that body, so a decorator
forwards `Run` to the `Run` of the runner it wraps.

## Ending a child with its parent

A crashed host leaves its helper processes running. `IChildProcessLifetimeGuard.Bind` takes a started `Process` and
binds it to a mechanism that ends it with its parent, and `PlatformChildProcessGuard.Instance` is the guard of the
current platform:

```csharp
using System.Diagnostics;

Process helper = Process.Start("my-helper.exe")!;
ChildProcessBindResult binding = PlatformChildProcessGuard.Instance.Bind(helper);

if (binding.Outcome == ChildProcessBindOutcome.Failed)
    Console.WriteLine($"The helper is not guarded: {binding.Message}");
```

On Windows the guard assigns the process to one kill-on-close job object that every caller of the process shares and
nothing disposes, so the operating system ends every bound child when the host exits. The job object is the
`KillOnCloseJobObject` of `Nickelony.Toolkit.Subprocess.Windows`, which `Nickelony.Toolkit.Subprocess` brings; a
host that manages a job of its own takes that package alone.

A descendant that the child started before `Bind` ran is not in the job and outlives the host, which a launcher child such
as `cmd.exe` can cause. Every other platform has no kernel-level guard in this package, so there
`PlatformChildProcessGuard.Instance` is a no-op, and only a graceful shutdown and `Process.Kill` end a child.

`PlatformChildProcessGuard.WithWatchdog` is the opt-in guard of Linux and macOS. On Windows it is the job object, the same
guard as `PlatformChildProcessGuard.Instance`. On Linux and macOS it starts a watchdog shell beside each bound child, and
the watchdog polls once a second for the host process. When the host is gone, whether it crashed, was killed or exited,
the watchdog ends the child and the descendants of the child that `pgrep -P` reports. The guarantee is weaker than the
job object:

- A bind costs one process start.
- The watchdog identifies the host by process ID, so an ID that the operating system reuses within the poll interval
  defeats it.
- The watchdog identifies the child by process ID and start time, so a child that exited and whose ID another process
  reused is not ended with the host.
- The start time is the field of `/proc/<pid>/stat` on Linux and what `ps` prints on macOS, which has the resolution of
  a second.
- A reuse in the moment between the start of the child and the first lookup of its start time is not detected, and where
  neither source is readable the check falls back to the ID.
- The watchdog ignores the hang-up, interrupt, terminate and quit signals, so a signal to the process group or the
  terminal of the host ends the host, and the watchdog still ends the child. A kill signal sent to the whole group ends
  the watchdog with the host and the child.
- A descendant that left the tree of the child before the host was gone is not ended.
- On a system with no `pgrep -P`, only the child ends.
- On any other platform the guard reports `NotGuarded` and starts nothing.

```csharp
IChildProcessLifetimeGuard guard = PlatformChildProcessGuard.WithWatchdog;
```

A guard never throws and takes no logger, so the package needs no logging dependency. Its `ChildProcessBindResult`
carries the outcome and leaves the logging to the caller:

| Outcome | Meaning |
| --- | --- |
| `Bound` | The guard now ends the process with its parent. |
| `NotGuarded` | The guard applied nothing and nothing new went wrong: the platform has no guard, the guard was released, or its job could not be created on an earlier call, which reported that. |
| `Failed` | The guard tried and failed. `Message` names the step and carries the Win32 error code, and `Exception` holds the exception when one ended the attempt. |

`Unknown` is the zero value, so a result built without an outcome never reads as `Bound`; no attempt ends as it.

A failed assignment is a diagnostic and not a fault: the operating system refuses, for example, a process that has
already exited, and the process runs unguarded. A host that owns a container or a job of its own implements
`IChildProcessLifetimeGuard` instead. `ProcessRunner` binds no process to a guard, and `IProcessHandle` exposes no
`Process`, so a host that starts the process itself binds it.

## The login-shell environment

An application opened from the Finder or a desktop launcher gets the bare environment of the session, so its `PATH`
lacks the folders where a terminal finds `dotnet`, `git`, `node` and a language server. `ProcessRunner` searches the
`PATH` of the host process for a name without a folder, and never the `PATH` that a request sets in `EnvironmentVariables`.
A host therefore reads the environment of the login shell once and applies it to its own process:

```csharp
if (LoginShellEnvironmentReader.IsNeeded)
{
    LoginShellEnvironmentResult result = await new LoginShellEnvironmentReader().ReadAsync(cancellationToken);

    if (result.Outcome is LoginShellEnvironmentOutcome.Read)
        result.ApplyToCurrentProcess();
    else
        logger.LogWarning("Login shell: {Outcome} {Errors}", result.Outcome, Mask(result.StandardError));
}
```

- **The read is a no-op where it has nothing to read.** `IsNeeded` is `false` on Windows, where a program starts with
  the whole environment of the user, and in a host started from a terminal, which has the environment of that
  shell. `ReadAsync` then answers `NotNeeded` without starting a process, so a host calls it on every platform.
- **The shell runs as a login and interactive shell.** That is the only way to run both the profile and the rc file,
  where most users set their `PATH`. The shell is `SHELL` where that names a file, and otherwise `/bin/zsh` on macOS,
  `/bin/bash` where it exists, or `/bin/sh`.
- **The shell writes its environment with `env -0` to a temporary file.** A value that spans lines survives, and a job
  that the profile leaves running holds no pipe of the read. The shell's output is discarded and its error stream goes
  to a file, which the result quotes from the start of a line when the read fails.
- **The shell sets no variable for itself.** `PWD`, `OLDPWD`, `SHLVL`, `TERM`, `TERM_PROGRAM`, `TERM_PROGRAM_VERSION`,
  `TERM_SESSION_ID`, `PS1`, `PS2`, `_` and an exported shell function are left out of `Variables`.
- **The profile can tell it runs without a terminal.** The read sets `VSCODE_RESOLVING_ENVIRONMENT` and
  `INTELLIJ_ENVIRONMENT_READER` to `1`, the markers that profiles already check to skip a multiplexer or a prompt.
- **`ApplyToCurrentProcess` merges `PATH`.** The entries of the shell come first, and the entries the process had that
  the shell lacks follow. Any other variable takes the value of the shell. The call is global to the process, so a host
  makes it once, before it starts a language server or a tool.
- **A slow or failing shell costs the host nothing else.** A read that exceeds `LoginShellEnvironmentOptions.Timeout`
  (ten seconds) ends as `TimedOut`, a shell that fails or writes nothing as `Failed`, and the host keeps its environment.
  The error text can echo a secret that a profile exports, so a host masks it before it logs it.

## Options

`ProcessRunnerOptions` holds the stop, kill-confirmation and output-drain grace periods, the per-stream
capture bound and `KillDescendantsWithRun`, and the type documents their defaults and the cost of a shorter period.

A host that mixes a fast linter with a slow compiler keeps one runner and sets `StopGracePeriod`,
`KillConfirmationGracePeriod` or `OutputDrainGracePeriod` on the request of the run that needs another period. The member
replaces the period of the runner for `Run` and `RunAsync`, and a handle from `Start` is driven by the caller.

## Cancellation

Cancellation is an outcome, not an exception. An already-canceled token yields `CanceledBeforeStart` without
launching anything. A token canceled while the runner waits yields `Canceled`, and an elapsed timeout yields
`TimedOut`. Both end the same way, as [Stopping a run](#stopping-a-run) says. After either, the stop request, the
kill confirmation and the output capture can add their grace periods before the call returns, so a call lasts at
most the timeout plus the stop, kill-confirmation and output-drain grace periods and the time of the stop request
itself. That is about a tenth of a second on Windows for each request ahead of it, up to one second in a host whose Ctrl+C
is disabled, and the listings of the processes on macOS.

## Stopping a run

A tool that is canceled by its user, as with Ctrl+C in a terminal, gets the chance to flush its output and remove its
temporary files. The runner gives it that chance first, for a cancellation and for a timeout alike, and terminates it
only when it does not take it:

1. The runner asks the process to stop, in the way the platform describes below.
2. It waits up to `StopGracePeriod` for the process to exit on its own.
3. When the process has not exited, or the request could not be delivered, it terminates the process and its
   descendants and confirms the exit within the kill-confirmation grace period.
4. When the process exited on its own, it still ends the descendants that the process left behind.

`ProcessRunResult.StoppedGracefully` is `true` when step 2 ended the run: the process exited on its own and its
`ExitCode` is the one it chose. For a terminated process it is `false`, and the exit code is the platform's code of a
terminated process. A host that shows "stopped" for the first and "terminated" for the second reads that one flag. The
run ends the tree either way on Windows, so an orphan that holds the redirected pipes cannot make the captured output unavailable.
On Linux and macOS it ends the descendants that existed at the stop request, and that is untested.

```csharp
var request = new ProcessRunRequest
{
    FileName = "dotnet",
    ArgumentList = ["build"],
    StopGracePeriod = TimeSpan.FromSeconds(10)
};

ProcessRunResult result = await runner.RunAsync(request, cancellationToken);

if (result.Outcome is ProcessRunOutcome.Canceled)
    Console.WriteLine(result.StoppedGracefully ? "Stopped by itself." : "Terminated.");
```

- **The default period is two seconds.** It is long enough for a compiler or a formatter to flush and clean up after
  Ctrl+C, and short enough that a canceled run in an editor still returns promptly when the tool ignores the request.
  A host with a slower shutdown raises it, on the options or on one request.
- **A zero period keeps the immediate termination.** The runner sends no request and terminates at once, for a
  cancellation and for a timeout.
- **A handle from `Start` stops nothing by itself.** Disposing it ends nothing. A caller that drives a handle calls
  `IProcessHandle.TryRequestStop` itself and decides how long to wait.
- **The guards are unchanged.** The job object and the watchdog end the tree when the host dies, whatever a run
  asked.

What the request reaches, and how the descendants end afterwards, depend on the platform:

| Platform | Process | The request | The descendants |
| --- | --- | --- | --- |
| Windows | A process with a window | `WM_CLOSE` to its main window and nothing else | Ended by the process API after the exit, which finds them by their parent |
| Windows | A console process | A Ctrl+C event on its console, which reaches every process on that console, its descendants included, from a host that has no console of its own | The same |
| Linux and macOS | Any process | `SIGTERM` to the launched process alone | Listed before the signal and ended after the exit, because an orphan leaves the tree |

`TryRequestStop` returns `false` when the platform cannot deliver the request, and the run terminates the process
without waiting.

### The Windows console

A Ctrl+C event reaches every process that shares the console it is generated on, and `GenerateConsoleCtrlEvent`
generates it on the console of the calling process. A host that sent it from its own console would send it to itself,
to the shell that started it and to every tool on that console, which is how a test host would end its own run.

The runner isolates the child instead. It attaches the host to the console of the child, generates the event there, and
detaches again, one request at a time, and it restores the standard handles of the host that the attach replaced. A
process can attach to one console only, so the step fails for a host that has a console of its own, and the runner then
sends nothing and terminates the child. A host with a window and no console, such as a WPF or Avalonia application, is the
host that can send it.

While the host is attached, the event reaches the child and the processes that share its console, such as a batch file
that waits at "Terminate batch job", and it reaches the host too. A handler that the host registers after the attach
answers every control type, whatever its count, while the host is attached, and a host with no console has no event of its
own in that time. The call stays attached until the handler answered the event of this call and then until no event has
reached the handler for about 100 ms, so an event that a process on the console forwards, such as a Ctrl+Break, or one that
the console dispatched late, lands while the host is attached. The wait is bounded at one second in total.

What this rests on is observed behavior that the operating system does not document, seen with the fake host of the tests:

- A handler that was registered before an attach, or at an earlier one, did not answer the events of a later attach, so the
  runner registers it again after every attach. That also takes away the console handlers the host had, such as
  `Console.CancelKeyPress` and the console lifetime of a generic host, and the first stop leaves them gone for the rest of
  the process. A host without a console has little to lose.
- A host that detached as soon as it had its own event ended in some runs, which the wait removed.
- The handler also answers every event for thirty seconds after the detach. That window assumes that a handler that stays
  registered answers an event that arrives after the detach, which the observation above says it did not. It is not
  verified to protect anything, and a Ctrl+C that a console the host allocates in that time sends is swallowed.

The risk that remains is suspected and was not reproduced. An event that the console dispatches to the host later than the
wait would find the default handler after the detach and end the host, with its unsaved documents. It is narrow, because
the console dispatches the events of one generation within microseconds, and only a thread that waits on the loader lock,
or a debugger, could hold one back. A helper process that attaches and sends, so that the host never attaches, would remove
it.

- **Set `CreateNoWindow = true` for a graceful stop.** A console child with a visible console window gets no Ctrl+C, because
  closing that window ends the host whatever a handler answers, and the runner terminates it after it tried the window of
  the process. The check sees an ordinary console window. It may not see a tab of a terminal application, and the runner
  does not try to detect one.
- A child that the host started with `CreateNoWindow` has a console of its own with no window, so the event reaches that
  child and its descendants only.
- Under a debugger the runner sends nothing, because a debugger intercepts a control event before the handlers of the
  process, and it terminates the child as it does with a zero period.
- A host whose Ctrl+C is disabled, whether it disabled it itself or inherited that from the process that started it,
  passes the state to the children it starts, and a child ignores the event. The host never receives its own event
  either, so each stop of such a host stays attached for the whole second before the run ends by termination after the
  period.
- A process that the runner starts while a stop has the host attached waits for the stop, except a shell launch, which
  gives a console target a console of its own. A process that the host starts outside the runner is exposed to that.
- A console application sets `StopGracePeriod` to zero, or accepts that its runs end by termination.

### Linux and macOS

`SIGTERM` is what a service manager sends, and some tools answer it differently from the `SIGINT` of Ctrl+C: Python runs
its `finally` blocks on the interrupt and not on an unhandled terminate. The runner does not choose another signal.

A process that ends itself leaves its children to another parent, and no tree walk finds them then. The runner therefore
lists the descendants of the process, by identifier and start time, before it sends the signal, and after the exit it
ends them the way the process API of .NET ends a tree: it stops each entry that is still the same process, parents first,
lists the descendants again for the children that appeared in the meantime, and then kills them all. A listing that fails
ends the rounds, and every process that was stopped is killed. On Linux the list comes from `/proc`. On macOS it comes from
one call of `ps` per listing, which is one for the stop request and up to four for the end, with `LC_ALL=C` and
`TZ=UTC`; whether `ps` honors `TZ` for the start time is unverified.

The listing is taken once, when the stop is requested, so a child that the process forks later during the grace period
and leaves behind is not seen. This path has not run on Linux or macOS yet, so the end of the descendants there is
untested.
