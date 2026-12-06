# Nickelony.Toolkit.Settings.KeyBindings

**A JSON file for the key-binding overrides** of [`Nickelony.Toolkit.KeyBindings`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/KeyBindings/Nickelony.Toolkit.KeyBindings/README.md), in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family: it implements `IKeyBindingOverrideStore` over a settings file that the store does not overwrite while the file is rejected.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Settings.KeyBindings.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Settings.KeyBindings)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The store reads the overrides when the service starts and replaces the file atomically on each rebinding. A file that the user broke by hand is never overwritten, because [`Nickelony.Toolkit.Settings`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Settings/Nickelony.Toolkit.Settings/README.md) rejects it.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Settings.KeyBindings --prerelease
```

```csharp
using Nickelony.Toolkit.KeyBindings;
using Nickelony.Toolkit.Settings.KeyBindings;

JsonKeyBindingOverrideStore overrides = JsonKeyBindingOverrideStore.Create(Path.Combine(userDataFolder, "keybindings.json"));

KeyBindingService service = await KeyBindingService.CreateAsync(catalog, overrides);
```

## Remarks

- **A file that is not an override document is refused.** `LoadAsync` throws `InvalidDataException`, `ReloadAsync` answers `InvalidOverrides` and keeps the bindings it holds, and every save is refused, so the file stays as the user wrote it. A file that cannot be opened now makes `LoadAsync` throw the `IOException` of the open instead, which `CreateAsync` and `ReloadAsync` propagate.
- **A host that trims or compiles ahead of time passes its metadata.** `Create(filePath, typeInfo)` takes the `JsonTypeInfo<KeyBindingOverrides>` of a source-generated context, which needs no converter. Both factories read a document of the schema version before the names, whose JSON stores the modifiers of a stroke as numbers, and the service migrates it on the next save.
- **The host rejects a document that the service refuses, or a file it cannot read at startup.** Call `Reject(reason)` after `CreateAsync` throws, then call `KeyBindingService.Create` over an empty `KeyBindingOverrides` and the same store: the service starts with the catalog defaults.

The [settings guide](https://github.com/Nickelony/Toolkit/blob/main/docs/SettingsGuide.md) owns the rejected-file rule.

## License

MIT © 2018-2026 Kewin Kupilas.
