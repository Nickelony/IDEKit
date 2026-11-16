# Local paths guide

`Nickelony.Toolkit.LocalPaths` gives a local file-system path one spelling and one identity, so every part of an
application agrees on which paths are the same file. It normalizes a path, compares two paths by a case rule the host
chooses, tests whether a path lies below a folder, finds the casing of a path on disk, and converts a path to a `file:`
URI and back. It tells a link from the other entries of a folder, and it names a document that is not a file by URI. This
guide owns the case policy, the identity rule, the link test, the URI rules and the document identity. The package references nothing, so a host with no editor takes it as it is.

## Example

```csharp
using Nickelony.Toolkit.LocalPaths;

LocalPathComparisonPolicy policy = LocalPathComparisonPolicy.ForCurrentPlatform;

string map = LocalPath.Normalize(@"C:/Maps/../Maps/Level.map");                   // C:\Maps\Level.map
var known = new HashSet<string>(policy.Comparer) { map };

bool same = known.Contains(LocalPath.Normalize(@"c:\maps\LEVEL.MAP"));              // true on Windows and macOS
bool inside = LocalPath.IsDirectoryOrDescendant(map, @"C:\Maps", policy);           // true
string? where = LocalPath.DescribeFolder([@"C:\Maps"], @"C:\Maps\Rooms", policy);   // "Rooms"
```

## The identity rule

A path names one file in many spellings: `C:/Maps/../Maps/Level.map`, `c:\maps\level.map` and `C:\Maps\Level.map\` can
all be the same file. A host that keys a dictionary, a cache or an open-file list by path normalizes it first and
compares the result with a `LocalPathComparisonPolicy`.

- **A path must be fully qualified.** A relative path resolves against the current directory of the process, which
  would make its identity depend on ambient state, so `Normalize` and `LocalPathResolver` throw for it and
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
- **`LocalPath` never reads the disk.** Only `LocalPathResolver` does.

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
`LocalPathResolver` lists the folders on the way and returns each segment as the disk spells it. Both calls take a fully
qualified path, here a folder `projectFolder` that holds `Maps/Level.map`:

```csharp
string onDisk = LocalPathResolver.Uncached.Resolve(Path.Combine(projectFolder, "maps", "LEVEL.MAP"));
string entry = LocalPathResolver.Uncached.ResolveEntry(Path.Combine(projectFolder, "Maps"), "LEVEL.MAP");
// both: <projectFolder>/Maps/Level.map
```

- **Where a folder holds several spellings of a name, the spelling named wins.** Otherwise, the first in ordinal order
  wins, whatever order the folder lists them in.
- **A segment that does not exist keeps its casing**, and so does everything below it.
- **On a case-sensitive file system an existing entry wins.** A name that differs from an entry only in case resolves to
  that entry, so a path about to be created in another casing names the file that exists.
- **`Resolve` lists every folder on the way.** The cost grows with the entry count of each ancestor, so a caller that
  holds the resolved folder calls `ResolveEntry`, and one that resolves many paths uses a new instance.
- **`Uncached` sees every change and is safe to share.** `new LocalPathResolver()` lists each folder once and keeps the
  listing, so it never sees a file created after that, and it is not safe to share between threads. Use one for a
  phase that writes no file.

## Links

A walk over a folder skips a symbolic link or a junction, because a link can loop or lead out of the root, and it
cannot test the reparse-point attribute alone. Windows sets that attribute on entries that read as ordinary files and
folders and have no link target, such as a placeholder of a cloud-sync provider (OneDrive files on demand) and a
deduplicated file, and a process in the expose mode of the placeholder compatibility setting sees every file and
folder of a synced folder with it. `FileSystemLinkProbe` reads the link target of an entry that carries the attribute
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

- **An entry without the attribute costs no call.** The probe answers `false` from the attributes of the entry.
- **Reading a link target never reads content.** It opens the entry itself, so a placeholder stays online only.
- **A link target that cannot be read counts as a link.** A walk skips what it cannot show to be an ordinary entry.
- **A path form takes the attributes the caller read.** `IsLink(path, attributes)` serves a caller that read them to
  tell a folder from a file, so the probe reads none again.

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
[provider internals](ProviderInternals.md#document-identity) say what the provider does with the identity.

```csharp
DocumentIdentityPolicy identity = new()
{
    FileDefault = LocalPathComparisonPolicy.CaseInsensitive,
    Volumes = new Dictionary<string, LocalPathComparisonPolicy>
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
  policy, so a dictionary or a set of documents takes the `Comparer` of one, as the example shows.

### The policy

A host builds one `DocumentIdentityPolicy` and gives the same instance to every component that compares
documents, because two components with two rules disagree about which documents are open.

- **`FileDefault` is the case rule of a file path outside every volume.** It defaults to the platform's rule.
- **`Volumes` maps the root folder of a volume to its case rule.** A host declares here, for example, a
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

The comparer also decides which local paths lie under a directory, so a directory operation reads each folder name
by the rule of the volume that holds it. `IsDirectoryOrDescendant(path, directory)` says whether the path is the
directory or continues it, and `TryGetRelativePath(path, directory, out relativePath)` returns the part below the
directory in the casing of the path.

```csharp
DocumentUriComparer comparer = identity.Comparer;

bool inVolume = comparer.IsDirectoryOrDescendant(@"C:\wsl\Src\A.cs", @"C:\WSL");        // true: the default rule reads the root
bool sameFolder = comparer.IsDirectoryOrDescendant(@"C:\wsl\Src\A.cs", @"C:\WSL\Src");  // true: Src matches exactly
bool variant = comparer.IsDirectoryOrDescendant(@"C:\wsl\SRC\A.cs", @"C:\wsl\Src");     // false: the volume tells them apart
```

A directory above a nested volume holds the documents of that volume, and a directory inside a case-sensitive volume
holds no case variant of its own name.

