# Nickelony.Toolkit.KeyBindings.Wpf

**The WPF adapter for
[`Nickelony.Toolkit.KeyBindings`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/KeyBindings/Nickelony.Toolkit.KeyBindings/README.md)**:
it maps WPF input to the UI-framework-neutral key model and provides the WPF entry points.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.KeyBindings.Wpf.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.KeyBindings.Wpf)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It depends on `Nickelony.Toolkit.KeyBindings` and WPF and targets `net8.0-windows`.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.KeyBindings.Wpf --prerelease
```

A WPF host chooses its display-text formatter explicitly and dispatches key events
through the adapter:

```csharp
using Nickelony.Toolkit.KeyBindings;
using Nickelony.Toolkit.KeyBindings.Wpf;

// The catalog and the overrides store are built as in the Nickelony.Toolkit.KeyBindings readme.
var options = new KeyBindingServiceOptions
{
    DisplayTextFormatter = KeyGestureDisplayTextFormatter.CurrentCulture,
    // Lets a binding by position follow the keyboard layout; dispose the source with the window.
    LayoutSource = new KeyLayoutSource(window)
};

KeyBindingService service = await KeyBindingService.CreateAsync(catalog, overridesStore, options);
```

```csharp
using System.Windows.Input;
using Nickelony.Toolkit.KeyBindings;
using Nickelony.Toolkit.KeyBindings.Wpf;

// The handler of the key-down event of the element that has the focus.
void OnEditorKeyDown(IKeyBindingDispatcher dispatcher, KeyEventArgs e)
{
    // Both outcomes consume the stroke: Dispatched handed a command on, Pending buffered a chord.
    // The second argument is the active context token of the host, or null when it has none.
    if (dispatcher.HandleKeyDown(e, context: null) != KeyStrokeDispatchOutcome.NotHandled)
        e.Handled = true;
}
```

## Remarks

- `dispatcher.HandleMouseDown(e, context)` dispatches a mouse press as a gesture, and `ModifierDoubleTapDetector.HandleKeyDown` and `HandleKeyUp` turn two taps of a modifier into the stroke to dispatch.

- **Key conversion.** `ToKeyStroke` normalizes `Key.System` and `Key.DeadCharProcessed` (see `GetPressedKey`), reads
  modifiers from the event's keyboard device, and returns no stroke for IME events. `ToKeyPress` also carries the place of the key,
  which a binding by position matches.
- **Key positions.** The place comes from the scan code of the keyboard message that WPF routes, and
  `KeyLayoutSource` reads the layout of the UI thread, so a stroke by position shows the key that the user presses.
  `KeyChordRecorderExtensions.Record` captures a shortcut by character or by position. The
  [guide](https://github.com/Nickelony/Toolkit/blob/main/docs/KeyBindingsHostingGuide.md#reading-a-press-in-an-adapter) owns the rules.
- **Handled events.** An event another handler already marked handled is never dispatched.
- **Dropped strokes.** Auto-repeat and AltGr strokes are dropped unless `KeyDownHandlingOptions` opts them back in, as
  `new KeyDownHandlingOptions { IgnoreAutoRepeat = false }` does for a command meant to repeat while the key is held. The
  [guide](https://github.com/Nickelony/Toolkit/blob/main/docs/KeyBindingsHostingGuide.md#altgr-and-auto-repeat) owns the AltGr detection and the repeat rules.
- **Dead keys.** WPF reports every key pressed while the accent of a dead key is pending, F5 and the arrows included, as
  `Key.DeadCharProcessed`. `HandleKeyDown`, `ToKeyPress` and the chord recorder read the key behind the mark, and a host that
  tests `e.Key` itself calls `e.GetPressedKey()` instead. The
  [guide](https://github.com/Nickelony/Toolkit/blob/main/docs/KeyBindingsHostingGuide.md#reading-a-press-in-an-adapter) has the details.
- **Display text.** `KeyGestureDisplayTextFormatter` renders the text WPF's converter produces: `Meta` as
  `Windows+`, letters and main-row digits as characters, WPF's key text for the rest (so `Slash` renders as
  `OemQuestion`), and a chord's strokes joined with a comma.
- **Names of a language.** WPF's converters return one text for every culture, and the formatter reads no ambient
  culture, so it writes WPF's text until it is given names: `new KeyGestureDisplayTextFormatter().WithNames(KeyNameProfile.ForCulture(culture))`
  renders `Strg+Entf` for a German culture. `KeyChord.TryParse(text, names, out var chord)` reads the typed words, but
  WPF's own key text (`OemQuestion`, `Next`, `Return`) is no input grammar; a host that needs text that reads back uses
  a `DesktopKeyDisplayTextFormatter` and `profile.CreateParser()`. `source.ReadKeyNames()` of a `KeyLayoutSource` reads the names of
  the keyboard layout instead.
- **Unsupported gestures.** WPF rejects a letter or main-row digit without Ctrl, Alt, or Windows, such as
  `Shift+S`, as a gesture, so the formatter renders the modifier-and-key text instead of throwing.
- **Not the Windows profile.** A `DesktopKeyDisplayTextFormatter` over `KeyDisplayProfile.Windows` is
  UI-framework-neutral and renders different text: it labels `Meta` as `Win` and renders `Slash` as `/`.

The [key bindings guide](https://github.com/Nickelony/Toolkit/blob/main/docs/KeyBindingsGuide.md) owns
the dispatch and hosting contracts, the pending-chord cancel triggers, and the display text conventions.

## License

MIT © 2018-2026 Kewin Kupilas.
