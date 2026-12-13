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

- `dispatcher.HandlePointerPressed(e, context)` dispatches a pointer press as a gesture, and `ModifierDoubleTapDetector.HandleKeyDown` and `HandleKeyUp` turn two taps of a modifier into the stroke to dispatch.

- **Only the Avalonia major that the requirements name is supported.** The
  [requirements](https://github.com/Nickelony/Toolkit/blob/main/README.md#requirements) give the range.
- **Handled events are skipped.** An event another handler already marked handled is never dispatched.
- **Auto-repeat needs a gate.** Avalonia's `KeyEventArgs` exposes no auto-repeat flag, so the adapter tracks held keys
  in a `KeyRepeatGate`, which you create over the element that routes the key events (`new KeyRepeatGate(window)`) and
  dispose with it. A call without a gate dispatches every repeat.
- **AltGr is ignored on Windows only.** `new KeyDownHandlingOptions { IgnoreAltGr = false }` dispatches AltGr presses
  too, and `IsAltGr` applies the same test to a key event that you read yourself.
- **Dead keys need no option.** On Windows a dead key arrives with its key, so it matches a binding by character; on X11 it
  arrives with the key that another configured layout or else US QWERTY gives its place, which can differ from the Windows key,
  and a binding by position matches on both.
- **The guide owns the details.** The [guide](https://github.com/Nickelony/Toolkit/blob/main/docs/KeyBindingsHostingGuide.md#altgr-and-auto-repeat) describes what the gate admits and forgets, how AltGr is
  detected on each platform, and what a held key does to a chord that repeats its stroke.
- **Key positions.** The place is `KeyEventArgs.PhysicalKey`, and `new KeyLayoutSource(window)` supplies the layout
  through `KeyBindingServiceOptions.LayoutSource`: it asks Windows for the layout, and on macOS and Linux it
  learns the layout from the unmodified key presses of the window. `KeyChordRecorderExtensions.Record` captures a
  shortcut by character or by position. The [guide](https://github.com/Nickelony/Toolkit/blob/main/docs/KeyBindingsHostingGuide.md#reading-a-press-in-an-adapter) owns the rules.
- **No display formatter.** Display text is UI-framework-neutral: use the neutral `KeyDisplayTextFormatter`, or a
  `DesktopKeyDisplayTextFormatter` over a `KeyDisplayProfile` preset, through `KeyBindingServiceOptions.DisplayTextFormatter`.
- **Names of a language.** Set `Names` on the display profile to write the words of a language, such as `Strg+Entf`
  for German, and `profile.CreateParser()` reads the text back. `source.ReadKeyNames()` of the `KeyLayoutSource` reads
  the names of the keyboard layout on Windows and answers no names elsewhere, so the profile then writes its own words.

The [key bindings guide](https://github.com/Nickelony/Toolkit/blob/main/docs/KeyBindingsGuide.md) owns
the dispatch and hosting contracts, the pending-chord cancel triggers, and the display text conventions.

## License

MIT © 2018-2026 Kewin Kupilas.
