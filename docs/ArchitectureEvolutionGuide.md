# Changing a published package

This page states which changes to the public surface of a published package are breaking, how each kind of
public type takes new members, and which version number carries each class of change. It is one page of the
[architecture guide](ArchitectureGuide.md).

## Evolution after publication

Once a package is published, a breaking change to its public surface costs a major version, and an additive
change ships in any minor release. A change is breaking when a host that compiled against the previous version
fails to build, fails to bind at run time, or sees different behavior, so the classes are:

| Change | Class |
| --- | --- |
| A new type, or a new overload that no existing call binds to ambiguously | Additive |
| A new optional, init-only property on a record, record struct or class (not `required`) | Additive |
| A new virtual member on a public base type | Additive |
| A new member of an `...Outcome` enum, or of another enum whose remarks say it can grow | Additive |
| A new string in a `...FailureCodes` set | Additive |
| A new interface member with a default implementation | Additive |
| A new sibling interface that a type implements beside the one it has | Additive |
| A changed text of an answer of the agent bridge, with the first word of an error kept | Additive |
| A new tool of the agent bridge | Additive |
| A changed tuning or visual default: a timeout, a debounce, a cache size, a color or a layout metric | Additive |
| A rename, removal or move of a type or member to another namespace or package, a parameter rename included, because a named argument binds to it | Breaking |
| A changed default value or default behavior, output a host can observe included but a tuning or visual default and the text of a bridge answer excepted | Breaking |
| A new positional record parameter, or a new `required` member | Breaking |
| A new optional parameter on an existing method, because a compiled caller binds to the old signature | Breaking |
| A new overload that an existing call binds to ambiguously, such as a second delegate type that the same lambda fits (CS0121) | Breaking |
| A new abstract member on a public base type, or a new interface member without a default implementation | Breaking |
| A new member of a closed enum, which [the growth routes](#growth-routes) define | Breaking |
| A reordered or renumbered enum member | Breaking |
| A stricter validation, or a new exception from an existing member | Breaking |
| A fix that brings behavior to what its documentation states | Patch |
| A fix of behavior that no documentation states | Breaking |

The fix rows outrank the others, so a fix that throws the exception a member documents is a patch. A contract
is what the documentation of a member or a guide states, and a test alone does not make one.

A tuning or visual default sets how fast the library reacts or how a control looks, so its value is not a
contract. A host that needs a particular value sets it on the option. A limit that truncates or refuses
output, such as the bound on a captured stream or on a frame, is not a tuning default, because a changed limit
changes the result of a call.

A new interface member takes a default implementation, which every target framework of the repository
supports. Where a default cannot be written, the new member goes on a sibling interface that a host opts into.

### Growth routes

Each kind of public type has one route for new members. The remarks of every public interface and every public enum,
and of a code set that a host branches on, state its route in one sentence, so a reader of the type needs no guide: an
interface says how a member added after 1.0 arrives, as a default interface member unless it names another route below,
and an enum says whether it can grow. A host that meets an outcome it does not know reads it as not done. Other
remarks state a rule of their own only where the type differs from the route below.

- **Outcome enums.** Every public `...Outcome` enum can grow, so a host `switch` over one keeps a default
  branch, unless the enum's remarks say its set is closed by definition, as those of
  `KeyStrokeDispatchOutcome` do. Without a default branch, a new member reaches the `switch` unhandled, which
  costs a host the most.
- **Other enums.** Every other enum is closed unless its remarks say it can grow, as those of
  `QuickPickFilterMode` do, so a host that switches over a closed enum needs no default branch.
- **Open kinds.** A kind a host may extend is a sealed class with static members, such as
  `CompletionItemKind`, and not an enum, so a new well-known member is additive: `CreateCustom` of its name
  returns the new member and does not throw. A host that draws by kind keeps a default branch for the kinds it
  does not know, a custom one included.
- **Failure codes.** A `...FailureCodes` string set is open, so a host that branches on a code keeps a default
  branch, and a failure mode that the operation's result had no word for arrives as a new code.
- **Interfaces.** An interface that a host can implement, whether as an adapter, a decorator or a fake, grows
  by a default member or by an interface that the library reads with a type test. The coordinator reads
  `IDocumentPublishingView` that way, on a view that implements it along with `IDocumentView`.
- **Hooks and profiles.** A hooks type and `LanguageServerProfile` grow by an optional init-only property,
  never by a positional parameter and never by a `required` member.
- **Positional records that hosts construct.** A positional record or record struct that hosts construct, such as
  `DocumentReviewDecision`, `TextRunStyle`, `MessageBoxButton<TOutcome>`, `ScreenDescriptor`, a request of the document
  store or a completion request, stays positional and grows by an optional init-only property beside the positional
  ones, so positional construction and deconstruction keep compiling, as `FileStamp.IsDirectory` did. Each such record
  says so in its remarks. A value that is destructive or easy to confuse leaves the positional list in its own change,
  and a member whose omission is a mistake takes no default value.
- **Wire records.** A record of `Nickelony.Lsp.Protocol` grows the same way, because most of its public types
  are positional records.
- **Markdown nodes.** The `MarkdownBlock` and `MarkdownInline` records of the content model and the
  `MarkdownBlockPlan` and `MarkdownInlinePlan` records of the render plan are closed to a host: their constructors
  are `private protected`, so only the library adds node types. A new node type is additive, and a host `switch` over
  one keeps a default branch.
- **Markdown emitters.** The emitters of the bindings throw on an unknown plan node, because the planner and
  the emitters ship at one version, so a node type arrives with its case.
- **Bridge tools and text.** An MCP client lists the tools of the agent bridge at run time, so a new tool is
  additive. An answer's text may change in a minor release, while the first word of an error is stable, as the
  [agent tools guide](CommandsAgentToolsGuide.md#what-an-agent-sees) says.

An aggregate interface that a host implements, such as `ILanguageServerFeatureProvider`, never gains a base
interface, because that adds abstract members to every implementer. A feature added after publication arrives
as a sibling interface that the provider also implements. A consumer reads it with a type test (`as` or `is`),
so a decorator or a fake that lacks it stays valid.

### Versions

The version number carries the classes of the table: a major version holds breaking changes, a minor version
additive ones, and a patch version holds the fixes that the table classes as a patch.

- **Prerelease.** A version with a prerelease suffix carries no compatibility promise.
- **Lockstep.** Every package ships at one version, and a package depends on another package of the repository
  at exactly that version, so a host that mixes versions fails at restore and not at run time.
- **Persisted formats.** A document a release writes loads in every later release of the same major version.
- **Key binding overrides.** The overrides document carries a schema version. Its package writes only the
  current version and reads that version and the one before it, and it rejects any other version. So a release
  that raises the version reads the one it replaces too, or waits for a major version.
- **Bookmark state.** The `bookmarks.json` state file of `BookmarkWorkspaceStore` follows the same rule. The
  bookmark sidecar has no version, so a release adds to its format only with a line that an older reader
  skips. The [bookmarks section of the editor navigation guide](EditorNavigationGuide.md#bookmarks) describes
  the sidecar.
- **Log event ids.** An event id of the [log event id table](ArchitectureGuide.md#log-event-ids) keeps its
  event and its name, and a new event takes an unused id of the block of its package.
- **Dependencies.** A dependency whose types appear in the public surface of a package, such as an editor
  engine, the logging abstractions or `System.Text.Json`, moves to a new major version only with a major
  version of the package, because a host compiled against the old types fails to bind.
- **Dependency ranges.** The editor engines, Markdig and TextMateSharp state a range that stops below the next
  major, so a restore never picks one for a host.
- **Dependency floors.** The logging abstractions and `System.Text.Json` state a floor only, because they
  follow the runtime of the host, and a cap would turn away a host on a newer one.
- **Range source.** `Directory.Packages.props` states each range once, and `PackedDependencyGuardTests` reads
  them back from the nuspec of packed packages.
- **Retirement.** A member leaves the surface in two steps: a minor release marks it `[Obsolete]` and names
  its replacement, and the next major release deletes it.

No entry of [BACKLOG.md](https://github.com/Nickelony/Toolkit/blob/main/BACKLOG.md) outside its release work
of 1.0 and its plan for 2.0 is breaking by this table. Each entry is additive, fixes behavior that a document
states, or touches no public surface.

Every package targets `net8.0`, and the WPF packages target `net8.0-windows`, which
`TargetFrameworkGuardTests` keeps. An application on a later .NET consumes them unchanged. No package targets
`netstandard2.0`, because the code relies on the `ArgumentNullException.ThrowIfNull` family and on language
and library features that no .NET Standard version has, and .NET Framework hosts are not the audience. Raising
the floor is a target-framework change, which is breaking for a host that stays on the older runtime, so it
waits for a major version.
