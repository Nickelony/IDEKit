# Nickelony.Toolkit.KeyBindings

**A UI-framework-neutral keyboard shortcut system** that binds keys to command ids.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.KeyBindings.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.KeyBindings)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It is independent of WPF and Avalonia, and covers the catalog, the bindings, the persisted overrides, validation,
rebinding, and dispatch.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.KeyBindings --prerelease
```

A host registers a key binding catalog, builds a `KeyBindingService` from an
overrides store, and dispatches strokes through `KeyBindingDispatcher`:

```csharp
using Nickelony.Toolkit.KeyBindings;

var catalog = new KeyBindingCatalog(
[
    new KeyBindingDescriptor(
        "file.save",
        KeyBindingRemappingPolicy.Remappable,
        new KeyStroke(KeyCode.S, KeyModifiers.Control)),
]);

KeyBindingService service = await KeyBindingService.CreateAsync(catalog, new MemoryOverridesStore());

var dispatcher = new KeyBindingDispatcher(
    service,
    new KeyBindingDispatcherHooks(
        CanRunCommand: commandId => true,
        RunCommand: commandId => Console.WriteLine($"Run {commandId}")));

// A toolkit adapter converts the key events of the host into strokes; this call dispatches one by hand.
KeyStrokeDispatchOutcome outcome = dispatcher.Dispatch(new KeyStroke(KeyCode.S, KeyModifiers.Control), context: null);
// outcome is Dispatched, and the hook wrote "Run file.save".
```

Command ids are strings that the persisted overrides name; they compare ordinally, so choose stable ids. The host persists the overrides; this store keeps them in memory:

```csharp
using Nickelony.Toolkit.KeyBindings;

sealed class MemoryOverridesStore : IKeyBindingOverrideStore
{
    private KeyBindingOverrides _overrides = new();

    public Task<KeyBindingOverrides> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(_overrides);

    public Task<bool> SaveAsync(KeyBindingOverrides snapshot, CancellationToken cancellationToken)
    {
        _overrides = snapshot;
        return Task.FromResult(true);
    }
}
```

## Remarks

- Its `Display/` slice is opt-in desktop convention data with neutral defaults, so a host selects its convention: the presets of `PrimaryModifierProfile` and `KeyDisplayProfile` carry no operating-system check, and their `ForCurrentPlatform` properties pick one.
- A display profile with `Names` writes the words of a language, so `KeyDisplayProfile.Windows with { Names = KeyNameProfile.ForCulture(culture) }` renders `Strg+Entf` for a German culture where the preset renders `Ctrl+Delete`, and `profile.CreateParser()` reads that text back. `KeyChord.TryParse(text, names, out var chord)` reads typed input in the canonical grammar plus those words. The package has the words of German, French, Spanish, Italian and Polish; the host picks the language, no ambient culture does, and the saved forms stay in the canonical names.
- A WPF host adds `Nickelony.Toolkit.KeyBindings.Wpf` for `KeyEventArgs` conversion and dispatch, and an Avalonia host adds `Nickelony.Toolkit.KeyBindings.Avalonia` for key-event conversion and dispatch.
- `BindingsChanged` is raised on the thread that completes the store's task. A host whose handler updates the UI passes its `IUiDispatcher` as `KeyBindingServiceOptions.Dispatcher`, and a host that composes the service synchronously calls `KeyBindingService.Create` with the overrides it already read.
- A binding is a `KeyChord`: an ordered sequence of one or more `KeyStroke` values, so `Control+K, S` is two strokes and a single stroke is a one-stroke chord.
- A stroke names its key by character, which follows the keyboard layout, or by position, written `Control+[W]`, which keeps its place on every layout, so a spatial shortcut such as WASD stays under the same fingers. A `KeyLayout` from the `LayoutSource` option tells the conflict check and the display text which key the layout gives a place, and a host that creates the service before its window passes a `DeferredKeyLayoutSource` and attaches the source of the window later.
- `KeyCode` has its own dense numbering and canonical serialized names, so an adapter translates through an explicit table, not a cast.
- A host that runs its commands through `Nickelony.Toolkit.Commands` connects them with the two delegates of `KeyBindingDispatcherHooks`, `runner.CanRun` and a call of `runner.Start`; the guide shows the [one-line connection](https://github.com/Nickelony/Toolkit/blob/main/docs/KeyBindingsHostingGuide.md#connecting-to-the-commands) and the startup check for a mistyped command id.
- A mouse button press (`Control+MouseLeft`, `MouseMiddle`, `MouseLeftDouble`) and the double tap of a modifier (`ShiftDoubleTap`, fed by `ModifierDoubleTapDetector`) are strokes that bind through the same service, contexts and conflict rules as a key, as a chord of one stroke.
- A renamed command keeps the keys a user chose: `KeyBindingDescriptor.FormerCommandIds` makes the service read an override saved under the old id as the current one's override.
- The [key bindings guide](https://github.com/Nickelony/Toolkit/blob/main/docs/KeyBindingsGuide.md) owns the rules and contracts behind these notes.

## License

MIT © 2018-2026 Kewin Kupilas.
