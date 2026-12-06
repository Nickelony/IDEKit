# Localization guide

`Nickelony.Toolkit.Localization` resolves the strings of an application from per-language JSON files, falls back
through the parents of a language tag, selects plural forms by the CLDR rules, and reports each distinct defect once
through `IssueReported` instead of hiding it behind a fallback string. This guide owns the file layout, the key rules,
the fallback, the plurals, the placeholders, the reports and the key check. The WPF and Avalonia adapters add one
markup extension.

The package references nothing, so a host adopts localization without a UI-framework dependency.

## Example

```csharp
using Nickelony.Toolkit.Localization;

var localizer = new Localizer(
    new FolderLocalizationFileSource(Path.Combine(AppContext.BaseDirectory, "Resources", "Localization")),
    new LocalizerOptions { PreloadedFiles = ["TombEditor", "Common"] });

localizer.IssueReported += (_, e) => log.Warning(e.Issue.Message);

if (!localizer.LoadLanguage("pt-BR"))
    localizer.LoadLanguage("en");

string title = localizer["TombEditor.MainWindow.Title"];
```

## Files and keys

A language is a folder named for its tag, and an area of the application is a JSON file inside it:
`Resources/Localization/en/TombEditor.json`. The file name is the first segment of a key and the nested objects of
the file are the rest, so `TombEditor.MainWindow.Title` is the `Title` of `MainWindow` in `TombEditor.json`.

- A file may hold comments and trailing commas.
- A value spells a line break as `\\n`, a tab as `\\t` and a carriage return as `\\r`.
- A localizer flattens a file into one dictionary the first time a key names it, so a lookup takes no lock and reads
  no file. `PreloadedFiles` moves that read to `LoadLanguage`.
- `FolderLocalizationFileSource` matches the language folder ignoring case, so a folder named `EN` serves `en`, and a
  language exists when its folder exists, even when the folder holds no file. A host that keeps the files in resources
  or in memory implements `ILocalizationFileSource`, and the localizer calls it from any thread, possibly at the same
  time, so the implementation is thread safe.

A key that starts with `~` is absolute and drops the tilde. `LocalizerOptions` holds what a host decides: the
preloaded files, the fallback language and the suffixes a type name drops.

## Scope by type

`localizer.For<T>()` returns a `ScopedLocalizer` whose keys start with the scope of the type: the first segment of
its namespace and its name as written, so `TombEditor.ViewModels.SettingsViewModel` scopes the keys of
`TombEditor.Settings`. The name drops the first suffix of `LocalizerOptions.TypeNameSuffixes` that it ends with, and
again while another is left at its end, and the default list is `ViewModel`; a host whose views end in `View`,
`Window`, `Page` or `Dialog` lists them too, so a view and its view model share one scope, as `MainWindow` and
`MainWindowViewModel` share `Main`. A scoped localizer holds no state beyond its prefix, so
one instance serves any thread. The markup extensions build the same key from the root object of the XAML file,
without dropping a suffix unless the name has one.

## Fallback

`LoadLanguage("pt-BR")` loads `pt-BR`, then `pt`, then the fallback language of the options, which is `en` by
default. A string that the first language lacks comes from the next, and the key is missing only when none has it.
`LoadLanguage` returns `false` and reports `MissingLanguage` when the source has neither the tag nor a parent of it.
A loaded language stays. When no language is loaded yet, the fallback language loads instead and `LanguageTag` names
it, so the first lookup finds strings; the result still says that the requested tag is missing. Nothing loads when
the source lacks the fallback too.

A source that throws an `IOException` or an `UnauthorizedAccessException` while it tells whether it holds a language
has that language skipped: `LoadLanguage` reports `InvalidFile` with the exception and the tag whose answer failed, and
goes on as if the source did not hold that tag. A requested tag or parent that answered still loads, with the
languages that answered, and the call returns `true`. When none of them answered that the source holds it and one
failed to answer, the call returns `false`, loads nothing, the fallback language included, and reports no
`MissingLanguage`, because the source could not tell. The loaded language stays.

## Plurals and placeholders

A plural string is an object of forms in the file, named as the CLDR names them (`zero`, `one`, `two`, `few`, `many`,
`other`):

```json
{ "Rooms": { "one": "{0} room", "other": "{0} rooms" } }
```

`{0}` is the count. `GetPlural` fills `{count}` too, but a record text takes `{0}` only, so `{0}` lets one file serve both calls.

`GetPlural("TombEditor.Rooms", 5)` selects the form by the rule of the first language of the chain whose file holds the `other`
form or a plain string. The loaded tag keeps its own rule when that file is the loaded language or one of its parents,
such as `pt` for a loaded `pt-BR`, and a fallback language that is no parent, such as `pt-PT` or `en` for a loaded
`pt-BR`, brings its own rule. The package carries the CLDR cardinal rules for whole counts, one rule per family of
languages, such as the Slavic, Celtic, Semitic and Romance families. A region tag takes the rule of its language.

European Portuguese (`pt-PT` and the regions whose data follows it) has its own rule: `0` is `other` there and
`one` in `pt` and `pt-BR`. A language with no rule takes the English rule and raises `MissingPluralRule` once,
because the forms of its file would otherwise be chosen wrongly in silence. A form the file lacks falls back
to `other`. The rules do not cover fractions.

A placeholder is `{name}` or `{0}`, optionally followed by a format after a colon (`{size:N1}`), and a doubled brace is
one brace. `Format` fills positional placeholders from an argument list and named ones from a dictionary, with the
culture of the loaded language. A placeholder without an argument, a brace that closes nothing and a format the
value rejects stay in the text as written and are reported, because a translator can write any of them.

## Ordinal and select forms

A text whose wording depends on a value is an object of forms, and a marker member names the kind of the object. A
marker is a member whose name starts with `$`, so a file with no marker keeps the meaning it has above:

| Kind | Marker | Members | Picked by |
| --- | --- | --- | --- |
| Cardinal plural | none, or `"$plural": "cardinal"` | the CLDR forms | the count, by the cardinal rule of the language |
| Ordinal plural | `"$plural": "ordinal"` | the CLDR forms | the count, by the ordinal rule of the language |
| Select | `"$select": "<argument>"` | one string per variant, and `other` | the value of the named argument |

```json
{
  "Rooms": { "one": "{count} room", "other": "{count} rooms" },
  "Place": { "$plural": "ordinal", "one": "{count}st", "two": "{count}nd", "few": "{count}rd", "other": "{count}th" },
  "Owner": { "$select": "gender", "female": "Her rooms", "male": "His rooms", "other": "Their rooms" }
}
```

- **One object has one kind.** The marker sits beside the forms, so a text that needs two kinds is two keys. A key
  or a namespace never starts with `$`.
- **`other` is the fallback.** It is the one required member, and a form or a variant the object lacks takes it.
- **A select compares by text.** The variant whose name equals the text of the argument, ignoring case, is picked,
  and a value with no variant takes `other`.
- **A variant may be a plural object.** A text that depends on gender and on a count nests the plural object in the
  variant, so the two kinds combine without a third marker.
- **`$comment` is a note for translators.** It never becomes a key, and neither does `$schema` at the root.

This version picks cardinal forms only. An object that holds `$select`, or `$plural` with a value other than
`cardinal`, carries forms that it cannot pick, so the reader skips the whole object and a lookup of its key finds
nothing. It ignores every other marker. Each skipped object and each ignored marker raises `UnsupportedMarker` once,
with the key of the object, so a translator who writes an ordinal object for a host that cannot read it sees the
report and never a wrong form.

A later kind of selection arrives as a new value of `$plural` or a new use of `$select`, and a new marker name may only
annotate, because a reader that does not know a value skips the object while it ignores a marker name it does not know.

## Reports

A defect raises `IssueReported` once, on the thread that met it, with an `IssueReportedEventArgs` that carries a
`LocalizationIssue` whose `LocalizationIssueKind` says what went wrong, and the lookup goes on:

| Kind | Meaning |
| --- | --- |
| `MissingKey` | No loaded language holds the key. |
| `MissingFile` | The file of the key exists in no language of the chain. |
| `InvalidFile` | A file cannot be read or is not valid JSON, so it holds no strings, or the source cannot tell whether a language exists. |
| `InvalidPlaceholder` | A placeholder stayed unfilled. |
| `MissingLanguage` | The source does not hold the language that was requested. |
| `MissingPluralRule` | The language whose file holds the forms has no plural rule, so `GetPlural` selects by the English rule. |
| `UnsupportedMarker` | A file holds a `$` member that this version does not read, so the member or its object is skipped. |

A string that cannot be resolved shows the last segment of its key. A handler that throws is contained. A localizer
remembers the defects it reported for as long as it lives, so a host that wants a fresh report after it fixed a file
creates a new `Localizer`.

## The key check

A fallback string hides a lookup that does not resolve, and a view-model test that mocks the localizer cannot see it.
`LocalizationKeyCheck` finds it:

```csharp
IEnumerable<string> keys = Directory.EnumerateFiles(viewsFolder, "*.xaml", SearchOption.AllDirectories)
    .SelectMany(file => LocalizationKeyCheck.FindKeysInXaml(File.ReadAllText(file), options));

localizer.LoadLanguage("en");

KeyCheckReport report = LocalizationKeyCheck.Check(localizer, keys);

Assert.IsEmpty(report.Unresolved);
```

`FindKeysInXaml` scopes the keys of a file by its `x:Class` as the markup extension does, with the
`TypeNameSuffixes` of the `LocalizerOptions` it gets: pass the value the localizer was built with, or nothing for
`LocalizerOptions.Default`. It keeps the absolute keys of a file with no class. `report.Unused` lists the keys of the
files that nothing uses. A plural key resolves through its `other` form.

## Texts of a control

A control or a service of the toolkit that shows a text of its own takes the English words from a `...Labels` record
(a control), a `...Messages` record (a service) or an options member, and a host replaces them. The `Localizer` is one
source of the words, and the library never reads it, so a host that uses another service fills the same record from
that service. A record starts from `Default`, and each text rejects `null`. A text that is a composite format
string, such as the counter of the find bar, also rejects a string that is no format or that names an argument its
call does not supply:

```csharp
bar.Labels = FindBarLabels.Default with
{
    NoResults = localizer["Find.NoResults"],
    MatchPositionFormat = localizer["Find.Position"], // "{0} of {1}" in English
};
```

A host record of its own validates a format with `CompositeFormatValidation.Validate`, which takes the number of
arguments the call supplies. A call that formats a date, a floating-point number or an enum uses
`CompositeFormatValidation.ValidateWithSamples` with one sample of each kind of argument, so a specifier is judged by
that kind. A single `char`, `byte`, `sbyte`, `short` or `ushort` never binds to the count form, because it is a sample
far more often than a count: that call does not compile, and a count of such a type is cast to `int`. `ValidatePlural`
follows the same rule.

```csharp
public sealed record AppLabels
{
    private string _progressFormat = "{0} of {1}";

    public string ProgressFormat
    {
        get => _progressFormat;
        init => _progressFormat = CompositeFormatValidation.Validate(value, nameof(ProgressFormat), 2);
    }
}
```

The guide of each control says which record it takes and where the host assigns it, such as the
[find bar](EditorNavigationGuide.md#the-find-bar) and the
[file operations](FileOperationsGuide.md#translating-the-texts). A host that changes the language assigns the records
again, and a control that exposes them as a property applies the change while it is shown. A service takes its record at
construction, so a host creates the service again. A text that holds a count is a `PluralText`, as the next section
says.

## Plural texts of a record

A text that holds a count cannot be one composite format string, because a language such as Polish words 1, 2 and 5
items in three forms. A record holds a `PluralText` for it: one composite format string per CLDR cardinal form, where
`{0}` is the count and `Other` is required. The text carries the language its forms are written in, and
`Format(count, provider)` picks the form by the plural rule of that language, never by the culture of the host,
because the regional format of a machine rarely names the language of a text. The provider formats the numbers only,
and `null` means the current culture. A form that is not set takes `Other`:

```csharp
var messages = FileOperationMessages.Default with
{
    CopyItemsLabelFormat = new PluralText("pl", "Kopiuj {0} elementu")
    {
        One = "Kopiuj {0} element",
        Few = "Kopiuj {0} elementy",
        Many = "Kopiuj {0} elementow",
    },
};
```

A library default is written in English, so it reads "21 items" on a machine with a Russian regional format.

`Localizer.GetPluralText` builds the same value from a plural object of a language file. The first language of the
fallback chain whose file holds the `other` form or a plain string supplies every form and becomes `LanguageTag`, unless it
is the loaded language or one of its parents, which keeps the loaded tag and its regional rule. A partly translated
language therefore never picks English forms by its own rule, and an earlier file that holds forms but no `other` is
reported as a missing key:

```json
{ "Files": { "CopyItems": { "one": "Kopiuj {0} element", "few": "Kopiuj {0} elementy", "many": "Kopiuj {0} elementow", "other": "Kopiuj {0} elementu" } } }
```

A host that keeps its strings in a service of its own builds the value with `PluralText.FromForms(languageTag, form => ...)`,
whose lookup returns the string of a CLDR form name or `null`, and `GetPluralText` is built on it.

- **A form writes `{0}` for the count.** `GetPlural` fills `{0}` too, so one file serves both calls. A form that names
  `{count}` is no composite format of a record, and the record refuses it when it is assigned.
- **A call may supply more values.** They follow the count from `{1}`, and the member that takes the text documents
  them, such as the name of a document.
- **The record validates every form.** `CompositeFormatValidation.ValidatePlural` takes the number of arguments the call
  supplies, the count included, and the refusal names the form.
- **A text with two counts is two texts.** Each count takes the form of its own number, so a record that words two
  numbers in one sentence holds one `PluralText` for each and a composite format that joins them.

## Pseudo-language

`PseudoLocalizer.Convert` accents the letters of a string, grows it by about a third and brackets it, and
keeps every placeholder. A host that generates a pseudo-language folder from its English files, or a test that
builds one in memory, reveals a clipped label or a hard-coded string by switching to it. `LoadLanguage` raises
`PropertyChanged` for `LanguageTag`, `IsLanguageLoaded`, `Item[]` and `Item` on the calling thread, after the new
language is in place, so a bound string follows the switch at once and a host calls `LoadLanguage` on the UI thread.

## Adapters

`Nickelony.Toolkit.Localization.Wpf` and `Nickelony.Toolkit.Localization.Avalonia` hold the `LocalizeExtension`
markup extension. It binds one way to the indexer of `Localizer.Current`, or of the localizer in its `Source`
property, and it adds no converter. A host sets `Localizer.Current` once before the XAML loads. The adapters
compile one source from `shared/Localization/`.
