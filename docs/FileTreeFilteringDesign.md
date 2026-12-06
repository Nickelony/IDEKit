# File tree filtering - design rationale

A file tree and the file list of a quick open show the entries of the same folder, and a host decides which ones.
This note decides three things: one filter of the host for both, a change of that filter while the tree is open, and a
dimmed state for an entry that the filter marks. It also decides the first kind of row decoration that any source can
give, and a fuzzy mode of the filter on type that highlights what it matched. It covers why, the filter, the reload, the
row decoration, the fuzzy mode, the file list, the solution view, the decisions and the rejected alternatives.

## 1. Why a filter of the host

Three things narrow what a tree shows, and each is fixed when the source is made:

| Lever | It does | It cannot |
| --- | --- | --- |
| `ExcludeGlobs`, read by a `PathGlobFilter` | Leaves out the entries whose name or path matches a glob. | Include only the files that match, read an attribute, or know a project. |
| `HonorGitIgnore`, read by a `GitIgnoreFilter` | Leaves out what the `.gitignore` files name. | Show the entry dimmed, as Visual Studio Code shows an ignored file. |
| `FileTreeSourceOptions` | Holds both, and the options are an immutable record. | Change while the tree is open. |

Hosts need more than that. The script explorer of TombIDE shows only the files of its script language, `*.lua`
or `*.txt`, and hides one folder by the end of its path. An IDE hides the files that no project owns, and only
the host knows the projects. A "Show all files" switch must flip between hiding and dimming those files, and
the tree must keep its expanded folders, its selection and its current row. The filter on type matches a substring
of the name, but the file list of the quick pick matches fuzzily through `Nickelony.Toolkit.FuzzyMatching`, so
one folder gets two searches that disagree about what a typed text finds.

## 2. The entry filter

A `FileTreeEntryFilter` of `Nickelony.Toolkit.FileEnumeration` decides for one entry whether it is `Shown`,
`Dimmed` or `Hidden`. It sits beside the globs and the ignore rules, which stay as they are, and it is the one
lever that changes while a tree is open.

```csharp
// The script files of a Lua project, and no folder that ends in Scripts/Engine.
var scripts = new PathGlobFilter(["*.lua"], LocalPathComparisonPolicy.CaseInsensitive);

var filter = new FileTreeEntryFilter((entry, relativePath) =>
    entry.IsDirectory
        ? (relativePath.EndsWith("Scripts/Engine", StringComparison.OrdinalIgnoreCase) ? Hidden : Shown)
        : (scripts.Matches(relativePath) ? Shown : Hidden));
```

- **The rule reads the entry and its path.** The delegate receives the `FileTreeEntry`, which carries the full
  path, the name, the folder flag and the attributes, and the path below the root, written with slashes as
  `PathGlobFilter` writes it.
- **A rule decides what a glob cannot.** An include-only filter, a folder hidden by the end of its path, a
  hidden or system attribute, and the members of a project, which the host's closure knows, are all decided
  here.
- **The listing carries the attributes.** `FileTreeEntry.Attributes` comes from the folder enumeration, so
  reading it costs no second call per entry. The reparse-point attribute is cleared, because the listing
  leaves out links and a cloud-sync placeholder is no link. On Unix the runtime reports a name that starts
  with a dot as hidden.
- **An entry is evaluated after the globs and the ignore rules.** Whatever either excludes is gone before the rule
  runs. The rule never sees the root item.
- **Hidden prunes.** A hidden folder is not entered, so everything below it is hidden too, and a large hidden
  folder costs no read.
- **A shown folder is always entered.** It is entered whether or not it holds a shown file, so an include-only
  filter returns `Shown` for the folders and decides the files. A folder with no match shows empty, as the
  script explorer of TombIDE shows it.
- **Dimmed inherits.** An entry below a dimmed folder is dimmed, and no rule can undim it, because a folder that a
  filter marks marks what it holds. A compact row is dimmed when its deepest folder is.
- **Nesting and compact folders read the listing after the filter.** A hidden file nests nothing, and a folder
  that holds one shown folder folds with it.
- **The rule runs on any thread and must never throw.** The tree and the file list each evaluate on a pool
  thread, so a rule that reads state of the host reads it safely. A rule that throws fails the load of its
  folder, which the tree shows as an error row and the file list reports through `reportFault`.
- **Find in files reads no entry filter.** The filter belongs to what a host shows, and a search that must reach
  a hidden file uses the globs of its own options.

## 3. A change while the tree is open

`FileTreeEntryFilter.Invalidate` tells every tree and file list that uses the filter that its answers changed. A
host with the state in its closure sets the state and calls it once:

```csharp
Volatile.Write(ref showAll, true);
filter.Invalidate();                    // the tree reloads in place, and the file list walks again
```

The `FileTreeSource` of the tree reacts on the thread that called, in this order:

1. It drops the index of the filter on type, because the index holds the entries of the old answers.
2. It raises a reset, after it reads the top level again when it has no root item.
3. It raises an invalidation for each folder it listed since the last change, shallowest first, and forgets the
   list; the folders that the controller expands read again through `GetChildrenAsync` and enter the list anew.

The controller does the rest, with the rules it applies to any reload:

| State | After the change |
| --- | --- |
| Expanded folder that stays | Stays expanded, with its expanded subfolders. |
| Expanded folder that a rule hides, then shows again | Expands again, because the expand state is kept by key. |
| Selected or current item that stays | Stays selected and current. |
| Selected item that goes | Leaves the selection; a current row that goes moves to the nearest row. |
| Folder that was loaded and is not expanded | Is forgotten and read when it expands. |

The source reads nothing on the calling thread but the top level of a source with no root item; every other
folder reads on a pool thread, so a switch pressed on the UI thread does not wait for a slow folder. The
reload reads each expanded folder once and nothing else.

Why the source raises the invalidations and the controller does not: only the source knows which folders it listed,
and a solution view of several sources forwards the invalidation of each project unchanged, so a switch of one
project's filter reloads that project's rows and no others (section 7).

## 4. The row decoration

An entry that the filter marks `Dimmed` shows instead of hiding. The dimmed row is the first kind of
decoration, which is how any source marks a row without changing what the row is. The status of a version
control system (a color, a letter such as `M`, `U` or `A`, a tooltip, and the folders that hold a change) and
the problems of a file (an error in red) need the same four things as a dimmed row. So one seam serves them
all, as the file decorations of Visual Studio Code serve its explorer.

```csharp
public sealed record TreeListDecoration
{
    public TreeListDecorationKind Kind { get; init; }        // None, Dimmed; a later kind adds a member
    public string? Badge { get; init; }                      // a short text at the right edge, such as "M"
    public string? Tooltip { get; init; }                    // a line below the tooltip of the item
    public bool PropagateKindToAncestors { get; init; }     // the folders above show the kind of the item
    public static TreeListDecoration Dimmed { get; }
}

public interface ITreeListDecorationSource<TKey> where TKey : notnull
{
    event EventHandler? DecorationsChanged;                  // the rows repaint; no folder reloads
    TreeListDecoration? GetDecoration(TKey key);
    IReadOnlyList<TKey> GetPropagatingKeys() => [];          // the keys whose decoration propagates
}
```

- **The key is the key of the tree.** A source answers for a key, so a package that knows only paths can
  decorate a file tree without knowing its items. The controller takes one `ITreeListDecorationSource<TKey>`
  as an optional argument and reads it for each row it shows, on the thread of the controller.
- **A change repaints and reloads nothing.** `DecorationsChanged` may be raised on any thread, and the
  controller hands it to its dispatcher, as it does a change of the items. The window reads the rows of its
  viewport again, so a status change for a thousand files costs one repaint and no folder read.
- **An item can carry a decoration.** `TreeListItemDescriptor.Decoration` is the decoration that comes with
  the item, and the entry filter uses it: `FileTreeItem.IsDimmed` becomes `TreeListDecoration.Dimmed` in
  `Describe`.
- **The source wins over the item.** The decoration of the source replaces the one of the item, because the
  source changes while the item does not. A row with neither uses the propagated kind of its descendants.
- **Propagation reaches the ancestors.** For each key of `GetPropagatingKeys`, the controller asks the
  `ITreeListAncestorSource<TKey>` of the item source for its ancestors.
- **A propagated kind is the strongest below.** A row with no decoration of its own takes the strongest kind
  among the propagating decorations below it, without the badge and the tooltip, as a folder of Visual Studio
  Code takes the color of the changed file inside it. The kinds are ordered from the weakest to the strongest.
- **A source that propagates nothing costs nothing.** It keeps the default of `GetPropagatingKeys`.
- **The row carries the result.** `TreeListRow.Decoration` is the decoration the row shows. The window draws a
  kind as a state of `TreeListRowElement`: the property `DecorationKind` in WPF, and in Avalonia the
  pseudo-class named for the kind, `:dimmed` for `Dimmed`.
- **A kind has its own text color.** The color is the key `TreeListRowElementForeground` followed by the kind,
  which a theme defines in every variant. So a later kind adds a key, a trigger or a selector and a
  pseudo-class, and no member of the value, the interface or the controller.
- **The badge is an optional part.** The default template names `PART_Badge`, a text block docked at the right
  edge, and a template that lacks the part shows no badge.
- **The badge takes the color of the kind.** It shows `Badge` and inherits the foreground of the row. The
  tooltip of the row adds the tooltip of the decoration on a line of its own.
- **A dimmed item stays whole.** It selects, drags, renames and opens like any other item, and the filter on
  type finds it. Dimmed is not read-only, which marks an item the user cannot change. A selected dimmed row
  reads as selected, because the selection colors win over the kind's color.
- **One source serves a controller.** A host with a version control source and a problems source combines them
  in one `ITreeListDecorationSource<TKey>`, because which of two decorations of one key wins is the decision of the
  host: a conflict against an error, a badge against another.

### 4.1 How a version control source plugs in

A package that reads the status of a repository implements `ITreeListDecorationSource<string>` over the paths
of the tree. `GetDecoration(path)` looks the path up in its status table and returns a decoration with the
kind of the status, a badge of one letter, a tooltip such as "Modified" and `PropagateKindToAncestors`.
`GetPropagatingKeys` returns the paths of the changed files, and the source raises `DecorationsChanged` after
each read of the status.

The host passes the source to the controller. The tree then colors a changed file, writes its letter at the
right edge, and colors each folder above it, whether or not the folder was opened. The ignored files of the
repository come from the entry filter as `Dimmed`, or from the source as a later kind.

Kinds such as `Added`, `Modified`, `Removed` and `Conflict` join the enum as additive members, each with its
key in the theme. Nothing else of the tree list changes.

## 5. The fuzzy mode of the filter on type

`TreeListFilterMode` has two values, `Substring`, which stays the default, and `Fuzzy`. A host reads
`ITreeListController.FilterMode` and changes it with `SetFilterMode`, as it reads `FilterText` and changes it with
`SetFilterText`, and the filter box needs no change.

```csharp
controller.SetFilterMode(TreeListFilterMode.Fuzzy);
controller.SetFilterText("ftsrc");      // keeps FileTreeSource.cs, with F, T, S and "rc" matched
```

- **One matcher serves every place that matches a name.** A `TreeListFilterMatcher` is built from a
  `TreeListFilterQuery`, which holds the text and the mode.
- **Each mode matches by its own rule.** `Substring` finds the text ignoring case and scores a match at the
  start of the name above one inside it. `Fuzzy` asks a `FuzzyMatcher` in text mode, so the characters of the
  text appear in the name in order.
- **The answer has two parts.** It answers a score and, for a row, a `FuzzyMatch` with the matched ranges.
- **The rows keep the order of the tree.** A tree has a structure, so the filter hides the rows that do not match
  and keeps the rest where they are. The score decides which matches the controller loads when a source returns
  fewer than there are.
- **A source gets the query.** `ITreeListFilterSource.FindMatchesAsync` takes a `TreeListFilterQuery` and returns at
  most `MaxFilterMatches` of the best matches: the names that start with the text first in `Substring`, the highest
  scores first in `Fuzzy`, ties in the order of the tree. The index of `FileTreeSource` ranks with the same matcher.
- **A row carries the ranges of its own label.** `TreeListRow.MatchRanges` holds the ranges of the label that
  the query matched, and it is empty for a row that stays only because a descendant matched.
- **Both modes highlight alike.** The window draws a matched run in bold, as the quick pick does, so both
  modes share one path and no key is added. A compact row maps the ranges of its joined label onto its
  segments.
- **The text splits in one place.** `HighlightSplitter` cuts a text into plain and highlighted runs by ranges, handles a
  range that splits a surrogate pair, and serves the quick pick and the tree list, so it lives in
  `Nickelony.Toolkit.FuzzyMatching`, which defines the range.

## 6. One filter for the tree and the file list

`FileTreeSourceOptions.EntryFilter` and `FileQuickPickOptions.EntryFilter` take the same object, so one
`Invalidate` reloads the tree in place and makes the file list walk again, and both show the same entries.

- **The list holds the entries the tree shows at full strength.** The list leaves a dimmed entry out, as the
  "go to file" of an IDE leaves out the files that no project owns, and everything below a dimmed folder stays
  out with it.
- **A disabled row cannot be accepted.** A row of the quick pick is either enabled or disabled, and a dimmed
  entry therefore has no row that says "listed, and pickable less".
- **The walk applies the filter.** `FileTreeWalker.EnumerateFiles` uses the filter and enters only shown folders. The tracker
  of the file list passes the filter to every walk, so a hidden folder costs no read.
- **A change that a watcher reports is checked against the filter.** The tracker reads the attributes of the
  path and of each folder above it, once for each folder in a batch, so a created file in a hidden folder
  never enters the list.
- **A change of the filter walks again.** It makes the tracker walk again, which raises `ItemsChanged` and
  `FilesChanged`, and the controller refreshes the open quick pick by itself, as it does for any change of the files.
- **The recent files follow the list.** A recent path that the list does not hold is left out, so a
  hidden file leaves the recently opened group unless a document of it is open.

## 7. A tree of several projects

A solution view gives each project its own `FileTreeSource` over its folder, so each project uses its own filter
and a switch of one project's filter does not reload another. The source of the view forwards the reset and the
invalidations of a project with the project in the key, which is all the reload needs. The expand state, the
selection and the current row of the rows of the other projects do not move, and the rows of the project stay expanded
where the filter still shows them.

## 8. Rejected alternatives

| Alternative | Why not |
| --- | --- |
| Replace the globs and the ignore rules by the entry filter | They are declarative, cheap and shared with find in files. The filter sits beside them. |
| An interface that a host implements, with its own `Changed` event | Every host would repeat the event. One class over one delegate has two members, and the host state lives in the closure. |
| A settable rule that swaps the delegate | The host that reads its own state must still notify, so the swap adds a second lever for no case. |
| A boolean answer and a second rule for dimming | One decision per entry reads three states in one place, and a second rule could disagree with the first about one entry. |
| A deep reset in the controller | It changes what a reset costs for every source, and the source already knows the folders it listed. |
| Reading the attributes of each entry with `GetAttributes` | The listing carries them, and a second call per entry doubles the reads of a large folder. |
| Listing the dimmed entries of the file list as disabled rows | A disabled row cannot be accepted, so the file could not be opened from the list. |
| Ordering the rows of a filtered tree by score | The rows of a tree stay under their folders. The score picks the matches that load. |
| A color key for the matched run | The quick pick draws bold without one, and a second look for the same idea would need its own variants. |
| Highlighting in the fuzzy mode only | The substring mode matches one range, and one path for both has no case to special-case. |
| A filter mode in `TreeListControllerOptions` | The mode changes while the tree is open, so it is a state of the controller, as the text is. |
| A flag on the descriptor for each feature (`IsDimmed`, `IsModified`, `IsError`) | Each kind would add a member to the descriptor, the row, the element and every engine. One value and one source serve every kind. |
| A free color in the decoration | A theme could not restyle it, and high contrast could not replace it. A kind is named, and each theme gives it a color. |
| A string tone resolved to a theme key at run time | The parity guard reads a fixed set of keys, and a key that no variant defines resolves to nothing without a message. |
| Decorations stored on the items | A status that changes would reload folders to repaint a row. A source keyed by the key of the tree repaints only. |
| Propagation computed by the source | Each source would repeat the walk to the ancestors. The controller owns the ancestors of the keys it shows. |
| Several sources in one controller | The order of two decorations of one key is the decision of the host, so the host combines them. |

## 9. Where each part goes

| Part | Package |
| --- | --- |
| `FileTreeEntryFilter`, `FileTreeEntryVisibility`, `FileTreeEntry.Attributes`, the filter of `FileTreeWalker.EnumerateFiles` | `Nickelony.Toolkit.FileEnumeration` |
| `HighlightSplitter` | `Nickelony.Toolkit.FuzzyMatching` |
| `TreeListFilterMode`, `TreeListFilterQuery`, `TreeListFilterMatcher`, `TreeListRow.MatchRanges`, `TreeListDecoration`, `TreeListDecorationKind`, `ITreeListDecorationSource`, `TreeListItemDescriptor.Decoration`, `TreeListRow.Decoration` | `Nickelony.Toolkit.TreeList` |
| `FileTreeSourceOptions.EntryFilter`, `FileTreeItem.IsDimmed`, the reload and the fuzzy index | `Nickelony.Toolkit.TreeList.Files` |
| `FileQuickPickOptions.EntryFilter` | `Nickelony.Toolkit.QuickPick.Files` |
| The decoration state, the badge part and the matched run of a row | `Nickelony.Toolkit.TreeList.Wpf` and `Nickelony.Toolkit.TreeList.Avalonia`, from one shared source |

The [tree list guide](TreeListGuide.md#files) owns the calls, and the [quick pick palette
guide](QuickPickPaletteGuide.md#files) owns the file list.
