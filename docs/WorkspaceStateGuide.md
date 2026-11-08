# Workspace state guide

`Nickelony.Toolkit.WorkspaceState` keeps what an application remembers about a project folder in named files of one
state folder, and maps each document of the folder to a key in them. A host with no code editor takes it alone to keep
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
- **The name of one path is the same in every process, run and .NET version.** A standard defines SHA-256, and
  `string.GetHashCode` has no such guarantee. Sixteen bytes keep the name short enough for a folder and make a
  collision between two roots impossible in practice.
- **The comparison policy decides which roots share a folder.** Where the policy ignores case, the path is
  upper-cased with the invariant culture first, the way `StringComparison.OrdinalIgnoreCase` compares, so
  `C:\Maps`, `c:\maps` and `C:\Maps\` name one folder. Where it does not, they name different folders.
- **A later Unicode version can change a hash.** A character whose casing it adds can change the hash of a root that
  holds it, and the workspace then starts with no state.
- **Leave the state folder out of every list and watcher of the workspace.** Each save changes a file in it, so a file
  list, a file watcher, a project scan and a language server that index the root see the change. `StateFolderPath` names
  the folder. A host that keeps the folder inside the workspace also ignores it in version control.

Pass one `LocalPathComparisonPolicy` to every component that compares paths, as the
[local-path rules](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Nickelony.Toolkit.LocalPaths/README.md)
say, and the store with them.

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
| `ReadAsync` | Reads a file, as bytes or as a decoded document | `Read`, `Missing`, `Failed`, `Canceled` |
| `WriteAsync` | Replaces a file whole and creates the state folder when it is missing | `Written`, `Failed`, `PublishStateUnknown`, `Canceled` |
| `UpdateAsync` | Reads the document, lets a callback change it and publishes the result whole | `Written`, `Unchanged`, `Failed`, `PublishStateUnknown`, `Canceled` |

- **A failure is a result and not an exception.** An unreadable file, a read-only folder and a canceled token end the
  call with the outcome and the exception, as `AtomicFileWriter` of `Nickelony.Toolkit.AtomicFiles` does.
- **A bad argument throws.** A name that is not a single portable file name, a name that ends in `.recovered`, and a
  `null` argument throw.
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
  follows the link.
- **A missing file is not a failure.** `ReadAsync` reports `Missing`, and `UpdateAsync` passes `null` to its callback.
- **A damaged file is a failed read and is left untouched.** A file that is not valid JSON for the document, that holds
  the JSON value `null`, or that another version of the host wrote in a form this one does not know, reports `Failed`.
- **An oversized file is a failed read and is never overwritten.** A read refuses a file past the bound that
  `WorkspaceStateStore.ReadAsync` documents and reports `Failed`, so an update stops there and leaves the file.
- **A failed read stops an update.** `UpdateAsync` fails without calling its callback, so an older version of a host
  never destroys the state that a newer version wrote.
- **A document carries a version that the host checks.** The store reads and writes any JSON, so a host that evolves a
  file puts a version in the document and treats a version it does not know as a failed read, as the bookmark store
  does.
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
- **The callback runs under that lock.** It runs once for each read, so it keeps no state of its own and finishes
  quickly.
- **Between processes, an update reads the file again when it changed.** The update compares the file with the bytes it
  read immediately before the publish, and starts again, up to a bound, when they differ. After the bound it fails with an
  `IOException`, and the other process's file stays.
- **A write that lands during the publish itself is lost.** This residual race is the window between the comparison and
  the replace of the file. A host that needs more coordinates its processes itself, for example with a named mutex.
- **The callback returns `null` to change nothing.** `UpdateAsync` also reports `Unchanged` when the result equals the
  bytes of the file, so a repeated save costs no device flush.

## Bookmarks

`IBookmarkStore` has two implementations in `Nickelony.CodeKit.Editor`, and the choice follows the host:

| Take | When |
| --- | --- |
| `BookmarkWorkspaceStore` | The host has a workspace. It keeps the bookmarks of every document in the file `bookmarks.json` of a `WorkspaceStateStore`, so the folders hold no file per document. |
| `BookmarkSidecarStore` | The host has no workspace and opens single files. It writes the numbers to a sidecar file next to each document. |

```csharp
var bookmarks = new BookmarkWorkspaceStore(inWorkspace);

tracker.RestoreFrom(bookmarks, filePath);      // on load
tracker.SaveTo(bookmarks, filePath);           // after a change
bookmarks.TryRename(oldFilePath, newFilePath); // when a rename gives the document a new path
```

- **A rename carries the bookmarks along.** `TryRename` moves the numbers from the old document identifier to the new
  one.
  - The workspace store moves the key in one publish of the file.
  - The sidecar store moves the old sidecar onto the new name in one step on one volume, so a crash leaves the numbers
    under one name and never under both. Between volumes it writes the new sidecar and then deletes the old one.
  - A failure leaves the numbers of the old identifier whole.
- **The new identifier holds exactly what the old one held.** The bookmarks of the old identifier replace those of the
  new one, and an old identifier with nothing stored clears the new one, so a rename never brings back the entry that
  a deleted document left behind.
- **A host that deletes a document clears its entry.** Saving the empty set through `TrySave` removes the entry, and
  an entry that stays is loaded by the next document that takes the name.
- **A file that does not parse, or has an unknown `version`, fails a load and a save and stays as it is.** Both report
  `false`, so a host that cannot read a newer file never overwrites it.
- **To replace the sidecar store, import once.** Load from the workspace store, and when it holds nothing, load from
  the sidecar store. When that holds numbers, save them into the workspace store and then delete the sidecar by saving
  the empty set through the sidecar store:

  ```csharp
  if (workspace.TryLoad(id, out var numbers) && numbers.Count == 0 && sidecars.TryLoad(id, out var old) && old.Count > 0)
  {
      if (workspace.TrySave(id, old))
          sidecars.TrySave(id, []);

      numbers = old;
  }
  ```

The [editor guide](EditorGuide.md#bookmarks) describes the bookmark model and what a restore can do to a bookmark.
