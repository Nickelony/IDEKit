# Workspace state guide

`Nickelony.Toolkit.WorkspaceState` keeps what an application remembers about a project folder in named files of one
state folder, and maps each document of the folder to a key in them. A host with no code editor can use it alone to keep
its open tabs or its layout, and the bookmark store of `Nickelony.CodeKit.Editor` keeps the bookmarks of every document
in one of its files. The package references no editor package.

A sidecar file beside each document is the alternative, and it costs more than it gives: it clutters the folder and its
version control, wakes file watchers and the workspace scans of language servers, stays behind when the document is
renamed, and fails in a read-only folder. IDEs keep this state per workspace instead: Visual Studio in `.vs`, the
JetBrains IDEs in `.idea/workspace.xml`, and Visual Studio Code in a per-user database keyed by the workspace.

## Choose the place

The host chooses where the state folder lives, and the package offers no default, because each place suits a different
product:

| Place | Created by | The state travels with the workspace | Reaches version control | Works in a read-only folder |
| --- | --- | --- | --- | --- |
| A hidden folder below the root, as Visual Studio does | `WorkspaceStateStore.CreateInWorkspace` | Yes | Unless the host or the user ignores it | No |
| A folder in the application data of the user, named by a hash of the root, as Visual Studio Code does | `WorkspaceStateStore.CreateInUserData` | No | No | Yes |
| Any other folder | The constructor | By the choice of the host | By the choice of the host | By the choice of the host |

```csharp
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.WorkspaceState;

LocalPathComparisonPolicy policy = LocalPathComparisonPolicy.ForCurrentPlatform;

var inWorkspace = WorkspaceStateStore.CreateInWorkspace(rootFolder, ".myapp", policy);
var inUserData = WorkspaceStateStore.CreateInUserData(rootFolder, userDataFolder, policy);
```

- **The state folder is created by the first write.** The factories and the constructor touch nothing on disk.
- **A workspace that moves to another folder starts with no state in the user's data**, because the hash names the old
  path. The user's folder keeps no record of which workspace a hash belongs to, so a host that cleans up after deleted
  workspaces writes that record itself.
- **The folder in the user's data is named by a stable hash.** It is the first 16 bytes of the SHA-256 hash of the UTF-8
  bytes of the normalized root path, written as 32 lowercase hexadecimal characters.
- **The name of an ASCII path is the same in every process, run and .NET version.** A standard defines SHA-256, and
  `string.GetHashCode` has no such guarantee. Sixteen bytes keep the name short enough for a folder and make a
  collision between two roots impossible in practice.
- **The comparison policy decides which roots share a folder.** Where the policy ignores case, the path is
  upper-cased with the invariant culture first, the way `StringComparison.OrdinalIgnoreCase` compares, so
  `C:\Maps`, `c:\maps` and `C:\Maps\` name one folder. Where it does not, they name different folders.
- **A later Unicode version can change the name of a path with a non-ASCII letter.** Where the policy ignores case,
  upper-casing follows the Unicode data of the runtime, so a character whose casing a later version adds changes the
  hash of a root that holds it, and the workspace then starts with no state.
- **Leave the state folder out of every list and watcher of the workspace.** Each save changes a file in it, so a file
  list, a file watcher, a project scan and a language server that index the root see the change. `StateFolderPath` names
  the folder. A host that keeps the folder inside the workspace also ignores it in version control, which the store
  can do when it [marks the folder](#mark-the-folder).

Pass one `LocalPathComparisonPolicy` to every component that compares paths, as the
[local paths guide](LocalPathsGuide.md) says, and pass it to the store as well.

## Mark the folder

A state folder inside the workspace lands in version control and shows in the file list of the user. A
`WorkspaceStateStoreOptions` makes the store hide the folder and write an ignore file into it in the write that
creates it:

```csharp
var options = new WorkspaceStateStoreOptions { HideFolder = true, IgnoreFileContent = "*\n" };
var marked = WorkspaceStateStore.CreateInWorkspace(rootFolder, ".myapp", policy, options);
```

A host whose state folder is nested names the folder that holds it, and the store marks that folder instead, so the
patterns of the ignore file are relative to it:

```csharp
var nested = new WorkspaceStateStore(
    rootFolder,
    Path.Combine(rootFolder, ".myapp", "state"),
    policy,
    new WorkspaceStateStoreOptions
    {
        ContainerFolderName = ".myapp",
        HideFolder = true,
        IgnoreFileContent = "/state/\n",
    });
```

- **The default marks nothing.** The factories and the constructor accept the options and touch nothing on disk.
- **The write that creates the state folder marks once.** A state folder that exists is left alone, so a user who
  makes it visible or edits the ignore file keeps the change. A state folder that is deleted is marked again by the
  write that creates it, and so is a container that exists, because the container is marked whenever the write creates
  the state folder below it.
- **`HideFolder` sets the hidden attribute of Windows.** It does nothing elsewhere, where a leading dot in the folder
  name hides it, and a folder that is hidden already stays so.
- **An ignore file that exists is never replaced.** The store creates the file only when the name is free, writes the
  text as given in UTF-8 without a byte order mark, and leaves the line terminator to the host. The content `*`
  ignores the whole folder, the ignore file included, and `/state/` ignores one folder below the marked one.
- **The container is a name below the root.** `ContainerFolderName` is one folder name directly below the root folder,
  and it names the state folder itself or a folder that contains it. Any other name throws an `ArgumentException`
  from the constructor or the factory, because the options never mark a folder that the host did not choose for its
  state. The write creates the whole path.
- **A mark that fails fails the write.** The write reports `Failed` with the exception and writes no state file. The
  store hides the folder before it writes the ignore file and deletes an ignore file that it half wrote, so the state
  folder that the write created is empty, and the write removes it. The next write then marks the folder again. A
  marked folder that is a link is refused as a state folder is.

## Keys

`TryGetKey` maps the path of a document to the key that names it in the state files, and `TryGetFilePath` maps it back:

```csharp
inWorkspace.TryGetKey(@"C:\Maps\Rooms\Hall\door.map", out string key);   // "Hall/door.map"
inWorkspace.TryGetKey(@"D:\Other\door.map", out string outside);         // @"D:\Other\door.map"
inWorkspace.TryGetFilePath("Hall/door.map", out string filePath);        // @"C:\Maps\Rooms\Hall\door.map"
```

- **A document below the root is keyed by its path from the root, written with slashes.** A workspace that is copied or
  moved keeps its keys, and a key reads the same on every operating system.
- **A document elsewhere is keyed by its normalized full path.** It is stored and not refused, and a relative key never
  equals it, because a relative key is not fully qualified.
- **A full-path key comes back as it was stored, whoever wrote it.** The state file lives in the workspace, so a hostile
  workspace can store `//server/share/x` or another path outside the root, and `TryGetFilePath` returns it as the path
  `\\server\share\x`. A host that opens the paths of its restored state checks that each one lies below the workspace
  root, or is a local path, before it opens the file.
- **A key keeps the casing of the path it was made from.** Compare keys with `PathComparison` and never with `==`.
  The comparer decides whether `Hall/Door.map` and `hall/door.map` name one document.
- **A path that cannot be keyed reports `false`.** A blank, relative, stream or device path, and the root folder itself,
  have no key. A key that leaves the root through `..` has no path, as a hand-edited file may hold.

## Files

A state file has a name with its extension, and the store holds no schema: a file belongs to the code that names it. The
overloads that take bytes store any form. The overloads that take a `JsonTypeInfo<T>` store a JSON document, and a
source-generated context supplies the metadata, so a typed file needs no reflection:

```csharp
[JsonSerializable(typeof(TabsState))]
internal sealed partial class TabsStateSerialization : JsonSerializerContext;

await state.WriteAsync("tabs.json", tabs, TabsStateSerialization.Default.TabsState);
WorkspaceStateReadResult<TabsState> read = await state.ReadAsync("tabs.json", TabsStateSerialization.Default.TabsState);
```

| Member | What it does | Outcomes |
| --- | --- | --- |
| `ReadAsync` | Reads a file, as bytes or as a decoded document | `Read`, `Missing`, `Failed`, `Undecodable`, `Canceled` |
| `WriteAsync` | Replaces a file whole and creates the state folder when it is missing | `Written`, `Failed`, `PublishStateUnknown`, `Canceled` |
| `UpdateAsync` | Reads the document, lets a callback change it and publishes the result whole | `Written`, `Unchanged`, `Failed`, `Undecodable`, `PublishStateUnknown`, `Canceled` |

- **A failure is a result and not an exception.** An unreadable file, a read-only folder and a canceled token end the
  call with the outcome and the exception, as `AtomicFileWriter` of `Nickelony.Toolkit.AtomicFiles` does.
- **`Succeeded` answers whether a write or an update did what it was asked to.** It is `true` for `Written` and for
  `Unchanged`, so a host that reports a failure writes `if (!result.Succeeded)` and never forgets that an update that
  changed nothing is a success.
- **The outcome enums can grow.** A host that switches over `WorkspaceStateReadOutcome` or `WorkspaceStateWriteOutcome`
  keeps a default branch and treats a member it does not know as `Failed`.
- **A bad argument throws.** A name that is not a single portable file name, a name that ends in `.recovered`, and a
  `null` argument each throw.
- **A write publishes through `AtomicFileWriter`.** A reader sees the old file or the complete new one, and a failed
  write leaves the old file.
- **A read waits out a brief hold.** A file that another process holds without sharing, as a backup tool can for a
  moment, is opened again a bounded number of times before the read reports `Failed`.
- **A publish of unknown effect keeps the content beside the file.** When the replace removed the old file and the new
  content could not be moved onto it, the store retries the move, and otherwise moves the content to `{name}.recovered`
  in the same folder and reports `PublishStateUnknown`.
  - The exception names the file that holds the content.
  - Every read of the missing file, by any store or process, reads the recovery file instead, and the next update
    starts from its entries and removes it once it has published the file, so no later save drops what it holds.
  - A file that exists is read in preference to its recovery file.
  - Any other publish error of unknown effect reports `PublishStateUnknown` as well, and a read tells what the file
    holds.
- **A write refuses a state folder or a state file that is a link.** A workspace folder can hold a symbolic link or a
  junction planted before the first write, and a write through it would reach any file the user may write. The check
  runs at each write, and the write or update reports `Failed` with an `IOException` and changes nothing. A read
  follows the link. The recovery file is checked the same way before the kept content moves to it, and a link there
  leaves the content in the staged file named by the `PublishStateUnknown` exception.
- **A missing file is not a failure.** `ReadAsync` reports `Missing`, and `UpdateAsync` passes `null` to its callback.
- **A file that does not decode is undecodable and is left untouched.** A file that is not valid JSON for the
  document, or that holds the JSON value `null`, reports `Undecodable` with the `JsonException`. A host that resets
  damaged state branches on it, because the file was read and is no good.
- **A file that could not be read is a failed read and is left untouched.** An I/O or access failure reports `Failed`,
  and so does a file past the bound that `WorkspaceStateStore.ReadAsync` documents. The file may be fine, so a host
  does not reset it on `Failed`.
- **A failed or undecodable read stops an update.** `UpdateAsync` reports `Failed` or `Undecodable` without calling its
  callback and leaves the file.
- **A write replaces a damaged or oversized file without reading it.** `WriteAsync` is how a host resets one.
- **A write past the bound that a read accepts is refused.** `WriteAsync` and `UpdateAsync` report `Failed` with an
  `IOException` and publish nothing, so the store never writes a file that every later read and update would refuse.
- **A document carries a version that the host checks.** The default JSON contract drops a member that the document
  type does not declare, so an older host that reads and updates a newer file would write it back without that
  member. A host that evolves a file puts a version in the document and treats a version it does not know as a failed
  read, which stops the update, as the bookmark store does.
- **Keep a file small.** Each write costs a device flush, which suits the state a user changes by hand and not a value
  that changes on every keystroke.

## Concurrent saves

A file is shared by every document and by every process that opens the workspace, so a save of one entry reads the
file, changes that entry and publishes the result whole. `UpdateAsync` does exactly that, and it keeps the entries that
other writers made:

```csharp
await state.UpdateAsync("notes.json", NotesSerialization.Default.Notes, notes => notes.With(key, text));
```

- **Inside a process, writes and updates of one file take turns.** The lock belongs to the path and not to a store, so
  two stores over the same folder and two threads lose no entry of each other.
- **The callback runs under that lock, once for each read of the file.** An update that retries runs it again, so the
  callback keeps no state of its own and finishes quickly.
- **Between processes, an update reads the file again when it changed.** The update compares the file with the bytes it
  read immediately before the publish, and starts again, up to a bound, when they differ. After the bound it fails with an
  `IOException`, and the other process's file stays.
- **A write that lands during the publish itself is lost.** This residual race is the window between the comparison and
  the replace of the file. A host that needs more coordinates its processes itself, such as with a named mutex.
- **The callback returns `null` to change nothing.** `UpdateAsync` also reports `Unchanged` when the result equals the
  bytes of the file, so a repeated save costs no device flush.

## Bookmarks

`BookmarkWorkspaceStore` of `Nickelony.CodeKit.Editor` keeps the bookmarks of every document in the file
`bookmarks.json` of a `WorkspaceStateStore`; the [editor navigation guide](EditorNavigationGuide.md#bookmarks) describes the bookmark
stores and their contract.
