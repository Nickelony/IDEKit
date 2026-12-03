# Nickelony.Toolkit.FileAssociation

**Associates a file extension with an application** for the current user on Windows and Linux, in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family. macOS declares an association in the `Info.plist` of the application bundle at build time, so the package reports that as an outcome and renders the plist entries instead of pretending to set it.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.FileAssociation.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.FileAssociation)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

One request describes the association on every platform, and the outcome of the call says what the platform did with it: Windows writes the user's registry classes, Linux writes a desktop entry and a MIME type and registers them with `xdg-mime`, and macOS has nothing to write at run time.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.FileAssociation --prerelease
```

```csharp
using Nickelony.Toolkit.FileAssociation;

var service = new FileAssociationService();

FileAssociationResult result = service.Set(new FileAssociationRequest
{
    Extension = ".prj2",
    ExecutablePath = @"C:\Program Files\Tomb Editor\TombEditor.exe",
    Description = "TombEditor Project File",
    IconPath = @"C:\Program Files\Tomb Editor\Resources\te_file.ico",
});

bool associated = service.IsAssociatedWith(".prj2", @"C:\Program Files\Tomb Editor\TombEditor.exe");
service.Clear(".prj2", @"C:\Program Files\Tomb Editor\TombEditor.exe");
```

## Remarks

- **No administrator rights.** Windows writes below `HKEY_CURRENT_USER`, and Linux below the user's data folder.
- **The outcome says what the platform did.** `Applied`, `Unchanged`, `DeclaredAtBuildTime`, `Unsupported`, `Failed` or `OverriddenByUserChoice`, and a refusal is in the result and is never thrown.
- **The choice of the user wins on Windows.** `Set` leaves the program that the user picked in the Windows settings and reports `OverriddenByUserChoice`, unless the request sets `ReplaceUserChoice`.
- **`Clear` removes only this application's registration.** It accepts the extension, the executable and the optional identifier that `Set` used, and leaves another program's registration of the same extension alone.
- **macOS writes nothing.** `CanApplyAtRunTime` is `false` there, and `InfoPlistDocumentTypeBuilder` renders `CFBundleDocumentTypes` and `UTExportedTypeDeclarations` from the same requests.
- **Linux needs `xdg-mime` and `update-mime-database`.** A missing tool is a `Failed` outcome that names the tool.

The [shell integration guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ShellIntegrationGuide.md) owns the per-platform behavior.

## License

MIT © 2018-2026 Kewin Kupilas.
