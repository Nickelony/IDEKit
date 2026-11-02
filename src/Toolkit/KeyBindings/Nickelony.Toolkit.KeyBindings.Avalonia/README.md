# Nickelony.Toolkit.KeyBindings.Avalonia

Avalonia adapter for
[`Nickelony.Toolkit.KeyBindings`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/KeyBindings/Nickelony.Toolkit.KeyBindings/README.md):
it maps Avalonia input to the UI-framework-neutral key model and provides the Avalonia entry point. It depends on
`Nickelony.Toolkit.KeyBindings` and `Avalonia`, targets `net8.0`, and uses only `Avalonia.Input`, unlike the
Windows-only `Nickelony.Toolkit.KeyBindings.Wpf` sibling.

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

- **Avalonia 12 is required.** The [requirements](https://github.com/Nickelony/Toolkit/blob/main/README.md#requirements) name the minimum version.
- **Handled events are skipped.** An event another handler already marked handled is never dispatched.
- **Auto-repeat needs a gate.** Avalonia's `KeyEventArgs` exposes no auto-repeat flag, so the adapter tracks held keys
  in a `KeyRepeatGate`, which you create over the element that routes the key events (`new KeyRepeatGate(window)`) and
  dispose with it.
- **The gate admits a press once**, forgets a key on its release (handled releases included), and forgets
  every key when focus leaves its scope or its window is deactivated. A call without a gate dispatches every repeat,
  so a held key completes a chord that repeats its stroke, such as `Ctrl+K Ctrl+K`, and runs the command on every
  second event.
- **No AltGr filter.** An AltGr filter would depend on how Avalonia reports the left Ctrl and right Alt pair that
  Windows sends, and a Ctrl+Alt heuristic would silently drop genuine Ctrl+Alt bindings. WPF's `KeyDownHandlingOptions`
  has no counterpart here.
- **No display formatter.** Display text is toolkit-free: use the neutral `KeyDisplayTextFormatter`, or a
  `DesktopKeyDisplayTextFormatter` over a `KeyDisplayProfile` preset, through `KeyBindingServiceOptions.DisplayTextFormatter`.

The [key bindings guide](https://github.com/Nickelony/Toolkit/blob/main/docs/KeyBindingsGuide.md) owns
the dispatch and hosting contracts, the pending-chord cancel triggers, and the display text conventions.

## License

MIT © 2026 Kewin Kupilas.
