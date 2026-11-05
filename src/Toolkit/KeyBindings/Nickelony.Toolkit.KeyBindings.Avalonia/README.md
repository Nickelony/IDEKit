# Nickelony.Toolkit.KeyBindings.Avalonia

**The Avalonia adapter for
[`Nickelony.Toolkit.KeyBindings`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/KeyBindings/Nickelony.Toolkit.KeyBindings/README.md)**:
it maps Avalonia input to the UI-framework-neutral key model and provides the Avalonia entry point.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.KeyBindings.Avalonia.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.KeyBindings.Avalonia)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It depends on `Nickelony.Toolkit.KeyBindings` and `Avalonia`, targets `net8.0`, and uses only `Avalonia.Input`, unlike
the Windows-only `Nickelony.Toolkit.KeyBindings.Wpf` sibling.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.KeyBindings.Avalonia --prerelease
```

An Avalonia host dispatches key events through the adapter:

```csharp
using Avalonia.Input;
using Nickelony.Toolkit.KeyBindings;
using Nickelony.Toolkit.KeyBindings.Avalonia;

// The handler of the key-down event of the element that has the focus. The dispatcher is built as in the
// Nickelony.Toolkit.KeyBindings readme, and the gate is created once over the element that routes the key events.
void OnEditorKeyDown(IKeyBindingDispatcher dispatcher, KeyRepeatGate repeatGate, KeyEventArgs e)
{
    // Both outcomes consume the stroke: Dispatched handed a command on, Pending buffered a chord.
    // The second argument is the active context token of the host, or null when it has none;
    // the third ignores a repeated press of a held key.
    if (dispatcher.HandleKeyDown(e, context: null, repeatGate) != KeyStrokeDispatchOutcome.NotHandled)
        e.Handled = true;
}
```

## Remarks

- **Only the Avalonia major that the requirements name is supported.** The
  [requirements](https://github.com/Nickelony/Toolkit/blob/main/README.md#requirements) give the range.
- **Handled events are skipped.** An event another handler already marked handled is never dispatched.
- **Auto-repeat needs a gate.** Avalonia's `KeyEventArgs` exposes no auto-repeat flag, so the adapter tracks held keys
  in a `KeyRepeatGate`, which you create over the element that routes the key events (`new KeyRepeatGate(window)`) and
  dispose with it.
- **The gate admits a press once**, forgets a key on its release (handled releases included), and forgets
  every key when focus leaves its scope or its window is deactivated.
- **A call without a gate dispatches every repeat**, so a held key completes a chord that repeats its stroke, such as
  `Ctrl+K Ctrl+K`, and runs the command on every second event.
- **AltGr is ignored on Windows.** Windows sends AltGr as left Ctrl plus right Alt, which Avalonia reports as Control
  and Alt.
- **`HandleKeyDown` drops a press that reports both modifiers together with a printable `KeySymbol`**, the character
  the layout types, so a Ctrl+Alt binding on a key that types nothing, such as an F-key, still dispatches.
- **`IgnoreAltGr` opts out.** Pass `new KeyDownHandlingOptions { IgnoreAltGr = false }` to dispatch AltGr presses too;
  `IsAltGr` applies the same test to a key event that you read yourself.
- **AltGr is not filtered on Linux and macOS.** The X11 and Wayland backends do not report AltGr as Control and Alt,
  and the macOS symbol ignores the Control key, so a printable symbol would mark a genuine Ctrl+Option chord as AltGr.
- **The Linux and macOS behavior follows the Avalonia sources** of those backends and has not been run there.
- **No display formatter.** Display text is toolkit-free: use the neutral `KeyDisplayTextFormatter`, or a
  `DesktopKeyDisplayTextFormatter` over a `KeyDisplayProfile` preset, through `KeyBindingServiceOptions.DisplayTextFormatter`.

The [key bindings guide](https://github.com/Nickelony/Toolkit/blob/main/docs/KeyBindingsGuide.md) owns
the dispatch and hosting contracts, the pending-chord cancel triggers, and the display text conventions.

## License

MIT © 2026 Kewin Kupilas.
