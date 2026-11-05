# Nickelony.Toolkit.WorkspaceState

**Per-workspace state for any application**: choose where the state of a project folder lives, key its
documents by workspace-relative paths, and read and write named state files whole and atomically.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.WorkspaceState.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.WorkspaceState)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

An application that opens a project folder remembers things about it: the open tabs, the layout, the bookmarks
of each document. Visual Studio keeps this state in `.vs` of the solution, and Visual Studio Code keeps it in
a per-user store keyed by the workspace. This package gives an application either place from the same code,
and it references no editor package, so an application with no editor takes it as it is. The
[guide](https://github.com/Nickelony/Toolkit/blob/main/docs/WorkspaceStateGuide.md) says what a sidecar file
beside each document costs instead.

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
- **A key is a path from the root.** A document below the root is keyed with slashes, so a workspace that is
  copied or moved keeps its state, and a document elsewhere is keyed by its normalized full path, so it is
  stored and not refused.
- **Compare keys with `PathComparison` and never with `==`.**
- **A damaged file is a failed read.** A file that does not decode, or that a newer version of the host wrote
  in a form this one does not know, reports `Failed` and stays as it is, and an update never writes over it.
- **`UpdateAsync` keeps the other entries.** It reads the file, lets a callback change the document and
  publishes the result whole, and the updates of one file take turns inside the process whichever store they
  go through.
- **Another process that writes the same file is not coordinated.** The update reads again when the file changed
  before the publish, and a write that lands during the publish itself is lost.
- **A save that could not take its place is kept.** When a replace removed the file and the new content could
  not be moved onto it, the store keeps the content as `{name}.recovered` beside the file, reads it while the
  file is missing, and reports `PublishStateUnknown`.
- **A file name cannot end in `.recovered`**, because the store keeps a save that could not take its place under that suffix.
- **The folder in the user's data is named by a hash of the root.** The name is the same in every process and
  run, and the
  [guide](https://github.com/Nickelony/Toolkit/blob/main/docs/WorkspaceStateGuide.md#choose-the-place) gives
  its format.
- **The state folder stays out of lists and watchers.** Every save changes a file in it, so a host leaves
  `StateFolderPath` out of its file list and its file watching, and ignores a folder inside the workspace in
  version control.

The [workspace state guide](https://github.com/Nickelony/Toolkit/blob/main/docs/WorkspaceStateGuide.md) gives
the rules in full.

## License

MIT © 2026 Kewin Kupilas.
