# Local paths guide

`Nickelony.Toolkit.LocalPaths` gives a local file-system path one spelling and one identity, so every part of an
application agrees on which paths are the same file. It normalizes a path, compares two paths by a case rule the host
chooses, tests whether a path lies below a folder, finds the casing of a path on disk, and converts a path to a `file:`
URI and back. It tells a link from the other entries of a folder, finds where a path finally leads through links, and
names a document that is not a file by URI. It also tells where files will be once the changes of a step ran. This guide
owns the case policy, the identity rule, the link test, that forecast, the final target of a path, the URI rules and the
document identity. The package references nothing, so a host with no editor can use it as it is.

## Example

```csharp
using Nickelony.Toolkit.LocalPaths;

LocalPathComparisonPolicy policy = LocalPathComparisonPolicy.ForCurrentPlatform;

string map = LocalPath.Normalize(@"C:/Maps/../Maps/Level.map");                   // C:\Maps\Level.map
var known = new HashSet<string>(policy.Comparer) { map };

bool same = known.Contains(LocalPath.Normalize(@"c:\maps\LEVEL.MAP"));              // true on Windows and macOS
bool inside = LocalPath.IsFolderOrDescendant(map, @"C:\Maps", policy);              // true
string? where = LocalPath.DescribeFolder([@"C:\Maps"], @"C:\Maps\Rooms", policy);   // "Rooms"
```

## The identity rule

A path names one file in many spellings: `C:/Maps/../Maps/Level.map`, `c:\maps\level.map` and `C:\Maps\Level.map\` can
all be the same file. A host that keys a dictionary, a cache or an open-file list by path normalizes it first and
compares the result with a `LocalPathComparisonPolicy`.

- **A path must be fully qualified.** A relative path resolves against the current directory of the process, which
  would make its identity depend on ambient state, so `Normalize` and `LocalPathCasingResolver` throw for it and
  `TryNormalize` returns `false`.
- **Normalizing keeps the casing.** The result has unified separators and no trailing separator, and it keeps the
  input casing, so compare normalized paths with a policy and never with `==`.
- **A stream or a device is not a file path.** On Windows `Normalize` throws `NotSupportedException` for a colon after
  the volume identifier (`c:\a.lua:stream`) and for a path that the operating system resolves to a device
  (`c:\NUL`), and `TryNormalize` returns `false`. The package keeps no list of reserved names, because which names are
  devices depends on the Windows version.
- **An extended-length path is its standard path.** On Windows `Normalize` returns `\\?\C:\a.lua` as `C:\a.lua` and
  `\\?\UNC\server\share\a.lua` as `\\server\share\a.lua`, so both spellings of a file are one identity and the text
  of its file URI reads back to the same path. A `\\?\` path that names a volume without a drive letter or a share, and
  an NT path (`\??\C:\a.lua`), is no file path, and `Normalize` throws `NotSupportedException` for it.
- **`LocalPath` never reads the disk.** Only `LocalPathCasingResolver` does.

## The case policy

A `LocalPathComparisonPolicy` decides whether two normalized paths are the same file. `ForCurrentPlatform` ignores
case on Windows and macOS and compares ordinally elsewhere, and `CaseInsensitive` and `CaseSensitive` fix the rule for a
host that knows its volume.

- **The rule is an assumption.** The policy never probes the volume, so a case-sensitive volume on Windows or a
  case-insensitive one on Linux compares by the wrong rule.
- **The policy covers case only.** It does not normalize Unicode, so the NFC and NFD spellings of one macOS file are two
  paths.
- **Every component that compares paths needs the same policy.** Pass one `LocalPathComparisonPolicy` to all of them,
  because two components with two rules disagree about which documents are open.

## Below a folder

The part of a path below a folder comes from the same rule, so a key or a glob does not strip the folder by hand.
`Path.GetRelativePath` cannot stand in for it, because it compares ordinally on a Unix-like system and answers `..` for
a path outside:

```csharp
bool below = LocalPath.TryGetRelativePathWithSlashes(@"C:\Maps\Rooms\A.map", @"C:\Maps", policy, out string key);
// true, key is "Rooms/A.map"

string moved = LocalPath.Rebase(@"C:\Maps\Rooms\A.map", @"C:\Maps", @"D:\Backup", policy);
// D:\Backup\Rooms\A.map
```

## Casing on disk

A path written in another casing, such as one typed on Windows, fails to open on a case-sensitive file system.
`LocalPathCasingResolver` lists the folders on the way and returns each segment as the disk spells it. `Resolve` takes a
fully qualified path, and `ResolveEntry` takes a fully qualified folder and the name of an entry in it, here a folder
`projectFolder` that holds `Maps/Level.map`:

```csharp
string onDisk = LocalPathCasingResolver.Uncached.Resolve(Path.Combine(projectFolder, "maps", "LEVEL.MAP"));
string entry = LocalPathCasingResolver.Uncached.ResolveEntry(Path.Combine(projectFolder, "Maps"), "LEVEL.MAP");
// both: <projectFolder>/Maps/Level.map
```

- **Where a folder holds several spellings of a name, the spelling named wins.** Otherwise, the first in ordinal order
  wins, whatever order the folder lists them in.
- **A segment that does not exist keeps its casing**, and so does everything below it.
- **On a case-sensitive file system an existing entry wins.** A name that differs from an entry only in case resolves to
  that entry, so a path about to be created in another casing names the file that exists.
- **`Resolve` lists every folder on the way.** The cost grows with the entry count of each ancestor, so a caller that
  holds the resolved folder calls `ResolveEntry`, and one that resolves many paths uses a new instance.
- **`Uncached` sees every change and is safe to share.** `new LocalPathCasingResolver()` lists each folder once and keeps the
  listing, so it never sees a file created after that, and it is not safe to share between threads. Use one for a
  phase that writes no file.

## Links

A walk over a folder skips a symbolic link or a junction, because a link can loop or lead out of the root, and it
cannot test the reparse-point attribute alone. Windows sets that attribute on entries that read as ordinary files and
folders and have no link target, such as a placeholder of a cloud-sync provider (OneDrive files on demand) and a
deduplicated file, and a process in the expose mode of the placeholder compatibility setting sees every file and
folder of a synced folder with it. `FileSystemLinkProbe` reads the reparse tag of an entry that carries the attribute
and nothing else, so a walk skips the links and lists the placeholders. Here `folder` is the folder to walk:

```csharp
using System.IO.Enumeration;
using Nickelony.Toolkit.LocalPaths;

var options = new EnumerationOptions { AttributesToSkip = 0, RecurseSubdirectories = true };

IEnumerable<string> files = new FileSystemEnumerable<string>(folder, static (ref FileSystemEntry entry) => entry.ToFullPath(), options)
{
    ShouldIncludePredicate = static (ref FileSystemEntry entry) => !entry.IsDirectory && !FileSystemLinkProbe.IsLink(ref entry),
    ShouldRecursePredicate = static (ref FileSystemEntry entry) => !FileSystemLinkProbe.IsLink(ref entry),
};
```

- **An entry without the attribute costs no call.** The probe answers `false` from the attributes that the caller or the
  enumeration already has.
- **A name-surrogate tag makes a link.** A symbolic link and a junction carry one, and a placeholder and a deduplicated
  file carry another kind, so they are listed.
- **Reading the tag never reads content.** It comes from the listing of the folder that holds the entry, so a
  placeholder stays online only, and the process needs no right on the entry itself.
- **An entry whose tag cannot be read counts as a link.** A walk skips what it cannot show to be an ordinary entry. The
  framework reports a junction whose reparse data the process may not read with no link target, as it does a folder,
  so the probe does not rely on the link target on Windows. The name of the entry that the listing answers with must be
  the name that was asked for, so a short name or a pattern is a link, and so is a device path such as `\\.\nul`.
  A root and a dot segment (`.` and `..`) as the last segment count as a link, since they name no entry by their own
  spelling. A name that the listing cannot find counts as a link in both forms, because the caller found the entry a
  moment ago: it was removed or renamed, or Win32 reads the spelling as another name, as `J.` for the junction `J`. The
  path form trusts the spelling it is given, so a caller passes the path it read the attributes of. A Unix-like system
  has symbolic links only, and there an entry with the attribute and no readable link target counts as a link too.
- **The last segment keeps its trailing dots and spaces.** The probe looks the name up as spelled, in the
  extended-length form, so a junction named `x.` or `s ` is found and not the entry `x` or `s`.
- **A path form takes the attributes of the caller for the first test only.** `IsLink(path, attributes)` serves a caller
  that read them to tell a folder from a file. On Windows the probe reads the attributes again from the listing, for an
  entry that carries the attribute, because they come with the reparse tag.
- **The answer is one moment.** A path that is replaced by a link after the probe answered is a link that the probe did
  not see. A caller that must resist a concurrent change checks the final path of a handle it holds, as
  `LocalPath.TryGetFinalPath` does.

## Items in use

A run of several steps cannot take back the steps before one that fails, so it asks first whether the system
would let an item go, and whether the folder that it goes to would take it. `HeldItemProbe.FindHeldItem` answers with the
item that would refuse a move or a delete, with a free path whose folder would refuse an item, or with `null`:

```csharp
if (HeldItemProbe.FindHeldItem(folder) is { } held)
    Console.WriteLine($"{held} is in use.");
```

- **On Windows it opens each item for a delete, and changes nothing.** That is refused for an item that a
  program keeps open without sharing it for a delete, and for one that this process may not delete. The probe
  looks at every item below a folder and at no target of a link, and it downloads nothing from a cloud
  provider. A scanner holds a file for a moment only, so the probe asks again for a fraction of a second.
- **On Linux and macOS it asks for the right to change the folder of the item.** An open file can be moved and
  deleted there. A folder with the sticky bit, such as `/tmp`, keeps the files of other users in it, and the probe does
  not see that.
- **`null` is no promise.** The answer is one moment, and the probe names no read-only file, which Windows
  moves but does not delete.

## What a step will leave

The changes of one step are checked before the first one runs, so a change that needs a file cannot ask the disk alone: a
change before it can move the file, make it or write it. A `FileForecast` tells what such changes will leave while none of
them ran. It holds the changes only and never reads the disk.

```csharp
FileForecast files = new FileForecast(LocalPathComparisonPolicy.ForCurrentPlatform)
    .AfterMove(oldPath: old, newPath: renamed)
    .AfterWrite(renamed, "new text", isSaved: true);

string? now = files.Find(renamed)?.DiskPath;            // old: the file is still there
string? later = files.Follow(old)?.Path;                // renamed: where the file will be
bool? isTaken = files.WillExist(old, File.Exists);      // false: the move leaves the path free
```

- **A forecast never changes.** Each change gives a new one that shares with the first what stays the same.
- **`Find` asks for a place and `Follow` for an item.** Another item can take the old path of a moved one, so a caller that
  knows a file by its path follows it.
- **A copy comes with content that nobody knows.** `ForeseenItem.IsUnknown` says so, and `WillExist` answers `null` below
  such a folder. A caller that needs the content looks when its change runs. An item that comes back from a trash counts
  the same, unless `AfterReturn` gets the path where the trash keeps it: that path is its `DiskPath` until then.
- **An undo entry tells its part with `IForeseeableFileChange`.** The entries of
  [file operations](FileOperationsGuide.md#undo), [workspace edits](DocumentViewsEditsGuide.md#undoing-an-edit-across-files)
  and [documents](DocumentViewsHistoryGuide.md) do. An entry of a host that moves or writes files implements it when
  it can stand in one group with them, because [the undo of some groups is refused](FileOperationsGuide.md#undo) without
  it:

```csharp
internal sealed class ExportEntry(string path, string beforeText, string afterText) : IUndoEntry, IForeseeableFileChange
{
    public FileForecast Foresee(FileForecast files, bool isRedo) =>
        files.AfterWrite(path, isRedo ? afterText : beforeText, isSaved: true);

    // The members of IUndoEntry follow.
}
```

A check gets the forecast from the entries that run before it: `FileForecast.Of(tracker.EntriesAhead, isRedo, policy)`.
Each entry of that list is asked once, however many checks the step has.

## Final paths

`IsFolderOrDescendant` compares text, so a path inside a folder reaches whatever a symbolic link, a junction or a mount
point inside the folder points to, even outside it. `LocalPath.TryGetFinalPath` finds where a path finally leads, and
`IsFolderOrDescendantThroughLinks` compares the final path of a path with the final path of a folder. Here `folder` is a
folder that may hold links, and `requested` is a path that a caller supplied:

```csharp
LocalPathComparisonPolicy policy = LocalPathComparisonPolicy.ForCurrentPlatform;

bool inside = LocalPath.IsFolderOrDescendantThroughLinks(requested, folder, policy);   // false for a link that leads out

if (LocalPath.TryGetFinalPath(requested, out string finalPath))
{
    // finalPath is where the path leads now; a part that does not exist yet is appended to the part that does.
    // A caller that opens the file opens finalPath, and not the text it was given. The normalized path is no
    // substitute on Linux and macOS, where a ".." after a link leaves the place the link leads to.
}
```

- **The nearest existing part is resolved and the rest is appended.** So a file about to be created has a final path, and
  nothing below a missing part is read as a link.
- **Whatever cannot be resolved has no final path.** A dangling link, a loop of links, a part that the process may not
  open or search, a missing drive and a relative path return `false`, and the confinement test counts them as outside.
  They are never read as "no link". `IsFolderOrDescendantThroughLinks` also returns `false` for a relative or blank
  folder.
- **A folder that is itself a link still holds its files.** The test resolves both sides, so a link `work` to
  `D:\Projects\Work` holds `work\a.map`, and `work\out` that leads to `C:\Windows` is outside.
- **On Windows a path is opened only when it is spelled on the volume of the folder.** Opening a path on another
  machine makes the process connect to it, and the connection can authenticate with the credentials of the user, so a
  path such as `\\attacker\share\x` must never reach the disk. `IsFolderOrDescendantThroughLinks` resolves the folder
  first and opens the path only when it is spelled on the drive, or on the server and share, that the folder is written
  on or leads to. Otherwise the path is outside without a call, even when a junction on that drive leads into the
  folder. A pipe (`\\host\pipe\name`), the `IPC$` and `mailslot` shares, a WebDAV host (`\\host@SSL\share`,
  `\\host@8080\share`) and a path with an empty server or share (`\\\srv\share\x`) are refused by both members,
  because they name no file. `TryGetFinalPath` opens any other path it is given, a UNC path included, so a caller that
  checks a path it does not trust uses the confinement member.
- **The gate checks the spelling, not the links.** A symbolic link on the volume of the folder that points to a share is
  followed by the open, so the check can contact that server; creating such a link needs the right to create symbolic
  links. Other platforms have one root and refuse nothing by volume: on macOS `/net/<host>` and on Linux an autofs
  mount contact a host when they are opened, and the check does not refuse them.
- **Open the final path.** The check reads a path as written on Linux and macOS, so the normalized path of
  `/ws/inlink/../x` (`/ws/x`) was never checked and may be a link out of the folder. On Windows the normalized path
  names the same file as the final path.
- **Windows asks the file system.** One open of the existing part reads the final path of the handle, so a symbolic link,
  a junction, a mount point and a junction whose reparse data the process cannot read are all followed, and the
  extended-length (`\\?\`) and UNC spellings come back as the standard path. The path is normalized first, so a `..`
  after a link is collapsed as text, as Win32 does. An existing part is spelled as the disk spells it, so compare with a
  policy.
- **Some final paths are not normalized.** A volume with no drive letter, such as one that is mounted at a folder,
  comes back as `\\?\Volume{...}`, which `Normalize` and `DocumentUri` refuse, so a mount point below a root counts as
  outside it. A mapped or `subst` drive comes back as the share or the folder it stands for.
- **Linux and macOS follow every link of the path.** The walk reads each segment of the path as written, as `realpath`
  does, so a link in the middle of the path counts and not only the last segment, and a `..` after a link leaves the place
  the link leads to: `/work/link/../secret` is the parent of the target of `link`, and not `/work/secret`. A link target
  is read from the folder that holds the link, and a loop of more than 40 links is unresolved. On macOS a temporary
  folder resolves below `/private`.
- **The answer is one moment.** The check stops the links that arrive with content, such as a project in an archive. A
  process that swaps a link between the check and the open of the file is outside what it claims; a host that must
  resist one opens the file without following links. A hard link and a bind mount of Linux are no links that the check
  can see, so it does not tell where they lead.
- **The calls read the disk and block.** They take no cancellation token, keep no state and are safe from any thread, and
  a path on an offline share can block them until the network times out. Each call to `IsFolderOrDescendantThroughLinks`
  resolves the folder again, so a caller that tests many paths against one folder resolves the folder once with
  `TryGetFinalPath` and calls `IsFolderOrDescendant` on the final paths. That suits paths from a source it trusts, because
  only the confinement member keeps a path off the volumes that the folder does not name.
- **A comparer reads the spelling of the final paths.** The overload that takes a `DocumentUriComparer` applies the case
  rule of the volume that the final path names, so a volume that a policy declares by the spelling of a link, or of a
  `subst` drive, does not apply to a path that is reached through it. The agent tools of the editor use that overload for
  their workspace folders.
- **`SymbolicLinkResolver` of `AtomicFiles` answers another question.** It names the file that a write through a link
  lands on, follows the last segment only, and returns the missing target of a dangling link, which is not a
  confinement test.

## File URIs

A dropped file, a saved project or an agent's resource names a file as a `file:` URI. `FileUriConversion` builds one
from a fully qualified path and reads one back with the same guards as `LocalPath`:

```csharp
string uri = FileUriConversion.FromPath(@"C:\Maps\Level 1.map");                  // file:///C:/Maps/Level%201.map

bool local = FileUriConversion.TryGetPath(uri, out string path);                   // true, path is C:\Maps\Level 1.map
bool remote = FileUriConversion.TryGetPath("file://server/share/a.map", out _);    // false
```

- **A remote authority is not a local path.** `TryGetPath` returns `false` for `file://server/share/a.map`, because a
  UNC path can make Windows authenticate to the machine the URI names.
- **`FileUriAuthorityPolicy.AllowRemote` returns the UNC path on Windows only.** Other platforms still return `false`.
  The empty and `localhost` authorities are local under either policy.
- **`TryGetPath` never throws, and `FromPath` throws like `LocalPath.Normalize`.** A URI whose path the rules reject,
  such as a stream name or a device on Windows, returns `false`.
- **`FromPath` escapes `%`, `#` and `?` itself**, so a file name such as `a%41b.txt` survives the round trip.

## Document identity

A language server names a document by URI, and the document is not always a file: an unsaved buffer is
`untitled:Untitled-1`, a revision of a file is a `git:` URI, and a model with no file is an `inmemory:` URI.
`DocumentUri` names any of them, and a `DocumentIdentityPolicy` decides which spellings are one document. The
[provider document internals](ProviderDocumentsInternals.md#document-identity) say what the provider does with the identity.

```csharp
DocumentIdentityPolicy identity = new()
{
    DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive,
    VolumePathComparisons = new Dictionary<string, LocalPathComparisonPolicy>
    {
        [@"C:\wsl"] = LocalPathComparisonPolicy.CaseSensitive,
    },
};

DocumentUri.TryParse("file:///c%3A/wsl/Src/A.cs", FileUriAuthorityPolicy.LocalOnly, out DocumentUri? fromServer);
DocumentUri fromHost = DocumentUri.FromLocalPath(@"C:\WSL\Src\A.cs");
DocumentUri unsaved = DocumentUri.Untitled("Untitled-1");              // untitled:Untitled-1

bool same = identity.Comparer.Equals(fromServer, fromHost);             // true
var titles = new Dictionary<DocumentUri, string>(identity.Comparer) { [unsaved] = "Scratch" };
```

- **A file URI is identified by its decoded path.** `file:///c:/x`, `file:///c%3A/x` and `file:///C:/x` are
  one document, because the specification warns that clients spell the drive colon differently and Windows
  ignores the case of the drive letter. `ToString` returns the form `FileUriConversion.FromPath` builds for
  that path, and `TryParse` rejects what `FileUriConversion.TryGetPath` rejects, such as a remote authority
  under `LocalOnly`.
- **Any other scheme is opaque.** The scheme is lowercased and the percent-escapes are uppercased, and the
  rest of the text, its case included, is the identity. `LocalPath` is `null` for it, so code that opens,
  watches or reads a document as a file branches on `IsFile` and leaves the document alone otherwise. A Windows
  path such as `C:\a.cs`, `C:/a.cs` or the drive-relative `C:a.cs` is no URI, because a one-letter scheme is a
  drive whether a separator follows it or not, and `TryParse` also rejects a backslash.
- **`Untitled` names a document that has no file.** It escapes what a URI reserves, so `Untitled("My file")`
  is `untitled:My%20file`.
- **`DocumentUri` is equal to another URI with the same normalized text.** `Equals`, `==` and `GetHashCode`
  compare that text ordinally, so a record that holds a URI and a default dictionary behave by value. Two
  spellings that differ by case are two URIs here, because whether they are one document depends on the
  policy, so a dictionary or a set of documents uses the `Comparer` of one, as the example shows.

### The policy

A host builds one `DocumentIdentityPolicy` and gives the same instance to every component that compares
documents, because two components with two rules disagree about which documents are open.

- **`DefaultPathComparison` is the case rule of a file path outside every volume.** It defaults to the platform's rule.
- **`VolumePathComparisons` maps the root folder of a volume to its case rule.** A host declares here, for example, a
  case-sensitive Linux folder below a case-insensitive Windows drive. The package probes no volume, because a
  probe is a file-system call that races with the files it asks about.
- **Every other scheme compares ordinally.** The text of the URI is the whole identity.
- **The policy covers case only.** It normalizes no Unicode, so the NFC and NFD spellings of a name are two
  documents.
- **A root is a fully qualified path, and two roots never differ only by case.** The policy throws
  `ArgumentException` for a relative root and for a pair such as `/mnt/Data` and `/mnt/data`, even where the
  file system tells them apart.

A path belongs to the innermost volume that contains it. The volume or the default rule that holds a root
resolves the name of the root, and the rule of the volume resolves everything below it. In the example,
`C:\WSL` and `c:\wsl` are one folder because the default rule ignores case, and `C:\wsl\Src\A.cs` and
`C:\wsl\src\a.cs` are two files because the volume does not. On Windows the drive letter, and the server and the
share of a UNC path, ignore case whichever rule the policy sets, because Windows reads them that way, so a
case-sensitive default never splits `c:\x` and `C:\x` into two documents.

`Comparer` is a `DocumentUriComparer`, which implements `IEqualityComparer<DocumentUri>` and
`IComparer<DocumentUri>` over one comparison key per URI: the scheme, the canonical spelling of the volume
root and the part below it, folded by the rule of the volume. Equality, hash and order read that key, so
documents that compare equal hash alike and sort next to each other. The order is ordinal over the keys and
does not follow the order of the paths on disk. The same policy gives the same instance on every access, and
two policies with the same default and the same volumes are equal.

`GetIdentityKey(uri)` returns that key as text, for a host that names one file or one row per document and wants every
spelling of the document to share it. The draft store of `Nickelony.CodeKit.Documents` hashes it into the name of each
draft file. The key of a policy is stable across versions of the library for that reason, so a store that persists a
hash of it finds its files again after an upgrade. It is no URI and no path, and a host reads nothing out of it.

The comparer also decides which local paths lie under a folder, so a folder operation reads each folder name
by the rule of the volume that holds it. `IsFolderOrDescendant(path, folder)` says whether the path is the
folder or continues it, and `TryGetRelativePath(path, folder, out relativePath)` returns the part below the
folder in the casing of the path. `LocalPath.IsFolderOrDescendant` and `LocalPath.TryGetRelativePath` take a
`LocalPathComparisonPolicy` instead and apply one case rule to the whole path, so these comparer members are the ones
for volumes with different rules.

```csharp
DocumentUriComparer comparer = identity.Comparer;

bool inVolume = comparer.IsFolderOrDescendant(@"C:\wsl\Src\A.cs", @"C:\WSL");        // true: the default rule reads the root
bool sameFolder = comparer.IsFolderOrDescendant(@"C:\wsl\Src\A.cs", @"C:\WSL\Src");  // true: Src matches exactly
bool variant = comparer.IsFolderOrDescendant(@"C:\wsl\SRC\A.cs", @"C:\wsl\Src");     // false: the volume tells them apart
```

A folder above a nested volume holds the documents of that volume, and a folder inside a case-sensitive volume
holds no case variant of its own name.

