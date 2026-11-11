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

`TryAcquire` takes an exclusive lock on a file in the temporary folder, named for the application and the current
user. The first instance that gets the lock is the owner, and it creates the pipe before `TryAcquire` returns.

- **The lock dies with the process.** The operating system releases it when the owner exits or crashes, so a stale
  lock never keeps the next start out.
- **Another user has a lock and a pipe of its own.** The name holds a tag of the user.
- **A name that another process of the user already serves is not taken.** The instance is then a later instance
  whatever the lock said.
- **The caller disposes the gate.** Disposing the owner stops the listener and releases the lock.

## The hand-over

A later instance calls `SendAsync` with its arguments. The owner reads one message per connection, runs the handler,
and writes one byte back, and `SendAsync` ends as `Delivered` when it reads that byte.

| `SingleInstanceSendOutcome` | Meaning |
| --- | --- |
| `Delivered` | The owner received the arguments, ran or posted its handler, and acknowledged them. |
| `Unavailable` | No owner answered within a few seconds. The later instance can call `TryAcquire` again. |
| `Failed` | The connection broke or the owner refused the message. |
| `Canceled` | The token canceled the hand-over. |

- **A message is bounded.** It holds at most `SingleInstanceGate.MaxArgumentCount` arguments of
  `SingleInstanceGate.MaxArgumentBytes` bytes each. `SendAsync` rejects a larger one, and the owner refuses it before
  it allocates.
- **The handler runs once per message and never twice at once.** It runs on the dispatcher thread when
  `TryAcquire` got a dispatcher and on a thread-pool thread otherwise, and an exception it throws goes to the fault
  report.
