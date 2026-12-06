# Nickelony.Toolkit.Modal

**The contract of a modal surface** in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family: the keys a button answers, where a modal shows, the session that carries its answer, and how it ended.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Modal.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Modal)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package has no UI dependency and references no other package, so a view model or a service names its types with no engine reference. [`Nickelony.Toolkit.Modal.Wpf`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Modal/Nickelony.Toolkit.Modal.Wpf/README.md) and [`Nickelony.Toolkit.Modal.Avalonia`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Modal/Nickelony.Toolkit.Modal.Avalonia/README.md) show any content as a modal.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Modal --prerelease
```

```csharp
using Nickelony.Toolkit.Modal;

// The content completes the session with an answer, and the host that shows the modal dismisses it when the window closes by itself.
var session = new ModalSession<bool>(dismissedResult: false);

session.Ended += (_, _) => Console.WriteLine($"The modal ended: {session.Outcome}.");

session.TryComplete(true);      // The modal ended: Completed.
session.TryDismiss();           // false, because the session had ended already.

bool confirmed = await session.Completion;
```

## Remarks

- **A session ends once.** The first call of `TryComplete` or `TryDismiss` sets the result and raises `Ended`, and every later call returns `false`, so a button clicked twice never answers twice.
- **`ModalOutcome` tells an answer from a close.** `Completed` means the content answered, and `Dismissed` means the surface closed first, which gives the `dismissedResult` of the session.
- **`ModalButtonRoles` names the keys a button answers.** `Default` is Enter and `Cancel` is Escape and the close button of the window. A button that has both, such as the only button of a notice, answers both.
- **`IModalContent` lets a content steer the host.** A content that implements it starts the keyboard focus in a field, and refreshes the enabled state of its default button before Enter clicks it. Both members have a default, and a member added later gets one too, so a content implements only what it needs.
- **`ModalPresentationMode` says where the modal shows.** `Window` opens an operating-system window, `Overlay` shows a layer inside the window of the owner, and `Automatic` picks a window where the application has windows.

The [modal guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ModalGuide.md) owns the rest.

## License

MIT © 2018-2026 Kewin Kupilas.
