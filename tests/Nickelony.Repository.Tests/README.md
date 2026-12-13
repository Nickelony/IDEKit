# Repository guards

This project checks the repository's own files, not product behavior, so a rule that no compiler enforces fails a
test run instead of waiting for a review. Run the guards with:

```powershell
dotnet test .\Nickelony.slnx --filter TestCategory=Repository
```

A guard that carries an allow-list row names the exception and the reason, and it fails when the row
matches nothing. A row that ends in `*` covers every key that starts with the text before the star.
A guard that reads a folder, a group of projects, a baseline or a section of a guide fails when that input is missing
or empty, and the message names the literal to update after a rename.
The `RepositoryReport` category holds the report classes, which print a measure and never fail:
run them with `--logger "console;verbosity=detailed"`.

## What each area guards

| Area | Rule | Test classes |
|---|---|---|
| Documentation | The prose rules of `AGENTS.md`: banned phrases, spellings, the markup and shapes of a doc comment, the header every package readme opens with, which holds no callout, the cell count of every table row of a readme, which matches its header, and the one file that keeps review history, which no file but `AGENTS.md` and its guard names. `DocumentationPatternTests` and `DocumentCommentPatternTests` pin what each pattern catches and lets through. | `DocumentationGuardTests`, `DocumentCommentGuardTests`, `DocumentationIncludeGuardTests`, `PackageReadmeGuardTests` |
| Namespaces | A file declares the namespace its location derives, a root namespace holds only what the whole package uses, and the global usings of a project name only logging and referenced packages. | `NamespaceGuardTests`, `RootNamespaceGuardTests` |
| Structure | Folders and namespaces of a package depend on each other in one direction, a feature has one name in every tier, and a project sits in the folder its id names. | `FolderCycleGuardTests`, `NamespaceCycleGuardTests`, `SliceGuardTests`, `ProjectLayoutGuardTests` |
| Projects | References point down the tiers and obey the family rules (a `Toolkit` package references no `CodeKit` or `Lsp` package, and a `CodeKit` package references no `Lsp` package), the host rows of the import map name what each package brings, references name only the types the code uses, a library whose name carries no engine takes no UI framework, which a build target enforces from the name, the dependency diagram and the import map match the project files, a project names its namespace, assembly and package after its file, a library targets the framework that its name states, `InternalsVisibleTo` goes only to the own test assembly, and the nuspec of a packed package holds the exact range of each in-repo dependency and the bounded range of each editor engine and parser. | `ProjectReferenceGuardTests`, `BuildTargetsGuardTests`, `ReadmeDiagramGuardTests`, `ImportMapGuardTests`, `ProjectNamingGuardTests`, `TargetFrameworkGuardTests`, `ReferenceUsageGuardTests`, `InternalsVisibleToGuardTests`, `PackedDependencyGuardTests` |
| Names and members | A type name follows the vocabulary table, a member of an internal type is internal or private, a log event id lies in its package's block, a partial file is named by the contract or engine half it holds, the last word of a type is a word of the table or a listed concept noun, a source file holds one top-level type or an allowed group, a positional hooks record holds at most three delegates, a resource-key holder is named for the feature of its package, a public type that ends in `Operations` is a static class, and each null-forgiving operator is listed with its invariant. | `TypeNameGuardTests`, `VocabularyGuardTests`, `MemberModifierGuardTests`, `EventIdGuardTests`, `PublicTypeBoundGuardTests`, `PartialFileGuardTests`, `TypeFileGuardTests`, `NullForgivingGuardTests` |
| Member conventions | A cancellation token and a logger parameter carry their standard names, a method that returns a task ends in `Async`, a method that reacts to an event is `Handle{Event}`, a maximum is named `Max{Quantity}{Unit}`, an options type is a sealed record with init-only members, no positional parameter list and a `Default`, a package keeps one logging style and takes a plain `ILogger`, and an await states the context it resumes on. | `ParameterNameGuardTests`, `MethodNameGuardTests`, `LimitNameGuardTests`, `OptionsShapeGuardTests`, `LoggingGuardTests`, `AwaitContextGuardTests` |
| Public surface | A public type ships with a consumer and a test, a public member rejects a null argument and a null member of an input record that it reads, a public payload collection is a read-only interface, a record that replaces the synthesized equality names every member in `Equals` and in `GetHashCode`, a capability snapshot compares its collections by content, a public constant is a name that a protocol or a contract fixes, and a public interface or enum states in its remarks how it grows. | `PublicSurfaceGuardTests`, `PublicArgumentGuardTests`, `PublicCollectionGuardTests`, `RecordEqualityGuardTests`, `PublicConstantGuardTests`, `GrowthRouteGuardTests` |
| Test seams | A test hook runs only through a null-conditional invoke, a hooks type holds no settable factory, and no type keeps static mutable state. | `TestSeamGuardTests` |
| Process state | A library registers no process-wide state that only its host sets, such as an encoding provider. | `ProcessStateGuardTests` |
| Parity | The WPF and Avalonia twin of a package, and each engine half of a seam, declare the same names, and a lookless control names its template parts, states and keys in the theme files of every engine. | `BindingParityGuardTests`, `EngineParityGuardTests`, `LooklessParityGuardTests` |
| Tests | A test class is sealed, test helpers sit in a `TestSupport` folder, shared test source lives in its family's folder, and no file below `tests/` moves the real cursor or sends real input. Shared product source is compiled by two projects, and `shared/README.md` names each home, its compilers and its define. | `TestClassGuardTests`, `TestLayoutGuardTests`, `TestOrganizationGuardTests`, `RealInputGuardTests` |
| Workflows | The Linux job of `build.yml` builds and runs every test project that has no editor-engine or Windows dependency, and names only projects that exist. | `CiWorkflowGuardTests` |
| Style rules | A rule page of the Stanza checkout that the build loads its analyzers from has one `ZA` severity pin in the `[*.cs]` section of `.editorconfig`, and a pin in any section names a rule. The guard is inconclusive when the build loaded no Stanza analyzers, that is when the analyzer project of the checkout is missing; when it exists, a missing or empty rule folder fails the guard. | `StanzaPinGuardTests` |
| Guard model | The folders, packages and names that the guards spell out exist and hold files, so a rename fails a run. | `RepositoryModelGuardTests` |
| Reports | Measures for a reviewer to read, among them the runs past a length aim and the summaries that repeat the name of their member. | `DocumentationReportTests`, `SummaryReportTests`, `StructureReportTests` |

A guard keeps this list in sync: `RepositoryReadmeGuardTests` fails when a guard or report class is missing from the
table or the table names a class that does not exist.

## Where the helpers live

The model that the guards read - paths, project files, source files, the vocabulary table and the allow-list - lives
in `TestSupport/`, so a guard class holds only its rules.
