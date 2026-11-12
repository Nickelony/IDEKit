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

var store = new JsonDocumentStore<AppSettings>(
    Path.Combine(userDataFolder, "settings.json"),
    (JsonTypeInfo<AppSettings>)options.GetTypeInfo(typeof(AppSettings)),
    createDefaults: () => new AppSettings(),
    normalize: settings =>
    {
        settings.FontSize = Math.Clamp(settings.FontSize, 6, 96);
        return settings;
    });

JsonDocumentLoadResult<AppSettings> load = store.Load();

if (load.Outcome is JsonDocumentLoadOutcome.Rejected)
    statusLine.Show($"settings.json is ignored until it is fixed: {load.RejectionReason}");

AppSettings settings = store.Current;
settings.Theme = "Dark";
store.Save(settings);
```

A host that trims or compiles ahead of time passes the `JsonTypeInfo<T>` of a source-generated context instead of the
reflection metadata above.

## Load

`Load` and `LoadAsync` read the file and replace `Current`. The outcome says which of three things happened:

| Outcome | The file | `Current` becomes | A later save |
| --- | --- | --- | --- |
| `Read` | exists and holds the document | the normalized document | replaces the file |
| `Missing` | does not exist | the normalized defaults | creates the file, and the folder when it is missing |
| `Rejected` | exists and could not be read as the document | the normalized defaults | is refused and writes nothing |

- **Canceled** is a fourth outcome: the token stopped the load, and `Current` keeps the value it had.
- **A file is rejected** when its text is not valid JSON, when it holds the JSON value `null` or a value of another
  shape, when a member has the wrong type, when it is larger than the bound of the store, and when it cannot be
  opened or read. `RejectionReason` carries the reason and `Exception` the exception, when there is one.
- **A missing member keeps its default.** The document type declares the defaults as property initializers, so a file
  that omits a member reads with the default of that member.

## The rejected-file rule

A file that the user edited by hand and broke must survive until the user fixes it, because a store that replaced it
with the defaults would erase the user's work. The store therefore refuses every save while the file is rejected.

- **A save returns `Rejected` and writes nothing.** The file stays byte for byte as the user left it.
- **A save before the first load loads first**, so it cannot overwrite a file that would have been rejected.
- **A load or a reload that reads the file, or finds it missing, ends the rejection.** The user fixes or removes the
  file, and the host calls `Reload`.
- **`Reject(reason)` rejects the file for the host.** Call it when the host applied a document that read well and
  found it invalid in a way the store cannot see, such as two commands on one key chord.

The rule has no automatic backup, because a copy of a broken file beside it would clutter the folder. A host that wants
one copies the file before it asks the user to fix it.

## Save

`Save` and `SaveAsync` normalize the document, write it through `AtomicFileWriter`, and make it the current one. The
destination holds the old file or the complete new file whatever happens meanwhile: a crash, a failed write or a
canceled token leaves the old file and the old `Current`. The outcome is `Saved`, `Rejected`, `Canceled`, `Failed` or
`Conflict`; a failed write is a result with the exception, not a throw.

A hand edit made after the store last read or wrote the file is never overwritten. The store remembers a hash of the
bytes it saw, and a save compares it with the file once the new content is staged:

- **A changed, created or deleted file ends the save as `Conflict`.** Nothing is written and the file stays as the
  other writer left it.
- **The store takes over what the file holds.** It reloads the file, raises `Changed` with the load, and rejects the
  file when it cannot be read as the document, in which case `RejectionReason` of the save says why.
- **The caller applies its edit to the reloaded document and saves again.** A handler of `Changed` may do so, because
  the store has released its gate when it raises the event.
- **A rewrite with the same bytes is no change.** Only the content counts, not the time stamp of the file.

An edit made in the moment between that comparison and the replace is not detected, because nothing locks the file
against other programs.

A load and a save never run at the same time, and the store is safe to use from several threads. The synchronous
members wait for the file operation without capturing the calling context, so they are safe to call from a UI
thread.

## Normalize

The `normalize` argument of the store returns the canonical form of a document. The store applies it to the
defaults, to every document it reads and to every document it saves, so `Current` is always normalized. A function
that clamps a number or repairs an empty name keeps that rule in one place.

## Reload

`Reload` and `ReloadAsync` load the file again and raise `Changed` with the load, whatever the file held: the
`ChangedEventArgs<T>` of the event carries the same `JsonDocumentLoadResult<T>` that the reload returns. A save that
succeeds does not raise it, because the caller of a save holds the document; a save that ends as `Conflict` does,
because it reloaded the file. A host that reloads from a file watcher passes its
`IUiDispatcher` in `JsonDocumentStoreOptions`, so a handler runs on the UI thread. The event is posted, so a handler
that throws reaches the unhandled-exception path of the dispatcher.

## Adapters

`JsonKeyBindingOverrideStore` of `Nickelony.Toolkit.Settings.KeyBindings` implements `IKeyBindingOverrideStore`, and
`JsonQuickPickRecentStore` of `Nickelony.Toolkit.Settings.QuickPick` implements `IQuickPickRecentStore`. Each
wraps a `JsonDocumentStore<T>` of its document and has a `Create(filePath)` factory that serializes by reflection.

```csharp
using Nickelony.Toolkit.KeyBindings;
using Nickelony.Toolkit.Settings.KeyBindings;

JsonKeyBindingOverrideStore overrides = JsonKeyBindingOverrideStore.Create(Path.Combine(userDataFolder, "keybindings.json"));

KeyBindingService service;

try
{
    service = await KeyBindingService.CreateAsync(catalog, overrides);
}
catch (Exception exception) when (exception is InvalidDataException or ArgumentException or NotSupportedException or InvalidOperationException)
{
    statusLine.Show($"keybindings.json is ignored until it is fixed: {exception.Message}");
    overrides.Reject(exception.Message);
    service = KeyBindingService.Create(catalog, overrides, new KeyBindingOverrides());
}
```

- **A file that is not an override document is a refused document.** `LoadAsync` throws `InvalidDataException`, so
  `CreateAsync` propagates it. `ReloadAsync` answers `KeyBindingOutcome.InvalidOverrides` and the service keeps the
  bindings it holds, because an empty document would replace them. Every rebinding reports
  `KeyBindingOutcome.PersistenceFailed` until a load reads the file, because the save is refused.
- **A load that reads the file again ends the rejection.** The user fixes the file and the host calls `ReloadAsync`.
- **A document that the service refuses is rejected by the host.** The service throws for a schema version it does
  not read or for two commands on one chord. The host calls `Reject`, and from then on a load returns no overrides
  without reading the file, so the service starts with the catalog defaults. The rejection lasts for the life of the
  store, so the host creates a new store once the user fixed the file.
- **A damaged recent-items file costs the recent items and nothing else.** The quick pick lists without them and the
  file stays as it is.
