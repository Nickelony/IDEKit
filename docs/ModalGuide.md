# Modal guide

`Nickelony.Toolkit.Modal` is the contract of a modal surface: the keys a button answers, where a modal shows, the
session that carries its answer, and how the modal ended. It has no UI dependency, so a view model or a service
names these types with no engine reference, and the [message box](MessageBoxGuide.md) takes its keys from it.

## Example

```csharp
using Nickelony.Toolkit.Modal;

// The content completes the session with an answer. A host that closes the surface by itself dismisses it.
var session = new ModalSession<bool>(dismissedResult: false);

session.Ended += (_, _) => Console.WriteLine($"The modal ended: {session.Outcome}.");

session.TryComplete(true);      // The modal ended: Completed.
session.TryDismiss();           // false: the session had ended already.

bool confirmed = await session.Result;
```

## One session, one answer

A `ModalSession<TResult>` ends once. The first call of `TryComplete` or `TryDismiss` sets `Result` and `Outcome`,
raises `Ended` and wins over every later call.

- **The content completes the session.** `TryComplete` carries the answer of a button, or of any other control of
  the content, and returns `false` when the session had ended already.
- **The host dismisses the session.** `TryDismiss` ends it with the `dismissedResult` that the session was created
  with, which is the answer of a window closed by its close button before the content answered.
- **`Ended` closes the surface.** The host that shows the modal closes its window or removes its layer when the
  event is raised, so a button that completes the session needs no reference to the surface.
- **`Outcome` tells an answer from a close.** `ModalOutcome.Completed` means the content answered, and
  `ModalOutcome.Dismissed` means the surface closed first. The value is `ModalOutcome.Unknown` while the session is open.

## Roles

`ModalButtonRoles` names the keys that a button answers, and a modal answers by those roles whether it shows in a
window or as a layer.

| Role | The button answers |
| --- | --- |
| `Default` | Enter. |
| `Cancel` | Escape and the close button of the window. |
| `Default` and `Cancel` | Both, as the only button of a notice does. |
| `None` | No key; the button answers a click only. |

## Presentation

`ModalPresentationMode` selects where the modal shows.

| Mode | The modal shows |
| --- | --- |
| `Automatic` | In a window where the application has windows, and as a layer where it has none. |
| `Window` | In a window of the operating system. |
| `Overlay` | In the layer of the owner window that sits above its content, which dims the owner behind it. |
