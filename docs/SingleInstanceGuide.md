# Single-instance guide

`Nickelony.Toolkit.SingleInstance` lets one instance of a desktop application own a name and lets every later
instance hand its command line to the owner and exit. The usual Windows solution is a window message, which no other
platform has, so the package uses a per-user lock and a per-user pipe and runs the same code on Windows, Linux and
macOS. This guide owns the ownership rule, the protocol, the outcomes and the request to close that an updater sends.
The pipe comes from `Nickelony.Toolkit.UserPipes`.

## Example

```csharp
using Nickelony.Toolkit.SingleInstance;

SingleInstanceAcquireResult acquired = SingleInstanceGate.Acquire(
    "tomb-editor",
    new SingleInstanceGateOptions
    {
        HandleArguments = arguments => OpenFiles(arguments),
        Dispatcher = uiDispatcher,
    });

if (acquired.Outcome is SingleInstanceAcquireOutcome.AlreadyOwned)
{
    SingleInstanceSendOutcome outcome = await SingleInstanceGate.SendAsync("tomb-editor", args);

    if (outcome is SingleInstanceSendOutcome.Delivered)
        return;
}

using (acquired.Gate)
    RunApplication();
```

## Ownership

`Acquire` takes an exclusive lock on a file named for the application and the current user. The first instance
that gets the lock is the owner, and it creates the pipe before `Acquire` returns. The result says how the attempt
ended:

| `SingleInstanceAcquireOutcome` | Meaning |
| --- | --- |
| `Owner` | This instance owns the name, and `Gate` holds the gate that the caller disposes when the application exits. |
| `AlreadyOwned` | Another instance owns the name, or a process that holds no lock of this user serves its pipe. The instance hands its command line over and exits. |
| `Unavailable` | The lock cannot be taken, and `Exception` holds the failure. The instance decides whether to start without the gate. |

A host that switches over the outcome keeps a default branch, because the enum can grow.

- **The lock dies with the process.** The operating system releases it when the owner exits or crashes, so a stale
  lock never keeps the next start out.
- **The lock file sits in a folder of the user.** The folder is `Nickelony.Toolkit.SingleInstance` below
  `$XDG_RUNTIME_DIR` when the variable is set on Unix, and below the local application data folder otherwise. On Unix
  the gate creates the folder with mode 0700 and the file with mode 0600, so no other user can hold the name or plant a
  file of that name.
- **A folder or file of another user is refused.** Only the owner of a file can change its mode, so a folder or lock
  file whose mode the gate cannot set belongs to another user. `Acquire` then ends as `Unavailable`, and `Exception` is an
  `UnauthorizedAccessException` with the path. The user who has no home folder gets the same outcome. A name that is
  not valid is the one failure that still throws, an `ArgumentException`.
- **Another user has a lock and a pipe of its own.** The name holds a tag of the user.
- **A name that another process already serves is not taken.** The instance ends as `AlreadyOwned` whatever the lock
  said, and `SendAsync` then reports a pipe of another user as `HeldByAnotherOwner`.
- **The caller disposes the gate.** Disposing the owner stops the listener and releases the lock.

### The pipe on Unix

On Linux and macOS the runtime implements the pipe as a Unix domain socket whose path is the temporary folder, the
prefix `CoreFxPipe_` and the pipe name. Two limits follow, and the gate cannot lift either of them:

- **The path of a socket is short.** The operating system caps it at 108 bytes on Linux and 104 bytes on macOS. The
  limit of 24 characters for an application name keeps the usual paths below it, but a long `TMPDIR` can still exceed it,
  and then the runtime fails to create the pipe.
- **The socket sits in the shared temporary folder.** The runtime refuses a peer that is another user, but another
  user can create a file of that name first, which keeps the owner from creating its pipe. A host that runs on a
  machine shared by several users sets `TMPDIR` to a folder of the user before its first instance starts.

## The hand-over

A later instance calls `SendAsync` with its arguments. The owner reads one message per connection, posts the handler,
and writes one byte back, and `SendAsync` ends as `Delivered` when it reads that byte.

| `SingleInstanceSendOutcome` | Meaning |
| --- | --- |
| `Delivered` | The owner received the arguments, queued its handler, and acknowledged them. |
| `Unavailable` | No owner answered within a few seconds. The later instance can call `Acquire` again. |
| `Failed` | The connection broke, the owner refused the message, or the integrity of the server could not be read. |
| `Canceled` | The token canceled the hand-over. |
| `HeldByAnotherOwner` | A pipe of the name belongs to another user, to an elevated process, or to a process of this user with a lower integrity level than this one trusts, so no owner this instance may reach runs. The instance can start without the gate. |

- **A server of low integrity reads nothing.** A process of low integrity of the same user can serve the name while
  no instance runs, and the arguments can name files. `SendAsync` reads the integrity label of the pipe after it
  connects and writes only to a server at medium integrity or above, or at the integrity of its own process, so it
  answers `HeldByAnotherOwner` for such a squatter, and an instance of low integrity still hands over to an owner of
  low integrity. A label that cannot be read, such as the label of a server that hung up at once, ends as `Failed`.
- **A message is bounded.** It holds at most `SingleInstanceGate.MaxArguments` arguments of
  `SingleInstanceGate.MaxArgumentBytes` bytes each. `SendAsync` rejects a larger one, and the owner refuses it before
  it allocates.
- **The handler runs once per message, in order, and never twice at once.** It runs on the dispatcher thread when
  the options carry a `Dispatcher` and on a thread-pool thread otherwise, and an exception it throws goes to the
  `ReportFault` hook.
- **The acknowledgment does not wait for the handler.** The owner writes the byte once the handler is posted, so a
  slow handler never turns a delivered hand-over into `Unavailable`, and a message that arrives meanwhile waits its turn.
- **A client that does not close its end is dropped.** On Windows the owner waits a bounded time for the client to
  read the acknowledgment and close, because a server that closes first discards what the client has not read.

## Asking the applications to close

An update that replaces the files of an install must not end the processes that run from them without a word. A process
that owns a name can also listen for a request to close, and a later process, such as the updater, asks every
application of the install:

```csharp
// In each application: answer after the work is saved or the user decided.
SingleInstanceAcquireResult acquired = SingleInstanceGate.Acquire(
    "tomb-editor",
    new SingleInstanceGateOptions
    {
        HandleCloseRequestAsync = async (reason, cancellationToken) =>
            await SaveOrAskAsync(reason, cancellationToken)
                ? SingleInstanceCloseDecision.Agree(exit: () => Application.Exit())
                : SingleInstanceCloseDecision.Refuse("level.prj2 has unsaved work"),
    });

// In the updater: ask all of them at once.
SingleInstanceCloseResult result = await SingleInstanceCloser.CloseAsync(
    new SingleInstanceCloseRequest { AppNames = ["tomb-editor", "tombide", "wadtool", "soundtool"], Reason = "Updating" });

if (!result.CanProceed)
    ShowOpenApplications(result.StillOpen);
```

Each `SingleInstanceCloseAnswer` of the result names an application and carries one of these outcomes:

| `SingleInstanceCloseOutcome` | Meaning |
| --- | --- |
| `NotRunning` | No process owns the name. |
| `Closed` | The application agreed and its process ended; the lock of the name was released. |
| `Refused` | The application refused; `Reason` says why when it did. |
| `StillRunning` | The application agreed and was still running when `ExitTimeout` ended. |
| `Unanswered` | A process owns the name and did not answer within `AnswerTimeout`. |
| `Unreachable` | A process owns the name and passes no handler, so it listens for no request. |
| `Failed` | The connection broke, the answer broke the protocol, or the lock of the name could not be probed. |
| `Canceled` | The token canceled the request. |

- **The close pipe is a pipe of its own.** A hand-over of a command line never waits behind a user who decides, and the
  handler runs for one request at a time.
- **The handler may take as long as the user does.** It runs on the dispatcher thread when the options carry a `Dispatcher`
  and on a thread-pool thread otherwise, and its token is canceled when the gate is disposed. `AnswerTimeout` bounds the wait of
  the requester, two minutes by default.
- **`Agree` carries the action that ends the application.** The gate runs it once, after the answer has left, so the requester
  reads the answer before the process ends. An agreement that nobody received, because the requester gave up, does not end the application.
- **A handler that throws refuses.** The exception message is the reason and the fault goes to `ReportFault`, because an
  application that cannot say whether it is safe to end must not be ended.
- **The requester waits for the lock to go.** `Closed` means the name is free, which is what an updater needs before it replaces
  the files. `NotRunning` is decided by a look at the lock without taking it; an instance that starts in that instant finds the
  lock taken and hands its command line to a pipe that nobody serves yet, so its hand-over ends as unavailable.
- **The reason is cut to 4,096 bytes of UTF-8,** as the answer's reason is.

The [application updates guide](ApplicationUpdatesGuide.md) walks through an update of an install with several executables.
