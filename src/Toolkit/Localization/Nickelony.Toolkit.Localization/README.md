# Nickelony.Toolkit.Localization

**Localization that reports its own defects** for any application, in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family: per-language JSON files, a fallback chain of language tags, CLDR plural forms, named placeholders that never throw, keys scoped by type, and a key check that fails a test when a lookup does not resolve.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Localization.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Localization)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package has no UI dependency. [`Nickelony.Toolkit.Localization.Wpf`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Localization/Nickelony.Toolkit.Localization.Wpf/README.md) and [`Nickelony.Toolkit.Localization.Avalonia`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Localization/Nickelony.Toolkit.Localization.Avalonia/README.md) add the `Localize` markup extension.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Localization --prerelease
```

The languages live in one folder, a subfolder per language tag with one JSON file per area of the application:

```json
// Resources/Localization/en/TombEditor.json
{
  "MainWindow": { "Title": "Tomb Editor" },
  "Rooms": { "one": "{count} room", "other": "{count} rooms" }
}
```

```csharp
using Nickelony.Toolkit.Localization;

var localizer = new Localizer(
    new FolderLocalizationFileSource(Path.Combine(AppContext.BaseDirectory, "Resources", "Localization")),
    new LocalizerOptions { PreloadedFiles = ["TombEditor"] });

localizer.IssueReported += (_, e) => log.Warning(e.Issue.Message);
localizer.LoadLanguage("pt-BR");                              // falls back to pt, then en

string title = localizer["TombEditor.MainWindow.Title"];       // a key is {file}.{key inside the file}
string rooms = localizer.GetPlural("TombEditor.Rooms", 5);     // "5 rooms", or the Polish form by CLDR rules
ScopedLocalizer own = localizer.For<SettingsViewModel>();      // TombEditor.Settings.{key}
```

## Remarks

- **A defect is reported once and never thrown.** A missing key, a missing or invalid file, a missing language, a language with no plural rule, a `$` marker it does not read and an unfilled placeholder raise `IssueReported`, and the string shows the last segment of its key.
- **A key check fails the test, not the screen.** `LocalizationKeyCheck` compares the keys that `FindKeysInXaml` finds with the files of the loaded language.
- **The type scopes the key.** `For<T>()` drops the suffixes of `LocalizerOptions.TypeNameSuffixes` that a type name ends with, one after another (`ViewModel` by default), and a key that starts with `~` is absolute.
- **A text that counts takes the plural forms of the language.** `GetPluralText` reads a plural object into a `PluralText`, which the records of texts of the toolkit packages take where one format string cannot word every count.

The [localization guide](https://github.com/Nickelony/Toolkit/blob/main/docs/LocalizationGuide.md) owns the file layout, the fallback, the plural rules and the key check.

## License

MIT © 2018-2026 Kewin Kupilas.
