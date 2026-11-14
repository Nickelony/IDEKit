# Nickelony.Toolkit.Localization.Avalonia

**The Avalonia adapter for localization:** the `Localize` markup extension of [`Nickelony.Toolkit.Localization`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Localization/Nickelony.Toolkit.Localization/README.md) binds a property to a localized string, scoped by the root object of the XAML file, and refreshes when the language changes.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Localization.Avalonia.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Localization.Avalonia)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It depends on `Nickelony.Toolkit.Localization` and Avalonia and targets `net8.0`.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Localization.Avalonia --prerelease
```

```csharp
Localizer.Default = new Localizer(new FolderLocalizationFileSource(localizationFolder));
Localizer.Default.LoadLanguage("en");
```

```xml
<Window x:Class="TombEditor.Views.MainWindow"
        xmlns:loc="clr-namespace:Nickelony.Toolkit.Localization.Avalonia;assembly=Nickelony.Toolkit.Localization.Avalonia">
    <TextBlock Text="{loc:Localize Title}" />          <!-- TombEditor.MainWindow.Title -->
    <Button Content="{loc:Localize ~Common.Close}" />  <!-- Common.Close -->
</Window>
```

## Remarks

- **A key is scoped by the root object.** `Title` in `TombEditor.Views.MainWindow` reads `TombEditor.MainWindow.Title`, and a key that starts with `~` is absolute.
- **The extension reads `Localizer.Default`** unless `Source` names another localizer, and it throws when neither is set.
- **A language switch refreshes every bound string** at once, because the binding is to the indexer of the localizer.

The [localization guide](https://github.com/Nickelony/Toolkit/blob/main/docs/LocalizationGuide.md) owns the rest.

## License

MIT © 2018-2026 Kewin Kupilas.
