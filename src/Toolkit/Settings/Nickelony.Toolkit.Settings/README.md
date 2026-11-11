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

var store = new JsonDocumentStore<AppSettings>(
    Path.Combine(userDataFolder, "settings.json"),
    (JsonTypeInfo<AppSettings>)options.GetTypeInfo(typeof(AppSettings)),
    createDefaults: () => new AppSettings());

JsonDocumentLoadResult<AppSettings> load = store.Load();   // Read, Missing or Rejected, with a reason

AppSettings settings = store.Current;
settings.Theme = "Dark";
store.Save(settings);                                      // refused while the file is rejected
```

## Remarks

- **A file that cannot be read is rejected and kept byte for byte.** The store holds the defaults, reports the reason, and refuses every save until a load reads the file or finds it missing.
- **A save is atomic.** It goes through `AtomicFileWriter`, so a crash leaves the old file or the complete new one.
- **A save never overwrites a hand edit made after the last load.** It ends as `Conflict`, reloads the file and raises `Changed`.
- **A reload raises `Changed`.** Pass an `IUiDispatcher` in the options and the handler runs on the UI thread.

The [settings guide](https://github.com/Nickelony/Toolkit/blob/main/docs/SettingsGuide.md) owns the outcomes, the rejected-file rule and the normalize step.

## License

MIT © 2026 Kewin Kupilas.
