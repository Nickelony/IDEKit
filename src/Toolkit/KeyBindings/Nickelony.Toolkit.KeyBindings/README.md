# Nickelony.Toolkit.KeyBindings

UI-framework-neutral (WPF/Avalonia-independent) command and keyboard shortcut system for desktop
applications with a command surface: key binding catalog, key bindings, persisted overrides,
validation, rebinding, and key dispatch.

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

var service = new KeyBindingService(catalog, new MemoryOverridesStore());

var dispatcher = new KeyBindingDispatcher(
    service,
    new KeyBindingDispatcherHooks(
        CanRunCommand: commandId => true,
        RunCommand: commandId => Console.WriteLine($"Run {commandId}")));

// A toolkit adapter converts the key events of the host into strokes; this call dispatches one by hand.
KeyStrokeDispatchOutcome outcome = dispatcher.Dispatch(new KeyStroke(KeyCode.S, KeyModifiers.Control), context: null);
// outcome is Dispatched, and the hook wrote "Run file.save".
```

The command id is a string that the persisted overrides name, and ids compare ordinally, so choose ids that
stay stable. The host persists the overrides; this store keeps them in memory:

```csharp
using Nickelony.Toolkit.KeyBindings;

sealed class MemoryOverridesStore : IKeyBindingOverrideStore
{
    private KeyBindingOverrides _overrides = new();

    public KeyBindingOverrides Load() => _overrides;

    public bool Save(KeyBindingOverrides snapshot)
    {
        _overrides = snapshot;
        return true;
    }
}
```

## Remarks

- The core references no UI toolkit. Its `Display/` slice is opt-in desktop convention data with neutral
  defaults, so a host selects the convention it targets: the presets of `KeyBindingPlatformProfile` carry no
  operating-system check, and `KeyBindingPlatformProfile.ForCurrentPlatform` picks one.
- A WPF host adds `Nickelony.Toolkit.KeyBindings.Wpf` for `KeyEventArgs` conversion, key-down dispatch, and the WPF
  gesture display formatter. An Avalonia host adds `Nickelony.Toolkit.KeyBindings.Avalonia` for key-down conversion and
  dispatch on Avalonia's input model.
- A binding is a `KeyChord`: an ordered sequence of one or more `KeyStroke` values, so `Control+K, S` is two
  strokes and a single stroke is a one-stroke chord.
- `KeyCode` owns its own dense numbering and canonical serialized names, so a toolkit adapter translates
  through an explicit table instead of a cast.
- A host that runs its commands through `Nickelony.Toolkit.Commands` connects them with the two delegates of
  `KeyBindingDispatcherHooks`, `runner.CanRun` and a call of `runner.Start`; the guide shows the
  [one-line connection](https://github.com/Nickelony/Toolkit/blob/main/docs/KeyBindingsGuide.md#connecting-to-the-commands)
  and the startup check for a mistyped command id.
- The [key bindings guide](https://github.com/Nickelony/Toolkit/blob/main/docs/KeyBindingsGuide.md)
  owns the key model, the typed-input grammar, the override and context rules, the persistence model,
  display text, and the dispatch and hosting contracts.

## License

MIT © 2026 Kewin Kupilas.
