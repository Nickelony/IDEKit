# Shell integration guide

`Nickelony.Toolkit.FileAssociation` associates a file extension with an application for the current user, and
`Nickelony.Toolkit.ExecutableIcons` reads and replaces the application icon of a Windows executable. Neither needs
administrator rights, and neither calls `System.Drawing.Common`. This guide owns the per-platform behavior of the
association and the rewrite rules of the icon.

## File association

```csharp
using Nickelony.Toolkit.FileAssociation;

var service = new FileAssociationService();

FileAssociationResult result = service.Set(new FileAssociationRequest
{
    Extension = ".prj2",
    OpenWith = @"C:\Program Files\Tomb Editor\TombEditor.exe",
    Description = "TombEditor Project File",
    IconPath = @"C:\Program Files\Tomb Editor\Resources\te_file.ico",
});

if (result.Outcome is FileAssociationOutcome.Failed)
    ShowError(result.Detail);

bool associated = service.IsAssociatedWith(".prj2", @"C:\Program Files\Tomb Editor\TombEditor.exe");
service.Clear(".prj2");
```

One request model fits every platform, and the outcome says what the platform did with it.

| `FileAssociationOutcome` | Meaning |
| --- | --- |
| `Applied` | The operating system now holds the change. |
| `Unchanged` | It already held what the request asked for, and nothing was written. |
| `DeclaredAtBuildTime` | The platform fixes the association when the application is built, and nothing was written. |
| `Unsupported` | The platform has no association an application can set. |
| `Failed` | The operating system or a tool refused the change. `Detail` names the reason. |
| `OverriddenByUserChoice` | Windows only: the association is registered, but the user's own choice names another program and wins. `Detail` names that program. |

`CanApplyAtRunTime` tells a host before it asks, so a settings page can hide the control where the answer is
`DeclaredAtBuildTime` or `Unsupported`.

### Windows

The service writes below `HKEY_CURRENT_USER\Software\Classes`: the extension names a programmatic identifier, and the
identifier holds the description, the icon and the open command `"<exe>" "%1"`, and the service then tells the shell.
A machine-wide association is never touched, so it applies again after a `Clear`.

- **The choice of the user wins by default.** The shell stores the program that a user picked in the Windows settings
  apart from the classes, and that choice overrides every registration. `Set` registers the association, leaves the
  choice alone, and ends as `OverriddenByUserChoice` with the program in `Detail` while the choice names another
  program.
- **`ReplacesUserChoice` is the opt-in to replace it.** Set it on the request after the user asked this application to
  become the program for the extension. `Set` then deletes a choice that names another program, so the association
  takes effect.
- **A choice that names this association stays.** It is the user's yes, whatever the request says.
- **`Clear` removes the extension, its identifier and a choice that names that identifier.** A choice that names another
  program stays, because it is the user's.

`GetAssociatedExecutable` follows the choice of the shell first, then the merged classes of the user and the machine.

### Linux

The service writes a desktop entry (`applications/<identifier>.desktop`) and a MIME package
(`mime/packages/<identifier>.xml`) below `$XDG_DATA_HOME`, which defaults to `~/.local/share`. The package defines
`application/x-<identifier>` with one glob for the extension. The service runs `update-mime-database` on the MIME
folder, and `xdg-mime default` makes the entry the default application of the type.

- **`IconPath` is the icon of the application entry.** A file manager picks the icon of a file from the icon theme,
  which the service does not install.
- **The entry has `NoDisplay=true`.** It stays out of the application menu.
- **`Clear` leaves one line of `mimeapps.list`.** The line names a type that the clear deleted, and `xdg-mime` has no
  command to remove it.
- **A missing tool is a `Failed` outcome.** `Detail` names the tool.

`GetAssociatedExecutable` asks `xdg-mime` for the type of an empty file with the extension, then for the default
application of that type, and reads the `Exec` key of its desktop entry.

### macOS

An application declares its document types in the `Info.plist` of its bundle, and Launch Services registers them when
it first sees the bundle. `Set` and `Clear` write nothing and return `DeclaredAtBuildTime`. The same requests render
the plist entries once, at build time:

```csharp
string entries = InfoPlistDocumentTypeBuilder.Build("com.example.editor", requests);
```

The result holds `CFBundleDocumentTypes` and `UTExportedTypeDeclarations`, to place inside the top-level `dict` of the
plist. `GetAssociatedExecutable` returns `null`, because macOS offers no query by extension.

## Executable icons

```csharp
using Nickelony.Toolkit.ExecutableIcons;

IconImageSet? icon = ExecutableIconReader.Read(@"C:\Games\PLAY.exe");
IconImage image = icon!.FindBestFit(48);

await ExecutableIconWriter.ReplaceAsync(@"C:\Games\PLAY.exe", IconFileCodec.Decode(File.ReadAllBytes("game.ico")));
```

The package parses the PE image itself, so it runs on any platform and reads a Windows executable that was copied
elsewhere. An `IconImage` keeps the PNG or bitmap bytes of the ICO file and decodes nothing; `IconFileCodec` converts a
set to and from the bytes of an `.ico` file.

- **The application icon is the first group icon of the file.** The reader returns it, and a replacement changes it
  and leaves the other groups.
- **The writer rebuilds the resource section.** It keeps every other resource, such as the manifest and the version,
  and recomputes the checksum when the file had one.
- **Every other section keeps its address.** The new resource section stays in place when it is the last section or
  still fits before the next one. Otherwise, it moves behind the last section, and its old range stays as an empty
  section named `.gap`, because the loader maps sections without a gap in the address space. The file offsets of
  what follows the old section, the security directory and the debug directory move with the bytes.
- **A rewrite invalidates an Authenticode signature.** Sign the executable after the replacement.
- **An executable with no resource section throws `NotSupportedException`.** The writer does not add a section to a
  file that has none, and a headers area with no room for the empty section throws the same exception.
- **`ReplaceAsync` publishes atomically.** The file holds its old content or the new one, and a running process that
  holds it open fails the call with an `IOException`.
