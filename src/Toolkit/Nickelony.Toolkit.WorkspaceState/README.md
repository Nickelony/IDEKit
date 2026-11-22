# Nickelony.Toolkit.WorkspaceState

**Per-workspace state for any application**: choose where the state of a project folder lives, key its
documents by workspace-relative paths, and read and write named state files whole and atomically.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.WorkspaceState.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.WorkspaceState)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

An application that opens a project folder remembers things about it: the open tabs, the layout, the bookmarks
of each document. This package gives an application the choice between a hidden folder in the workspace and
a per-user store keyed by the workspace, from the same code, and it references no editor package, so an
application with no editor can use it as it is. The
[guide](https://github.com/Nickelony/Toolkit/blob/main/docs/WorkspaceStateGuide.md) says why that beats a sidecar
file beside each document.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.WorkspaceState --prerelease
```

The host chooses the place. A typed file needs the serialization metadata of its document, which a
source-generated context supplies, so reading and writing needs no reflection:

```csharp
using System.Text.Json.Serialization;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.WorkspaceState;

LocalPathComparisonPolicy policy = LocalPathComparisonPolicy.ForCurrentPlatform;

// A hidden folder in the workspace, as Visual Studio does ...
WorkspaceStateStore state = WorkspaceStateStore.CreateInWorkspace(@"C:\Maps\Rooms", ".mapeditor", policy);

// ... or the application data of the user, under a hash of the root, as Visual Studio Code does.
state = WorkspaceStateStore.CreateInUserData(@"C:\Maps\Rooms", userDataFolder, policy);

// A hidden folder that its first write also hides and ignores in version control.
var options = new WorkspaceStateStoreOptions { HideFolder = true, IgnoreFileContent = "*\n" };
state = WorkspaceStateStore.CreateInWorkspace(@"C:\Maps\Rooms", ".mapeditor", policy, options);

state.TryGetKey(@"C:\Maps\Rooms\Hall\door.map", out string key); // "Hall/door.map"

await state.WriteAsync("tabs.json", new TabsState([key], Active: 0), TabsStateSerialization.Default.TabsState);
WorkspaceStateReadResult<TabsState> read = await state.ReadAsync("tabs.json", TabsStateSerialization.Default.TabsState);

public sealed record TabsState(string[] Keys, int Active);

[JsonSerializable(typeof(TabsState))]
internal sealed partial class TabsStateSerialization : JsonSerializerContext;
```

## Remarks

- **The store knows no schema.** A file belongs to the code that names it, and the overloads that take bytes
  store any other format.
- **A file name cannot end in `.recovered`**, because the store keeps a save that could not take its place under that suffix.
- **The store can hide its folder and ignore it in version control.** A `WorkspaceStateStoreOptions` makes the write that
  creates the folder set the Windows hidden attribute and write an ignore file such as `.gitignore`, which the store
  never replaces.

The [workspace state guide](https://github.com/Nickelony/Toolkit/blob/main/docs/WorkspaceStateGuide.md) gives
the rules in full.

## License

MIT © 2018-2026 Kewin Kupilas.
