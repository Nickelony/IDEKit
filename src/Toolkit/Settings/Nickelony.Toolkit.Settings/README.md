# Nickelony.Toolkit.Settings

**A JSON settings file that is never overwritten when it cannot be read** for any application, in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family: defaults, a normalize step, an atomic save and a reload event.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Settings.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Settings)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package has no UI dependency. [`Nickelony.Toolkit.Settings.KeyBindings`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Settings/Nickelony.Toolkit.Settings.KeyBindings/README.md) and [`Nickelony.Toolkit.Settings.QuickPick`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Settings/Nickelony.Toolkit.Settings.QuickPick/README.md) keep the key-binding overrides and the quick-pick recent items in such a file.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Settings --prerelease
```

```csharp
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Nickelony.Toolkit.Settings;

var options = new JsonSerializerOptions { WriteIndented = true, TypeInfoResolver = new DefaultJsonTypeInfoResolver() };

var store = new JsonSettingsStore<AppSettings>(
    Path.Combine(userDataFolder, "settings.json"),
    (JsonTypeInfo<AppSettings>)options.GetTypeInfo(typeof(AppSettings)),
    createDefaults: () => new AppSettings());

JsonSettingsLoadResult<AppSettings> load = store.Load();   // Read, Missing, Rejected or Failed, with a reason

store.Update(settings =>                                   // refused while the file is rejected
{
    settings.Theme = "Dark";
    return settings;
});
```

## Remarks

- **A file that cannot be read is rejected and kept byte for byte.** The store holds the defaults, reports the reason, and refuses every save until a load reads the file or finds it missing. A file whose content is no document ends the load as `Rejected`, and one that cannot be opened now, such as a file another program holds, ends it as `Failed`.
- **A save is atomic.** It goes through `AtomicFileWriter`, so a crash leaves the old file or the complete new one.
- **A save never overwrites a hand edit made after the last load.** It ends as `Conflict`, reloads the file
  and raises `Changed`, unless the `ConflictPolicy` option is `JsonSettingsConflictPolicy.Merge`, which merges
  the edit into the save. A merge still ends as `Conflict` when the file cannot be read, holds a value the
  document cannot take, or is replaced by another writer on every attempt.
- **Change the current document with `Update` or `UpdateAsync`, not with load, change and save.** The update runs on the current document inside the gate of the store, so two updates that start at once both land, where two saves built from `Current` drop one change without a `Conflict`. The gate is the guarantee, and it covers one store instance: the file is never locked, and under `Merge` a change built from a stale document still wins property by property, so an increment can drop another process's change.
- **`Current` is the store's own copy, shared with every handler of `Changed`, and nobody changes it.** The store keeps a copy of each document it loads or saves, so the document of a load result and the one a caller passes to `Save` stay the caller's own; a caller that changes settings uses `Update`.
- **A save writes the form of the document and drops comments.** A file may hold comments when the serializer options skip them, but the next save rewrites the file without them.
- **A reload raises `Changed`.** Pass an `IUiDispatcher` in the options and the handler runs on the UI thread. A handler that throws is contained and reported to `reportFault`.
- **A file from an older build is upgraded.** `Upgrades` lists one step per past shape, and a save writes the version.
- **Two processes can share the file.** `ConflictPolicy = Merge` merges a save with the other process's changes, and `SetValuedProperties` names the lists that merge as sets.
- **A value of the wrong kind can take its default.** `MismatchPolicy = UseDefault` passes over that property alone and reports it.

The [settings guide](https://github.com/Nickelony/Toolkit/blob/main/docs/SettingsGuide.md) owns the outcomes, the rejected-file rule and the normalize step.

## License

MIT © 2018-2026 Kewin Kupilas.
