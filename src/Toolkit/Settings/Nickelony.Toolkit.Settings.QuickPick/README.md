# Nickelony.Toolkit.Settings.QuickPick

**A JSON file for the recent items of a quick pick** of [`Nickelony.Toolkit.QuickPick`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/QuickPick/Nickelony.Toolkit.QuickPick/README.md), in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family: it implements `IQuickPickRecentStore` over a settings file that the store does not overwrite while the file is rejected.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Settings.QuickPick.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Settings.QuickPick)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The controller loads the recent items when it is created and saves the whole document after each accept. A file that the user broke by hand is never overwritten, because [`Nickelony.Toolkit.Settings`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Settings/Nickelony.Toolkit.Settings/README.md) rejects it.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Settings.QuickPick --prerelease
```

```csharp
using Nickelony.Toolkit.QuickPick;
using Nickelony.Toolkit.Settings.QuickPick;

var recents = JsonQuickPickRecentStore.Create(Path.Combine(userDataFolder, "recents.json"));

var controller = new QuickPickController(modes, recents);
```

## Remarks

- **A damaged file costs the recent items and nothing else.** `LoadAsync` throws `InvalidDataException`, the quick pick reports it and lists without recent items, every save is refused, and the file stays as it is. A file that cannot be opened now makes `LoadAsync` throw the `IOException` of the open instead, with the same effect.
- **A save returns `false` when the keys were not kept**, and the quick pick reports that. `SaveAsync` takes a token and throws `OperationCanceledException` for a canceled one.
- **The file holds one object.** Its members are the mode prefixes and its values are the item keys, the latest first.

The [settings guide](https://github.com/Nickelony/Toolkit/blob/main/docs/SettingsGuide.md) owns the rejected-file rule.

## License

MIT © 2018-2026 Kewin Kupilas.
