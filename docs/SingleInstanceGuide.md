# Single-instance guide

`Nickelony.Toolkit.SingleInstance` lets one instance of a desktop application own a name and lets every later
instance hand its command line to the owner and exit. The usual Windows solution is a window message, which no other
platform has, so the package uses a per-user lock and a per-user pipe and runs the same code on Windows, Linux and
macOS. This guide owns the ownership rule, the protocol and the outcomes. The pipe comes from
`Nickelony.Toolkit.UserPipes`.

## Example

```csharp
using Nickelony.Toolkit.SingleInstance;

bool isOwner = SingleInstanceGate.TryAcquire(
    "tomb-editor",
    out SingleInstanceGate? gate,
    handleArguments: arguments => OpenFiles(arguments),
    dispatcher: uiDispatcher);

if (!isOwner)
{
    SingleInstanceSendOutcome outcome = await SingleInstanceGate.SendAsync("tomb-editor", args);

    if (outcome is SingleInstanceSendOutcome.Delivered)
        return;
}

using (gate)
    RunApplication();
```

## Ownership

`TryAcquire` takes an exclusive lock on a file named for the application and the current user. The first instance
that gets the lock is the owner, and it creates the pipe before `TryAcquire` returns.

- **The lock dies with the process.** The operating system releases it when the owner exits or crashes, so a stale
  lock never keeps the next start out.
- **The lock file sits in a folder of the user.** The folder is `Nickelony.Toolkit.SingleInstance` below
  `$XDG_RUNTIME_DIR` when the variable is set on Unix, and below the local application data folder otherwise. On Unix
  the gate creates the folder with mode 0700 and the file with mode 0600, so no other user can hold the name or plant a
  file of that name.
- **A folder or file of another user is refused.** Only the owner of a file can change its mode, so a folder or lock
  file whose mode the gate cannot set belongs to another user. `TryAcquire` then throws `UnauthorizedAccessException`
  with the path, and it throws the same exception when the user has no home folder.
- **Another user has a lock and a pipe of its own.** The name holds a tag of the user.
- **A name that another process of the user already serves is not taken.** The instance is then a later instance
  whatever the lock said.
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
| `Unavailable` | No owner answered within a few seconds. The later instance can call `TryAcquire` again. |
| `Failed` | The connection broke or the owner refused the message. |
| `Canceled` | The token canceled the hand-over. |

- **A message is bounded.** It holds at most `SingleInstanceGate.MaxArgumentCount` arguments of
  `SingleInstanceGate.MaxArgumentBytes` bytes each. `SendAsync` rejects a larger one, and the owner refuses it before
  it allocates.
- **The handler runs once per message, in order, and never twice at once.** It runs on the dispatcher thread when
  `TryAcquire` got a dispatcher and on a thread-pool thread otherwise, and an exception it throws goes to the fault
  report.
- **The acknowledgment does not wait for the handler.** The owner writes the byte once the handler is posted, so a
  slow handler never turns a delivered hand-over into `Unavailable`, and a message that arrives meanwhile waits its turn.
- **A client that does not close its end is dropped.** On Windows the owner waits a bounded time for the client to
  read the acknowledgment and close, because a server that closes first discards what the client has not read.
