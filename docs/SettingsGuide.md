# Settings guide

`Nickelony.Toolkit.Settings` keeps one settings document of an application in a JSON file. It reads the file, fills
what is missing from the defaults, replaces the file atomically on a save, and never overwrites a file that it could
not read. This guide owns the rejected-file rule, the load and save outcomes, the normalize step and the reload.
Two adapter packages keep the key-binding overrides and the quick-pick recent items in such a file.

The package references `Nickelony.Toolkit.AtomicFiles`, `Nickelony.Toolkit.LocalPaths` and
`Nickelony.Toolkit.AsyncCoordination` and no UI framework, so an application with no editor takes it as it is.

## Example

```csharp
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Nickelony.Toolkit.Settings;

public sealed class AppSettings
{
    public string Theme { get; set; } = "Light";
    public double FontSize { get; set; } = 14;
}

var options = new JsonSerializerOptions { WriteIndented = true, TypeInfoResolver = new DefaultJsonTypeInfoResolver() };

var store = new JsonSettingsStore<AppSettings>(
    Path.Combine(userDataFolder, "settings.json"),
    (JsonTypeInfo<AppSettings>)options.GetTypeInfo(typeof(AppSettings)),
    createDefaults: () => new AppSettings(),
    normalize: settings =>
    {
        settings.FontSize = Math.Clamp(settings.FontSize, 6, 96);
        return settings;
    });

JsonSettingsLoadResult<AppSettings> load = store.Load();

if (load.Outcome is JsonSettingsLoadOutcome.Rejected)
    statusLine.Show($"settings.json is ignored until it is fixed: {load.RejectionReason}");
else if (load.Outcome is JsonSettingsLoadOutcome.Failed)
    statusLine.Show($"settings.json cannot be opened now: {load.RejectionReason}");

store.Update(settings =>
{
    settings.Theme = "Dark";
    return settings;
});
```

`Update` and `UpdateAsync` run the function on a copy of the current document and save what it returns, without losing a
change that another caller of the same store saved meanwhile. [Why update and not load then
save](#why-update-and-not-load-then-save) says why.

A host that trims or compiles ahead of time passes the `JsonTypeInfo<T>` of a source-generated context instead of the
reflection metadata above.

## Load

`Load` and `LoadAsync` read the file and replace `Current`, and raise no `Changed`: a host that reloads after the first
load, because the file changed on disk, calls `Reload` or `ReloadAsync` (below). The outcome says which of four things
happened:

| Outcome | The file | `Current` becomes | A later save |
| --- | --- | --- | --- |
| `Read` | exists and holds the document | the normalized document | replaces the file |
| `Missing` | does not exist | the normalized defaults | creates the file, and the folder when it is missing |
| `Rejected` | exists and its content could not be read as the document | the normalized defaults | is refused and writes nothing |
| `Failed` | exists and could not be opened or read now | the normalized defaults | is refused and writes nothing |

- **Canceled** is a fifth outcome: the token stopped the load, and `Current` keeps the value it had.
- **The store keeps its own copy.** The document of a load result belongs to the caller, except that of a canceled
  load, whose value is `Current`. `Current` returns a copy that the serializer made, which every reader of `Current` and
  every handler of `Changed` shares, so none of them changes it: a caller that changes settings calls `Update`, or saves a
  document of its own.
- **A member that the serializer skips reads its constructor value in `Current`.** That holds after every load and save,
  for a `[JsonIgnore]` member, a member the type info leaves out, and a value that an ignore condition drops
  (`WhenWritingNull`, `WhenWritingDefault`), including one that `normalize` or `createDefaults` set. A host that keeps
  runtime-only state on the document moves it off the document or recomputes it from `Current`.
- **A file is rejected** when its text is not valid JSON, when it holds the JSON value `null` or a value of another
  shape, when a member has the wrong type, and when it is larger than the bound of the store. `RejectionReason` carries
  the reason and `Exception` the exception, when there is one: the exception of the parser, of a step or of the
  serializer, or an `InvalidDataException` for the bound, and never an `IOException`, which only a failed load carries.
  A member with the wrong type can take its default instead, as [the mismatch policy](#values-of-the-wrong-kind) says.
- **A load fails** when the file cannot be opened or read now, because another program holds it or the user lacks the
  access. `Exception` is the `IOException` or the `UnauthorizedAccessException`, and `RejectionReason` its message.
  The user cannot fix the content, so the host reloads once the file is free: a host that tells a corrupt file from a
  locked one tests the outcome and no longer the type of the exception.
- **The set of outcomes can grow**, so a host that switches over them keeps a default branch.
- **A missing member keeps its default.** The document type declares the defaults as property initializers, so a file
  that omits a member reads with the default of that member.

## The rejected-file rule

A file that the user edited by hand and broke must survive until the user fixes it, because a store that replaced it
with the defaults would erase the user's work. The store therefore refuses every save while the file is rejected.

- **A save returns `Rejected` and writes nothing.** The file stays byte for byte as the user left it.
- **A save before the first load loads first**, so it cannot overwrite a file that would have been rejected.
- **A load or a reload that reads the file, or finds it missing, ends the rejection.** The user fixes or removes the
  file, and the host calls `Reload`. A load that ended as `Failed` refuses saves the same way until a load reads the
  file.
- **`Reject(reason)` rejects the file for the host.** Call it when the host applied a document that read well and
  found it invalid in a way the store cannot see, such as two commands on one key chord.

The rule has no automatic backup, because a copy of a broken file beside it would clutter the folder. A host that wants
one copies the file before it asks the user to fix it.

## Save

`Save` and `SaveAsync` normalize the document, write it through `AtomicFileWriter`, and make a copy of it the current
one. The destination holds the old file or the complete new file whatever happens meanwhile: a crash, a failed write or a
canceled token leaves the old file and the old `Current`. The outcome is `Saved`, `Rejected`, `Canceled`, `Failed`,
`Conflict`, `Merged` or `PublishStateUnknown`; a failed write is a result with the exception, not a throw.

- **Some faults still throw.** `Save` throws, and `SaveAsync` faults its task with, `ArgumentNullException` for a `null`
  document, `InvalidOperationException` when the normalize function returned `null` or the document serializes to the
  JSON value `null` or, for a document that carries a version or merges on a conflict, to no JSON object, and
  `JsonException` or `NotSupportedException` from the serializer, the exceptions `Update` lists.

- **`Failed` says the file is as it was.** The write ended before the final replace took effect, or the final replace
  raised an error of unknown effect and the store read the file back and found the old bytes, so the host may save
  again.
- **`PublishStateUnknown` says the store could not tell what the file holds.** The final replace raised an error that
  does not say whether it took effect, and the store read the file back at once: a file that holds the new bytes ends
  the save as `Saved` (or `Merged`), and a file that holds the old bytes ends it as `Failed`. Only a file that cannot be
  read back, or that holds neither, ends as `PublishStateUnknown`. The store keeps the old document, and the next save
  ends as `Conflict` and reloads the file when it did change, or merges under the `Merge` policy. A host does not reload
  and compare to learn what the file holds.
- **The set of outcomes can grow**, so a host that switches over them keeps a default branch.

A hand edit made after the store last read or wrote the file is never overwritten. The store remembers a hash of the
bytes it saw, and a save compares it with the file once the new content is staged:

- **A changed, created or deleted file ends the save as `Conflict`.** Nothing is written and the file stays as the
  other writer left it.
- **The store takes over what the file holds.** It reloads the file, raises `Changed` with the load, and rejects the
  file when it cannot be read as the document, in which case `RejectionReason` of the save says why.
- **The caller applies its edit to the reloaded document and saves again.** A handler of `Changed` may do so, because
  the store has released its gate when it raises the event.
- **A rewrite with the same bytes is no change.** Only the content counts, not the time stamp of the file.
- **The `Merge` conflict policy merges instead.** [Two writers](#merging-two-writers) that change different
  settings both keep their change.

A save writes the form of the document, not an edit of the file. When the serializer options of the document
skip comments (`ReadCommentHandling`), the file may hold comments and still load, and the next save drops them,
because the store composes the file from the document and keeps no text of the old one. A host that accepts that
loss for a file that a program writes can skip comments; a host whose users annotate the file should not.

An edit made in the moment between that comparison and the replace is not detected, because nothing locks the file
against other programs.

A load, a save and an update never run at the same time, and the store is safe to use from several threads. The
synchronous members wait for the file operation without capturing the calling context, so they are safe to call from
a UI thread.

## Why update and not load then save

A caller that copies `Current`, changes the copy and calls `Save` builds its document before another caller's save lands. The
file then still matches the bytes the store last wrote, so the second save raises no `Conflict` and replaces the file
with a document that lacks the first change, and the outcome is `Saved`. Nothing reports the loss. A sequence that is
safe on one thread is not safe once a settings page, a background task and a window-close handler all change settings.

`Update` and `UpdateAsync` close the gap. They take the gate of the store, load first when the store has not loaded,
run the function on the current document, and write the result before they release the gate, so the next update starts
from the document that this one saved:

```csharp
JsonSettingsSaveResult saved = await store.UpdateAsync(settings =>
{
    settings.FontSize += 1;
    return settings;
}, cancellationToken);
```

- **The function receives a copy.** The serializer makes it, so the function may change it and return it. Its changes
  reach `Current` only when the write lands: a throw or a failed write keeps `Current`, and a conflict replaces it with
  the reloaded file.
- **A member that the serializer skips is reset.** A member marked `[JsonIgnore]`, a non-public member without
  `[JsonInclude]`, a read-only member, or a field while `IncludeFields` is off holds its constructor value in the copy,
  not the value it has in `Current`. After an update that ends as `Saved`, `Current` holds that constructor value unless
  the function sets the member. After `Merged`, `Current` is read back from the merged JSON, so the member holds its
  constructor value either way, and a save that ends as `Merged` does the same. A save that ends as `Saved` holds a copy
  of the document that the serializer made, never the instance of the caller, so the member holds its constructor value
  there too.
- **The function runs once, inside the gate.** It runs on the calling thread or a thread-pool thread, so it must not
  touch the UI, and it should be quick. It must not load, reload, save or update through the same store, because those
  wait for the gate that the update holds and never return; reading `Current` or `RejectionReason` is fine.
- **A throw writes nothing.** The exception propagates, and so does an exception of the serializer while it copies the
  document or serializes the result. The gate is released and the next call runs normally. A token canceled before
  the write is published also writes nothing, and ends the call as `Canceled`.
- **The outcomes are those of `Save`.** A rejected file ends the call as `Rejected` without running the function. A
  file that another program changed ends it as `Conflict`: the store reloaded the file and raised `Changed`, unless
  the token canceled the reload, in which case `Current` stays as it was and nothing is raised. The caller calls again
  so the function runs on the reloaded document. Under the `Merge` policy the call ends as `Merged`: the update was
  written merged with the other writer's change, so the caller must not call again, and `Current` holds the merged
  document. A call that ends as `Saved` raises no `Changed`.
- **The guarantee covers one store instance.** Every caller must go through the same `JsonSettingsStore<T>` object,
  which a host shares. Another process or a second store over the same file is not held by this gate, and the file is
  never locked. Under `Merge`, a change built from a stale document wins property by property, so a value computed from
  the old one, such as an increment or a list append, can still drop another process's change. The gate is the
  guarantee; the conflict policy only detects or merges. A caller that needs a document that depends on nothing in the
  current one, such as "reset to the defaults", can still call `Save`.

## Normalize

The `normalize` argument of the store returns the canonical form of a document. The store applies it to the
defaults, to every document it reads and to every document it saves, so `Current` is always normalized. A function
that clamps a number or repairs an empty name keeps that rule in one place.

## Upgrade steps

A document that outlives one release changes shape. `JsonSettingsStoreOptions.Upgrades` lists one step per past shape,
and the store keeps the version of the file in a property named `version`:

```csharp
var options = new JsonSettingsStoreOptions
{
    Upgrades =
    [
        document => Rename(document, from: "Title", to: "Name"),   // version 0 to 1
        document => Rename(document, from: "Width", to: "Size"),   // version 1 to 2
    ],
};

var store = new JsonSettingsStore<AppSettings>(path, typeInfo, createDefaults: () => new AppSettings(), options: options);
```

The options are the `options:` argument of the constructor, and the examples below build them the same way.

- **The step at index `n` takes a document from version `n` to version `n + 1`.** The first step takes a file written
  before it carried a version, and the version of the current build is the number of steps.
- **A load runs the steps from the version of the file onward.** The steps see the JSON object of the file, so they
  rename, move or delete properties before the document type reads it.
- **A save writes the version as the first property of the file.** A store with no steps writes no version and treats a
  property named `version` like any other property.
- **A step that cannot upgrade a file throws.** `JsonException`, `InvalidOperationException`, `ArgumentException`,
  `FormatException`, `InvalidCastException` and `NotSupportedException` reject the file with the version in the reason,
  and the file stays as it is.
- **A version that is no whole number rejects the file.** `VersionPropertyName` names another property when
  `version` is taken.

A file written by a build with more steps cannot be read in full by this one. Under the default conflict policy the
store rejects it, so a save never drops what the newer build wrote. Under
[`Merge`](#merging-two-writers) the store reads it and keeps its version and its unknown properties on every save.

### Read steps

A document type that carries its own version member cannot use `Upgrades`, because the store owns the version
property. `JsonSettingsStoreOptions.ReadSteps` lists steps that reshape the JSON object of every file the store reads,
whatever its version, before the document type reads it:

```csharp
var options = new JsonSettingsStoreOptions
{
    ReadSteps = [document => WriteNumbersAsText(document)],
};
```

- **A step decides from the file itself whether it has work to do.** It may read the version member of the document
  and leave a file of the current version alone.
- **The steps run after the upgrades, in order,** on every load and on every read of the file for a merge.
- **A step that cannot reshape a file throws** one of the exceptions of the upgrade steps, and the file is rejected
  with the step in the reason. A save writes the document as its type serializes it, so a read step never changes
  what the store writes.

## Values of the wrong kind

By default a property whose value its member cannot take, such as text where a number goes, rejects the whole file.
`MismatchPolicy = JsonSettingsMismatchPolicy.UseDefault` passes over such a property alone:

- **The property takes the default of its member.** Every other property reads as the file has it, and the normalize
  step still runs.
- **The load reports each property it passed over.** `JsonSettingsLoadResult<T>.PropertyIssues` holds a
  `JsonSettingsPropertyIssue` with the name and the reason, so the host can tell the user which line to fix.
- **A property is passed over whole.** A list or an object with one bad entry takes the default of the whole member.
- **A file that is no object, or that no property selection can read, is still rejected.**

A save without `Merge` writes the default over the passed-over value. With `Merge`, the value stays in the file until
the host changes that setting.

## Merging two writers

Two processes of one application can share a settings file, such as two windows that each keep a recent-files list.
The default conflict policy refuses the second save. `ConflictPolicy = JsonSettingsConflictPolicy.Merge` merges it:

```csharp
var options = new JsonSettingsStoreOptions
{
    ConflictPolicy = JsonSettingsConflictPolicy.Merge,
    SetValuedProperties = ["recentFiles"],
};
```

The merge compares three documents: the file as it is now, the document the store last read or wrote, and the document
being saved.

| The property | The merge keeps |
| --- | --- |
| Changed by the saving side | the value of the saving side, even when the file changed it too |
| Changed by the file only | the value of the file |
| In the file only | the property, which a newer build may have written |
| Removed by the saving side | nothing |
| A list named in `SetValuedProperties` | the members of the file, less what the saving side removed, plus what it added |
| An entry of a nested object | the same rules per entry, and an entry the file removed stays removed |

- **A save ends as `Merged` when it took something from a changed file.** The store holds the merged document,
  raises `Changed` with it, and the caller reads `Current` and not the document it passed.
- **A save over an unchanged file ends as `Saved`.** It still keeps the properties of the file that the document type
  does not know.
- **A list that is not named in `SetValuedProperties` is one value.** The side that changed it supplies the whole list,
  because its order may matter.
- **A file that cannot be read, or that holds a value the document cannot take, still ends the save as `Conflict`.**
  The store rejects the file as it does without `Merge`.
- **Another writer that replaces the file during the merge starts the merge over.** Three starts in a row end the
  save as `Conflict`.

## Reload

`Reload` and `ReloadAsync` load the file again and raise `Changed` with the load, whatever the file held: the
`ChangedEventArgs<T>` of the event carries the load that the reload returned, with the store's own copy of the document
as its value: the instance that `Current` returns, shared with every handler, which no handler changes. A save that
succeeds, or an update that ends as `Saved`, does not raise it, because the caller holds the document. A save that ends
as `Conflict` or `Merged` does, because it replaced the current document with the content of the file. After `Merged`
the outcome of the load is `Read` and the value is the merged document, so the outcome does not tell a read of the file
from a merged save; after `Conflict` it is the outcome of the reload. A reload that its token canceled raises nothing
and keeps `Current`.

- **Without a dispatcher the event runs on the thread that completed the load or the save**, usually a thread-pool
  thread, and a synchronous `Reload`, `Save` or `Update` blocks its caller until the handlers return. A handler never
  waits for the thread that called one of them.
- **A UI host passes its `IUiDispatcher` in `JsonSettingsStoreOptions`**, so the store posts the event and a handler
  runs on the UI thread.
- **A handler that throws is contained.** The store raises each handler on its own and passes the exception to the
  `reportFault` callback of its constructor, so it reaches neither the caller of the load or the save, nor the
  dispatcher, nor the handlers after it.

## Adapters

`JsonKeyBindingOverrideStore` of `Nickelony.Toolkit.Settings.KeyBindings` implements `IKeyBindingOverrideStore`, and
`JsonQuickPickRecentStore` of `Nickelony.Toolkit.Settings.QuickPick` implements `IQuickPickRecentStore`. Each
wraps a `JsonSettingsStore<T>` of its document and has a `Create(filePath)` factory that serializes by reflection.
`JsonKeyBindingOverrideStore.Create(filePath, typeInfo)` takes the metadata of a source-generated context instead, and
both read a document of the schema version before the names, whose JSON stores the modifiers of a stroke as numbers,
through a [read step](#read-steps).

```csharp
using Nickelony.Toolkit.KeyBindings;
using Nickelony.Toolkit.Settings.KeyBindings;

JsonKeyBindingOverrideStore overrides = JsonKeyBindingOverrideStore.Create(Path.Combine(userDataFolder, "keybindings.json"));

KeyBindingService service;

try
{
    service = await KeyBindingService.CreateAsync(catalog, overrides);
}
catch (InvalidDataException exception)
{
    statusLine.Show($"keybindings.json is ignored until it is fixed: {exception.Message}");
    overrides.Reject(exception.Message);
    service = KeyBindingService.Create(catalog, overrides, new KeyBindingOverrides());
}
catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
{
    // The file is held now and is not wrong, so the host does not reject it: the service starts with the catalog
    // defaults, every save is refused, and a later ReloadAsync reads the file once it is free.
    statusLine.Show($"keybindings.json cannot be read now: {exception.Message}");
    service = KeyBindingService.Create(catalog, overrides, new KeyBindingOverrides());
}
```

- **A file that is not an override document is refused.** `LoadAsync` throws `InvalidDataException`, so
  `CreateAsync` propagates it. `ReloadAsync` answers `KeyBindingOutcome.InvalidOverrides`, logs the reason once as a
  warning, and the service keeps the bindings it holds, because an empty document would replace them. Every rebinding
  reports `KeyBindingOutcome.PersistenceFailed` until a load reads the file, because the save is refused.
- **A file that cannot be opened now throws the exception of the open.** `LoadAsync` throws the `IOException` or the
  `UnauthorizedAccessException` that the read raised, so `CreateAsync` and `ReloadAsync` propagate it, and saves are
  refused until a load reads the file. Both stores return `false` from a save that did not take effect, and
  `SaveAsync` takes a token that a canceled save answers with `OperationCanceledException`.
- **A load that reads the file again ends the rejection.** The user fixes the file and the host calls `ReloadAsync`.
- **A document that the service refuses is rejected by the host.** The service throws `InvalidDataException` for a
  schema version it does not read or for two commands on one chord. The host calls `Reject`, and from then on a load returns no overrides
  without reading the file, so the service starts with the catalog defaults. The rejection lasts for the life of the
  store, so the host creates a new store once the user fixed the file.
- **A damaged recent-items file costs the recent items and nothing else.** The quick pick lists without them and the
  file stays as it is.
