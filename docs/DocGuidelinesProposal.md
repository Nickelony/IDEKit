# Documentation guidelines proposal

This page proposes the documentation rules that the Phase 10 pass applies to every XML doc comment, inline
comment and page. The owner decides each recommendation, and the page is deleted once AGENTS.md, the guards
and the [style guide](DocStyleGuide.md) carry the decisions. The rewritten style guide in the same commit
already follows the proposal, so it reads as the guide would after a yes.

The banned phrases appear below in the regex form of `DocumentationGuardTests`, with the leading `\b`, so
this page passes the guard it describes.

## Recommendations at a glance

| Question | Recommendation |
| --- | --- |
| 1. A summary on every public member | Yes. Turn `CS1591` on for the library projects, and forbid restatement instead of forbidding the doc. |
| 2. Length aims | Count words per element and per run, never lines. Drop the `///` block and `//` run line aims, add summary, remarks, page and readme word aims. |
| 3. Banned phrases | Keep 19 patterns, narrow 6, scope one group of three to pages, drop 1, and add a term guard and a markup guard. |
| 4. Formatting | Lists in `<remarks>` and `<exception>` with `<item><description>`, two bold lead-in shapes in pages, serial commas, callouts for failure modes. |
| 5. Other changes | Openings by member kind, explicit `<inheritdoc/>`, units and defaults in the summary, "the user" over "the person", page splits past 4,000 words. |

## 1. A summary on every public member

**Recommendation:** every public and protected member of a library project has a `<summary>`, an
`<inheritdoc/>` or an `<include>`, enforced by `CS1591`. Rule 2 changes from "delete a doc that restates the
name" to "a doc never restates the name": the line states the unit, the bound, the default, what `null`
means, the wire name, the thread, or the concept in plainer terms. When nothing more is true, it is the
shortest honest line. Tests, samples and non-public members stay exempt.

The reasons:

- **The NuGet reader sees the signature only.** An initializer, a body and a neighbor's comment are invisible
  in a referenced assembly, so `AutoClosingPair.Parentheses` reads as an undocumented guess there, while its
  source shows `new("(", ")")`.
- **A blank tooltip reads as an omission.** A reader cannot tell "nothing to add" from "forgotten", and the
  DocFX member table shows an empty cell.
- **A rule a compiler checks does not drift.** `CS1591` lists each gap at build time; the current rule needs a
  reviewer to judge each undocumented member, and a scan of `src/` and `shared/` finds about 660 public or
  protected declarations without a doc, some inside internal types.
- **Microsoft recommends it.** The C# reference asks to document "all publicly visible types and their public
  members", and says a summary is the minimum.
- **The objection is answered by the restatement ban.** The agents who disagreed objected to summaries that
  restate the name. The proposal keeps that ban and makes it reviewable through a report (guard change G3).

The examples, one per kind, each from the tree:

```csharp
// Property (src/Toolkit/KeyBindings/Nickelony.Toolkit.KeyBindings/Keys/KeyStroke.cs), today undocumented
/// <summary>The modifier keys held with <see cref="Key"/>; <see cref="KeyModifiers.None"/> for a bare key.</summary>
public KeyModifiers Modifiers { get; }

// Boolean (src/Lsp/Nickelony.Lsp.Provider.Abstractions/LanguageServerFeatureProviderCapabilities.cs)
// Before: Indicates whether the server advertises document symbols.
/// <summary>Whether the server advertises document symbols.</summary>
public bool SupportsDocumentSymbols { get; init; }

// Options member (src/Toolkit/MessageBox/Nickelony.Toolkit.MessageBox.Avalonia/MessageBoxContent.cs)
// Before: The space between two buttons; defaults to <c>8</c>.
/// <summary>The space between two buttons, in device-independent pixels; defaults to <c>8</c>.</summary>
public double ButtonSpacing

// Method parameter (src/Toolkit/DragAndDrop/Nickelony.Toolkit.DragAndDrop.Wpf/DragDropBehavior.cs)
// Before: <param name="element">The element.</param>
/// <param name="element">The element whose drops the policy decides.</param>

// Event (src/Toolkit/Undo/Nickelony.Toolkit.Undo/UndoTracker.cs), kept as it is
/// <summary>Raised for every undo and redo that ends, with its result, so a host hears of a refusal that no command run reports.</summary>
/// <remarks>
/// It is raised on the thread that finished the run, after the lists changed and the lock was released.
/// </remarks>
public event EventHandler<RunCompletedEventArgs>? RunCompleted;

// Overload (src/Toolkit/Nickelony.Toolkit.FuzzyMatching/FuzzyMatcher.cs)
// Before: Scores a candidate.
/// <summary>Scores a candidate by its label and its secondary text, such as a folder path.</summary>
public int Score(string label, string? description)

// Exception (src/CodeKit/Documents/Nickelony.CodeKit.Documents.Views/Tabs/EditorLayout.cs)
/// <exception cref="ArgumentException">
/// The arrangement cannot be read, and the layout stays as it was:
/// <list type="bullet">
/// <item><description>A node is both a group and a split, or neither.</description></item>
/// <item><description>A split has fewer than two children, or sizes that do not match them.</description></item>
/// <item><description>A group id or an area id is named twice, or an id is empty.</description></item>
/// <item><description>The main area has bounds.</description></item>
/// </list>
/// </exception>

// The shortest honest line, for a member whose name says almost everything
/// <summary>The pair <c>(</c> and <c>)</c>.</summary>
public static AutoClosingPair Parentheses { get; } = new("(", ")");
```

An override or an implementation writes `<inheritdoc/>`. Visual Studio inherits the doc of an undocumented
override in the editor, but the compiler's XML file does not carry it, and Microsoft asks a distributed library
to write the tag. The tree already does this in about 650 places.

## 2. The length aims

**Recommendation:** measure words, which do not change when the wrap width does, and measure each element
where a reader meets it. Drop both line aims.

The measurements, taken on this tree with the `RepositoryReport` run and a scan of `src/` and `shared/`:

| Aim today | Runs past it | What the hits are |
| --- | --- | --- |
| An XML doc block of 8 `///` lines | 1,884 | Mostly methods whose required `<param>` and `<exception>` lines add up, such as the 25-line `GoToDefinitionAsync`, where nothing can be cut. |
| An inline comment run of 6 `//` lines | 7 | It never fires, because a 150-column line holds about 20 words. |
| A paragraph of 100 words | 161 | Pages and the plan files; the aim works. |
| A list item of 50 words | 1,059 | Mostly guide bullets that hold a paragraph each; the median of those is 67 words. |
| A sentence past 50 words | 331 | About a quarter in source and test comments, the rest on pages; the aim works. |

A line aim changes meaning with the width. REPO-10 moves doc comments from 150 to 120 columns, so the same
text takes about a quarter more lines and the 8-line aim would fire on still more blocks without one more word.

The proposed aims, with the hits each would report today:

| Run | Aim | Runs past it | Reason |
| --- | --- | --- | --- |
| `<summary>` | One sentence of at most 30 words | 302 | Completion shows the summary alone; the 95th percentile is 26 words. |
| `<param>`, `<returns>`, `<exception>` | 40 words each | 92, 61 and 18 | Parameter help shows one `<param>` at a time. |
| `<remarks>` | 120 words | 305 | Past it, the passage is a page topic or a list; the 90th percentile is 105 words. |
| Inline comment run | 60 words | 155 | Past it, a comment explains a step that a method name or a guide should carry. |
| Paragraph | 100 words | 161 | Kept. |
| List item | 50 words | 1,059 | Kept, because the owner wants short fact lists; the hits are the Phase 10 worklist for pages. |
| Sentence | 25 words, worth splitting past 50 | 331 | Kept; Google's accessibility guide asks for fewer than 26 words. |
| Page under `docs/` | 4,000 words | 25 of 58 pages | A one-sitting read is about 15 to 20 minutes; `EditorLanguageFeaturesGuide.md` holds 18,427 words. |
| Package readme | 400 words of prose outside fences | to measure | "About one screen" becomes a number a report can read; `Nickelony.CodeKit.Documents.Views` holds 1,004. |

Each aim stays a report, not a failure, because a protocol name can keep a run past it.

## 3. The banned phrases

Each row names the current pattern of `DocumentationGuardTests`. "Keep" leaves it as it is, "Narrow" keeps
the ban but lets a stated sense through, "Scope" applies it to fewer files, and "Drop" removes it.

| Pattern | Verdict | Reason |
| --- | --- | --- |
| `\bpreviously\b` | Narrow | History is banned, but a participle after it names runtime state, such as "the `\bpreviously\b` focused tab". Allow it before a word that ends in "ed". |
| `\bno longer\b` | Narrow | A document store describes runtime state with it ("a document that is `\bno longer\b` open"). Ban it before a change word: supported, needed, required, used by, exists. |
| `\bwe decided\b` | Keep | History and first person in one. |
| `\b(?:was|were|has been|have been) renamed\b` | Narrow | Documents, files and tabs are renamed at run time in this library. Ban it after a code-element noun: type, member, method, property, class, package, namespace, option, parameter. |
| `\blegacy\b` | Keep | The owner directive deletes such code, so the word has nothing to name. An external proper name takes an allow-list row. |
| `\bmigrated\b` | Keep | History; the one use of the stem in the tree is a how-to heading of the message box guide, which the pattern does not match. |
| `\bused to\b` (after a comma, a semicolon or an auxiliary allowed) | Keep | The exceptions already let the passive sense through. |
| `\bnote that\b` | Keep | Deleting it never loses a fact. A fact the reader must not miss goes first in a comment and into a callout on a page. |
| `\bkeep in mind\b` | Keep | It addresses the reader and adds no fact. |
| `\bit is worth (noting|mentioning|saying|stating)\b` | Keep | Narrow already; "worth doing" passes. |
| `\bin other words\b` | Keep | It signals that the sentence before it failed; rewrite that one. |
| `\bevery rule\b`, `\ball rules\b`, `\bthe following rules\b` | Scope | They age a census of the repository's own rules, which only the process files hold. In source, "rule" also names a TextMate rule, an ignore rule or a highlighting rule, where a claim about each rule of a grammar is a fact. Scan pages only. |
| `\ball three\b` | Narrow | Generalize to `\ball (two|three|four|five) <family noun>` with the family nouns of the next row, so a fixed set of a type, such as the values of a three-member enum, passes. |
| `\bboth (?:readmes?|packages?|products?|providers?|projects?)\b` | Keep | Each noun names a family of the repository that grows. Add bindings, engines, adapters and families, which grow too, if the owner agrees that the engines are not a fixed pair. |
| `\bthe (?:two|three|four|five) (?:rules?|keys?|options?|packages?|...)\b` | Narrow | Drop keys, options and states, which a type often fixes, such as the pair of states of a toggle; keep rules, packages, products, providers, projects and tiers. |
| `\bsimply\b` | Keep | Filler in every sampled use, and it tells the reader that a hard step is easy. |
| `\bbasically\b` | Keep | Filler. |
| `\bjust\b` | Narrow | Filler before a verb, but precise in a timing or measure sense, which an async library needs: `\bjust before\b`, `\bjust after\b`, `\bjust as\b`, `\bjust once\b`, `\bjust enough\b`, and the contrast `not \bjust\b`. Microsoft's own top tips use `\bjust enough\b` and `\bjust right\b`. Allow those senses. |
| `\bin order to\b` | Keep | "To" always carries the same meaning. |
| `\bas well as\b` | Drop | It is not filler: it adds an item apart from an "and" list, such as "A and B, plus C", and avoids a second "and" in one sentence. Prefer "and" where it reads the same, as a review point. |
| `\bthe fact that\b` | Keep | "That" or "because" always works. The pattern also hits a relative clause, as the style guide's draft did with "state the fact" followed by "that makes this line correct", but the rewording cost nothing. |
| `\bis able to\b` | Keep | "Can" always works; widen to `\b(is|are) able to\b`. |
| The switch verb before on or off | Keep | Microsoft's style guide uses "turn on" and "turn off" for features and toggles. |
| `\bit(?:'s| is) important to note\b` | Keep | Filler that claims importance instead of stating the fact first. |
| `\b(?:you|your|yours)\b` in comments | Keep | API reference describes the member in the third person; in a tooltip "you" could be the host developer or the user at the keyboard. Pages keep "you". |
| A dash other than the hyphen-minus | Keep | ASCII keeps diffs, terminals and the guards simple. The style guide adds that a pair of " - " marks around an aside becomes commas or parentheses. |
| British spellings | Keep | One spelling per word. |

Two additions, as guards because a regex reads them reliably:

- **A term guard** bans `\ba person\b` and `\bthe person\b` in comments and pages, in favor of "the user"; the
  tree holds 194 of them beside 358 of "the user" or "a user".
- **A markup guard** bans Markdown syntax outside `<c>` and `<code>` in `///` text, `<b>`, `<i>` and `<br/>`, a
  `<list>` without a `type`, and an `<item>` with loose text; DocFX drops the items of a list without a type.

The phrase scan also reads fences and tables, so a style guide cannot quote a "Before" that holds a banned
phrase. Guard change G9 lets the style guide's fences through.

## 4. Formatting

The owner wants short fact lists, bold lead-ins, commas where they help, and density without awkwardness. The
[style guide](DocStyleGuide.md) holds each rule with a Before/After pair; the decisions it applies are these:

- **In `<remarks>`, three or more facts that stand alone become a bulleted list.** Each item is a complete
  sentence that opens with its condition or its value, wrapped in `<item><description>`, with no closing
  semicolon. `LatestRequestGate` is the model for outcomes.
- **In `<exception>`, three or more conditions become a bulleted list**, after one fragment that states what
  holds for every condition, such as "The layout stays as it was."
- **The summary never holds a list or a second sentence**, because completion shows it alone.
- **`///` uses the markup that renders in the editor and on the site:** `<see cref>`, `<see langword>`, `<c>`,
  `<para>`, and `<list type="bullet">` or `type="number"`. Markdown syntax shows as raw marks in the editor,
  since DocFX parses a comment as Markdown and the editor does not. `<b>` renders in both, but a `cref` already
  marks the term a list item leads with, so the proposal keeps bold out of `///`. A `type="table"` list renders as
  a table on the site, and Microsoft does not document it as a table in Quick Info, so it suits remarks that the
  site carries.
- **A bold lead-in on a page takes one of two shapes per list:** the term as the subject of its defining
  sentence, or a claim as a whole sentence followed by its explanation. The colon label is a fragment and goes.
  Google allows the colon form; the repository's "one fact as a complete sentence" rule outranks it.
- **A list holds two to about seven items**, as Microsoft advises, and no item completes the sentence that
  introduces the list, which Microsoft flags for localization.
- **Commas:** the serial comma, which Microsoft and Google both require and the tree uses inconsistently; a comma
  after a long opening clause; "which" with a comma for an added fact and "that" for one that picks the thing
  out.
- **Asides** take commas or parentheses, not a pair of " - " marks.
- **An "of" chain** longer than two links becomes a possessive or a compound noun; the tree holds 249 lines with
  "the X of the Y of".
- **A callout** (`> [!WARNING]`) marks the one failure mode per section that breaks a host, on a page under
  `docs/` only, because NuGet does not render the callout syntax in a package readme.

## 5. Other changes

- **Openings by member kind.** One opening per kind, in the style guide's table. The tree mixes "Whether" (371)
  with "Indicates whether" (145), and "a person" or "the person" (194) with "the user" or "a user" (358).
- **Units, defaults and `null` in the summary.** An options member names its unit and its default after a
  semicolon, because completion shows nothing else; a property that accepts `null` says what `null` means.
- **The caller reads the summary, the maintainer reads the comment.** A reason that a type exists for the tree's
  sake, such as "so the rule lives in one place", moves to a `//` comment or goes.
- **Plain verbs.** The tree uses coined senses of common verbs, such as "takes" for "references" or "uses"
  (137 hits of "takes it") and "owns" for "covers". Keep "owns" in the process docs, where rule 7 defines a
  fact's home, and write the plain verb in guides and readmes.
- **Page splits by task.** Twenty-five guides pass 4,000 words. Split each where the reader's task changes, with
  one entry page that links the parts.
- **Width first, words second.** REPO-10 sets `stanza_doc_max_line_length = 120`. Land it and the owner's format
  pass before the rewrite, so each reworded block wraps once, at its final width.

## Where the sources disagree with the tree

| Topic | .NET API docs | Google | The tree today | Proposal, and why |
| --- | --- | --- | --- | --- |
| Doc on each public member | Yes | Not addressed | `CS1591` off | Yes, as question 1 argues. |
| Property opening | "Gets", "Gets or sets" | "Gets the" for getter methods | A noun phrase | Keep the noun phrase: the signature shows the accessors, and completion shows the first words. |
| `bool` property | "Gets a value that indicates whether" | "True if ...; false otherwise" for parameters and returns | "Whether" and "Indicates whether" | "Whether": six words shorter at the front of the tooltip, with one form. |
| Constructor | "Initializes a new instance of the X class" | "Creates a" | "Creates" | Keep "Creates ... that ...", because the .NET form restates the type and tells the overloads apart by nothing. |
| Event | "Occurs when" | Not addressed | "Raised when/after" | Keep: "after" carries the order of the change and the event. |
| Exception text | A condition read as if "if" precedes it, "-or-" between conditions | "Thrown when" or "If" | A fragment, no "Thrown when" | Keep the fragment; a list for three or more conditions renders on the site and in the source. |
| Implementations | `<inheritdoc>` for a distributed library | Not addressed | Mostly `<inheritdoc/>` | Required, as Microsoft advises. |
| Sentence length | "Be brief" | Fewer than 26 words | 25-word aim | Keep. |
| Lists | Two to seven items, no closing semicolons | No single-item list, one run-in punctuation per list | At least two items, one shape | Two to about seven, two lead-in shapes. |
| Serial comma | Required | Required | Mixed | Required. |
| Dashes | An em dash without spaces | A colon, not a dash, before a description | " - " | " - " for one break, no paired asides. |
| Second person | Yes | Yes | Pages only | Keep. |

The DocFX site and NuGet favor the tree's shorter forms: DocFX shows the accessors and the parameter types in
its syntax block, and a NuGet reader meets the doc only in an editor tooltip, where every opening word costs a
place in a narrow box.

## Proposed AGENTS.md text

The block replaces the "Rules", "Code comments", "Pages", "READMEs" and "Shape" subsections of
"Documentation", and the "Documentation shape" section. The principles, "What counts as a doc" and "Living
documentation" stay as they are. The block names the banned phrases by their guard instead of quoting them.

````markdown
### Rules

1. **Lead with one sentence.** A `<summary>` is one sentence, and a page's opening sentence says what its
   subject does. Everything else goes in `<remarks>`, `<param>`, `<returns>` or `<exception>`.
2. **Every public member says what its name does not.** Each public and protected member of a library project
   has a `<summary>`, an `<inheritdoc/>` or an `<include>`, and `CS1591` enforces it. A doc never restates the
   name: it states the unit, the bound, the default, what `null` means, the wire name, the thread, or the
   concept in plainer terms, and when nothing more is true it is the shortest honest line. An override or an
   implementation writes `<inheritdoc/>` and adds `<remarks>` only for what it adds.
3. **No history or process.** State what the code does and what it guards against, never how it got there.
   `DocumentationGuardTests` bans the history words it lists, and a review catches the rest. No review, plan,
   wave, phase or test id.
4. **No filler or narration.** `DocumentationGuardTests` bans the padding phrases it lists. A comment never
   addresses the reader; a page may say "you" where the imperative does not fit.
5. **No walls of text.** A run past its [aim](#documentation-shape) is split. A `<remarks>` passage past its aim
   becomes a list or moves to the guide that owns the topic, and the member keeps a one-line consequence and a
   link.
6. **No census of a set that grows.** Never count a family of this repository that grows, such as its packages,
   projects, products or providers, or list its members outside the home a guard keeps in sync; name the
   family and link the home. A set that a type fixes, such as the two tags of an element, is not a census.
7. **Say it once.** A fact has one home: the code, the guide, or the readme that owns it. Every other mention
   states the consequence where it applies and links the home.
8. **No drift-prone literals.** A version, count, default or id range is stated once, on the member, constant
   or page that owns it. Code comments and other pages link that home rather than repeat the value. An
   illustrative key, id or value is labeled as an example.
9. **Concrete over generic.** Name the constraint, edge case, ordering rule or failure mode. A sentence that
   could describe any class is deleted.
10. **No cross-part narration.** Do not walk the reader through a neighbor type or another page's topic; mention
    it only where the text is unreadable without it.
11. **One term per concept.** Use the plain word, and the same word everywhere: "the user" is the person at the
    keyboard, and "the host" is the application code that calls the library. A term this repository coins or
    narrows is defined once, in the guide that owns the concept, and linked where a page first uses it.
12. **Examples are real.** A Before/After pair shows what the fix produces, a comparison labels which side to
    follow, and a measurement says what it counts. Prefer an example a test already pins.
13. **Plain sentences.** Keep the subject and the verb, write the serial comma, break an "of" chain longer than
    two links with a possessive or a compound noun, and prefer the plain verb to a coined sense of a common one.

`docs/DocStyleGuide.md` owns the patterns that apply these rules, with a Before/After pair for each.

### Code comments

- The Stanza rules `.editorconfig` enables lay out `///` comments, from the wrap width to the element order and
  the closing period. A reworded `///` block is re-wrapped by hand until `ZA0901` stops reporting it.
- A summary opens by the kind of its member, as the style guide's table says: a property is a noun phrase, a
  `bool` property opens with "Whether", a constructor with "Creates", an event with "Raised when" or "Raised
  after", and a protected hook the base invokes with "Invoked when" or "Invoked after". No property summary
  opens with "Gets", "Gets or sets" or "Indicates whether".
- An options member states its unit, and its default after a semicolon: `; defaults to <c>8</c>`.
- Mark a language keyword with `<see langword="..."/>`. `ZA0912` does it for `null`, `true` and `false`; the
  others are written by hand. A bare `null` stays only where it is a wire term.
- Documentation elements follow the order `ZA0913` enforces.
- An `<exception>` names the condition as a fragment, never with "Thrown when". Three or more conditions form a
  bulleted list after one fragment that holds for each.
- Three or more facts of `<remarks>` that stand alone form a `<list type="bullet">` of
  `<item><description>` sentences. A `///` comment uses `<see>`, `<c>`, `<para>` and `<list>`, and never
  Markdown syntax, `<b>`, `<i>` or `<br/>`.
- A `cancellationToken` parameter reads "A token that can cancel the {operation}."
- A fallback clause after a semicolon takes a comma: `otherwise, <see .../>`.
- A test needs no XML doc; its name states what it checks. A fixture or guard a reader cannot infer from its
  name earns one line.
- An inline comment states why the code next to it is correct, in full sentences, and names another member only
  as the source of a fact.

### Pages

- A page under `docs/` owns one topic and reads in one sitting. It leads with what the subject does, then a
  command or an example, then the detail. A page past its aim splits where the reader's task changes.
- A guide names no other file unless the reader cannot follow the topic without it, and carries no history:
  no wave ids, no plan, no "how this came to be".

Pick the form by how the facts relate:

| The facts | The form |
| --- | --- |
| Stand alone and read in any order | A bulleted list |
| Happen in order | A numbered list |
| Share the same fields, such as a value and its effect | A table |
| Depend on each other through `because`, `so` or `unless` | A short paragraph |
| Describe behavior a reader could misread | A Before/After example |
| State a failure mode the reader must not miss | A callout, at most one per section |

- A bullet holds one fact as a complete sentence with a verb, and never completes the sentence that introduces
  the list.
- A list holds two to about seven items and nests one level at most.
- The bullets of one list share a shape. A bold lead-in is either the subject of its sentence or a whole
  sentence followed by its explanation, and every bullet of the list has one or none does.
- Instructions use the imperative. Behavior uses the present tense and the active voice.

The link rules stay as they are.

### READMEs

The front-page bullets stay as they are, and two are added:

- A package readme carries no callout, because NuGet does not render the callout syntax.
- A readme keeps its prose within its aim and links the guide that owns any deeper fact.

### Shape

- New and rewritten Markdown is wrapped by hand at 110 columns; text a change does not touch is reflowed when it
  is next edited. `///` comments wrap at `stanza_doc_max_line_length`, by hand where `ZA0901` reports a block.
- A hand-wrapped run flows clause to clause: a line carries the clause that fills it even when that overshoots
  the width, and the mark closing the clause stays on the line. A wrapped line opens on a word, never on a mark
  or a list bullet.
- US English. Write " - " for a single break, never a typographic dash, and set off an aside with commas or
  parentheses rather than a pair of dashes.

## Documentation shape

Length is judgment, not a quota. Write as short as the facts allow. The aims count words, so they hold at any
wrap width; they are not limits:

- A `<summary>` aims for one sentence of at most 30 words. A `<param>`, `<returns>` or `<exception>` aims for
  at most 40 words.
- A `<remarks>` aims for at most 120 words.
- An inline comment run aims for at most 60 words.
- A paragraph aims for at most 100 words outside fences, tables and lists. A list item aims for at most 50 words.
- A sentence aims for 25 words, and one past 50 is worth splitting.
- A page under `docs/` aims for at most 4000 words, and a package readme for at most 400 words outside fences.

Protocol and type names often cannot be shortened, and no fact is cut to meet an aim. Split a run past its aim
where the split reads better, and keep it whole where it does not.

The guard and report paragraph stays as it is.
````

## Proposed guard changes

None of these is implemented; each waits for the owner's decision on the question it serves.

| Id | Change | Kind |
| --- | --- | --- |
| G1 | Set `dotnet_diagnostic.CS1591.severity = warning` in `.editorconfig`, rewrite its comment, and add `CS1591` to `WarningsAsErrors` in `src/Directory.Build.props` once the fill pass has closed the gaps. `GenerateDocumentationFile` is already on for `src/`, so samples and tests stay out. | Build |
| G2 | In `DocumentationReportTests`, replace `SourceDocBlocksPastAim` and `InlineCommentRunsPastAim` with word counts per `<summary>`, per `<param>`, `<returns>` and `<exception>`, per `<remarks>` and per `//` run, add the summary sentence count, and add page and readme word totals. Each regex reads the new wording of "Documentation shape". | Report |
| G3 | A new `RestatedSummaryReportTests` in `RepositoryReport` that lists a public summary whose content words all come from the member's split name plus a stop list (the, a, of, whether, gets, sets, value, indicates). | Report |
| G4 | In `DocumentationGuardTests`, apply the verdicts of the banned-phrase table. | Guard |
| G5 | A summary-opening guard over the Roslyn tree: a property summary never opens with "Gets", "Gets or sets", "Indicates whether" or "Gets a value", and a constructor summary never opens with "Initializes a new instance". | Guard |
| G6 | A markup guard for `///`: no Markdown syntax outside `<c>` and `<code>`, no `<b>`, `<i>` or `<br/>`, every `<list>` has a `type`, and every `<item>` wraps its text in `<description>`. | Guard |
| G7 | A term guard: `\ba person\b` and `\bthe person\b` fail in comments and pages, with an allow list for a quoted name. | Guard |
| G8 | In `PackageReadmeGuardTests`, a package readme holds no `> [!` callout line. | Guard |
| G9 | The phrase scan skips fenced blocks of `docs/DocStyleGuide.md`, so its Before examples can quote the phrase they fix. | Guard |

## Sampled docs that read badly, and their fixes

The sample covers 90 XML doc blocks drawn at random from `src/` and `shared/`, 26 inline comment runs, and
the openings of 10 pages. The style guide shows the fix of each entry it cites in full.

### XML doc comments

| File | What reads badly | Fix |
| --- | --- | --- |
| `src/CodeKit/Editor/Nickelony.CodeKit.Editor/AutoClosing/AutoClosingPair.cs` | `Parentheses`, `Braces` and `Brackets` have no doc, and a NuGet reader cannot see the initializer that says which characters they pair. | "The pair `(` and `)`." |
| `src/Toolkit/KeyBindings/Nickelony.Toolkit.KeyBindings/Keys/KeyStroke.cs` | `Key` and `Modifiers` have no doc; the type summary says "while the `KeyModifiers` is held". | Document the members; "a key pressed while the modifier keys of `KeyModifiers` are held". |
| `src/Toolkit/DragAndDrop/Nickelony.Toolkit.DragAndDrop.Wpf/DragDropBehavior.cs` | `<param name="element">The element.</param>` restates the name, in each attached-property accessor. | "The element whose drops the policy decides." |
| `src/Lsp/Nickelony.Lsp.Provider.Abstractions/LanguageServerFeatureProviderCapabilities.cs` | "Indicates whether" beside the tree's "Whether". | "Whether the server advertises document symbols." |
| `src/Toolkit/Commands/Nickelony.Toolkit.Commands.Surface/CommandSurfaceHooks.cs` | "Gets the header of a menu" on a delegate property reads as an accessor. | "Returns the header of a menu from its path, ..." |
| `src/Toolkit/Nickelony.Toolkit.TextDiff/DiffResult.cs` | Two sentences in `HitTimeout`'s summary. | The second sentence moves to `<remarks>`. |
| `src/CodeKit/Text/Nickelony.CodeKit.Text/TextOffsetValidation.cs` | The summary explains why the type exists in the tree. | "Validates offsets and ranges against a document text or its length." |
| `src/Toolkit/MessageBox/Nickelony.Toolkit.MessageBox.Avalonia/MessageBoxContent.cs` and its WPF twin | Spacing members state a default without a unit. | "..., in device-independent pixels; defaults to `8`." |
| `src/Toolkit/Nickelony.Toolkit.NativeIcons/ApplicationIcon.cs` | "`null` takes `IconThemeOptions.Default`" uses a coined verb. | "`null` uses `IconThemeOptions.Default`." |
| `src/Toolkit/Nickelony.Toolkit.FuzzyMatching/FuzzyMatcher.cs` | The two-parameter `Score` reads "Scores a candidate.", which fits each overload. | "Scores a candidate by its label and its secondary text, such as a folder path." |
| `src/CodeKit/Documents/Nickelony.CodeKit.Documents.Views/Tabs/EditorLayout.cs` | `Arrange`'s `ArgumentException` packs five conditions into one sentence. | A bulleted list after "The arrangement cannot be read, and the layout stays as it was:". |
| `src/CodeKit/Editor/Nickelony.CodeKit.Editor/Indentation/PasteReindentPlanner.cs` | List items complete the sentence above and end on semicolons. | Full-sentence items that open with their condition. |
| `src/CodeKit/Documents/Nickelony.CodeKit.Documents.Views/Review/ChangeReviewSession.cs` | 23 lines and about 300 words of `<remarks>` in three paragraphs. | A list of the facts that stand alone, and a link for the facts the guide already states. |
| `src/CodeKit/Editor/Nickelony.CodeKit.Editor/Navigation/NavigationLocation.cs` | "compares the navigation identity - the document by ..., the caret offset, and the selection - and ignores" hides the verb behind a dash-pair aside. | "Equality compares the document, by `DocumentUri` equality, the caret offset and the selection, and ignores `PreferredDocumentLine`, ..." |
| `src/CodeKit/Documents/Nickelony.CodeKit.Documents.Views.Docking/DockingMap.cs` | "Drops every pair, which an adapter does when its library replaced the whole arrangement and so none of the objects it knew is shown." | "Drops every pair. An adapter calls it when its library replaces the whole arrangement, so none of the objects it knew is shown." |
| `src/Toolkit/DragAndDrop/Nickelony.Toolkit.DragAndDrop/Adapters/DropZoneCalculator.cs` | "The placement; over empty space the top level." has no verb. | "The placement, which is the top level when the pointer is over empty space." |
| `src/Toolkit/TreeList/Nickelony.Toolkit.TreeList.Files/FileConflict.cs` | "The path that is taken." reads as "chosen". | "The path that another item already holds." |
| `src/CodeKit/Documents/Nickelony.CodeKit.Documents.Views.Docking.Dock.Avalonia/DockedPanel.cs` | "The id that ... name the panel by." ends on a stranded preposition; "The text of the tab of the panel." chains "of". | "The id that names the panel in `ShowPanel` and in a saved `DockedPanelState`."; "The text of the panel's tab." |
| `src/CodeKit/Documents/Nickelony.CodeKit.Documents.Views/Tabs/EditorTab.cs` | "a person" beside the tree's "the user". | "the user". |
| `src/Toolkit/Nickelony.Toolkit.NativeIcons/ExecutableIconWriter.cs` | "stays where it was when it still fits before the next section, and otherwise, moves behind" carries the fallback comma outside a semicolon clause. | "...fits before the next section; otherwise, it moves behind the last section ..." |
| `src/CodeKit/LanguageFeatures/Nickelony.CodeKit.LanguageFeatures/Completion/CompletionItem.cs` | `AdditionalTextEdits` joins three facts with a semicolon in a 50-word sentence. | Three sentences, or a list of three items. |
| `src/Toolkit/Commands/Nickelony.Toolkit.Commands/CommandRunnerOptions.cs` | "The commands guide owns the rest." does not say what the reader finds there. | "The commands guide covers the dispatcher's threads and its refusals." after checking the section. |
| `src/Toolkit/Commands/Nickelony.Toolkit.Commands/RanEventArgs.cs` | "How the run ended, whatever the outcome." ends on a phrase that adds no fact. | "How the run ended, which the event reports for every outcome." |
| `src/Lsp/Nickelony.Lsp.Lua/LuaLanguageServerOptions.cs` | "A consumer can instead declare them" beside the tree's "a host". | "A host can instead declare them". |
| `src/CodeKit/LanguageFeatures/Nickelony.CodeKit.LanguageFeatures.Controllers/Navigation/CodeEditorDefinitionExtensions.cs` | `GoToDefinitionAsync` is 25 lines, all of them required elements, and the line aim reports it. | None: the word aims of question 2 stop reporting it. |
| `src/Toolkit/Undo/Nickelony.Toolkit.Undo/UndoHistoryOptions.cs` | `MaxDepth`'s remarks break mid-clause ("every record is disposed" / "at once"). | A layout question for REPO-10 and `ZA0901`, not a wording fix. |

### Inline comments

| File | What reads badly | Fix |
| --- | --- | --- |
| `src/Toolkit/Nickelony.Toolkit.FileWatching/Watching/FileWatcher.cs` | "Watcher registration state." labels the fields below it. | Delete it. |
| `src/Lsp/Nickelony.Lsp.Provider/Mirroring/MirroredDocumentSynchronizer.cs` | "Already invalidated by the send-site catch inside the per-document lane; see SynchronizeLatestDocumentAsync." opens without a subject and sends the reader away. | A full sentence that says why this catch only marks the connection unavailable. |
| `src/CodeKit/Documents/Nickelony.CodeKit.Documents.Views.Docking.AvalonDock.Wpf/AvalonDockEditorTarget.cs` | "The share of a child as a number in one scale, which a child with a fixed length does not have, ..." is a fragment over a method. | "Returns the share of a child on one scale. A child with a fixed length has none, so the snapshot gives it an equal share." |
| `src/Toolkit/Subprocess/Nickelony.Toolkit.Subprocess/ProcessHandle.cs` | "The genuine failure of an exit read - the process has not exited - is meaningful ..." uses a dash-pair aside. | Parentheses, or "An exit read fails when the process has not exited, and that failure is meaningful ...". |
| `src/Toolkit/Nickelony.Toolkit.AtomicFiles/FileHolderLocator.cs` | None: the measurement says what it counts. | The model for a constant. |
| `src/Toolkit/Nickelony.Toolkit.FileWatching/Changes/FileChangeDebouncer.cs` | None: it states the invariant the next line keeps. | The model for a "why" comment. |

### Pages

| File | What reads badly | Fix |
| --- | --- | --- |
| `docs/TextGuide.md` | "Text conventions" mixes three bold lead-in shapes in one list. | One shape, the term as the subject. |
| `docs/ClientGuide.md` | A dash-pair aside in "The stateful provider machinery"; "This guide ... owns the transport seam" uses the process verb; the hand wrap breaks before "provider package such as". | A colon list; "covers"; re-wrap the paragraph. |
| `src/Toolkit/Nickelony.Toolkit.FuzzyMatching/README.md` | "the scoring of the quick open of VS Code" chains "of". | "scored like VS Code's Quick Open". |
| `docs/UndoGuide.md` | "takes it alone" for "can use it alone". | The plain verb. |
| `docs/ShellIntegrationGuide.md` | The Authenticode failure mode sits in a plain bullet. | A warning callout. |
| `docs/DocumentViewsGuide.md` | "the person" throughout "Reviewing a change". | "the user". |
| `docs/EditorLanguageFeaturesGuide.md`, `docs/DocumentViewsGuide.md`, `docs/CommandsGuide.md` | 18,427, 13,850 and 11,902 words. | Split by task. |
| `src/CodeKit/Documents/Nickelony.CodeKit.Documents.Views/README.md` | 1,004 words against "about one screen". | Move the detail to the document views guide. |
| `docs/KeyBindingContextDesign.md` | None: its "Pairs multiply." list is the model of the claim shape. | Keep. |
| `docs/UndoGuide.md` opening | None: a sentence, the install command and a short example. | Keep. |

## Plan for the Phase 10 pass

The pass touches about 12,500 summaries, 4,100 remarks, 4,100 inline comment runs, 58 guides and 50 package
readmes, so it runs from worklists that the reports produce, one package or one page per commit.

1. **Decide and land the rules (owner, then one agent).** The owner answers this page. One Sonnet agent at high
   effort writes AGENTS.md, the style guide changes and guard changes G2 to G9, with the new guards in report
   mode first, and saves each worklist under `temp/phase10/`.
2. **Set the width (owner).** REPO-10 and the owner's format pass land first, so the rewrite wraps once.
3. **Mechanical pass (Sonnet, high).** One agent per family in its own worktree fills the `CS1591` gaps,
   writes `<inheritdoc/>` on implementations, replaces the openings G5 bans, replaces "the person", and fixes
   the list markup G6 bans. These edits move no fact, and a script confirms it per file.
4. **XML rewrite (Sonnet, xhigh).** One agent per package works through the summaries past 30 words, the
   remarks past 120, the exception lists, the missing units and defaults, and the restatement report. A package
   whose remarks move to a guide edits that guide in the same commit.
5. **Pages (Sonnet, xhigh; Opus for the splits).** Sonnet reworks lead-in shapes, callouts, list items past 50
   words and readmes past 400. Opus plans the split of each guide past 4,000 words, because a split decides the
   site's structure; Sonnet then moves the text.
6. **Inline comments (Sonnet, high).** The runs past 60 words, the label comments and the comments that send
   the reader elsewhere. Product code stays untouched.
7. **Review (Opus, two reviewers blind to this page).** Each reads a random tenth of the changed blocks of each
   package against the code, and grades the Docs category as `REVIEWING.md` says.

No step uses Haiku, by the owner's standing rule, and because a cut fact is the main risk of the pass.

The facts are protected four ways:

- **A fact ledger.** Before and after each commit, a script extracts per member every `cref`, `paramref`,
  `langword`, number and `<c>` literal, and the words that carry a contract: because, unless, so, only, never,
  at most, at least, before, after. A member whose set shrinks is flagged, and the agent restores the token or
  names the guide line that now holds it.
- **A brief that forbids a silent move.** A fact leaves a member only for a guide that states it or for a guide
  edit in the same commit, as the style guide's ChangeReviewSession example shows.
- **The compiler.** `dotnet build` after each package catches malformed XML (`CS1570`), a broken `cref`
  (`CS1574`) and the `ZA09` layout rules; the docs-example compile check runs after each guide.
- **Separate diffs.** Wording and layout never share a commit, and Stanza reformats only the files a commit
  touches, one file at a time.

## Sources

- [Recommended XML documentation tags](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/xmldoc/recommended-tags) - documenting each public member, the minimum `<summary>`, `<list>`, `<para>`, `<inheritdoc>` and the editor-only inheritance.
- [Insert XML documentation comments](https://learn.microsoft.com/en-us/visualstudio/ide/reference/generate-xml-documentation-comments) - the styles and lists that Quick Info renders.
- [dotnet-api-docs wiki](https://github.com/dotnet/dotnet-api-docs/wiki/Contribution-guidelines), with its [property](https://github.com/dotnet/dotnet-api-docs/wiki/Summary:-Property), [event](https://github.com/dotnet/dotnet-api-docs/wiki/Summary:-Event-related), [overload](https://github.com/dotnet/dotnet-api-docs/wiki/Summary:-Overloaded-member), [exception](https://github.com/dotnet/dotnet-api-docs/wiki/Exceptions) and [remarks](https://github.com/dotnet/dotnet-api-docs/wiki/Remarks) pages.
- [DocFX .NET API docs](https://dotnet.github.io/docfx/docs/dotnet-api-docs.html) - Markdown parsing of comments, and the [XML comment transform](https://github.com/dotnet/docfx/blob/main/src/Docfx.Dotnet/Resources/XmlCommentTransform.xsl) that drops untyped lists and loose item text.
- [Microsoft Writing Style Guide: lists](https://learn.microsoft.com/en-us/style-guide/scannable-content/lists), [top 10 tips](https://learn.microsoft.com/en-us/style-guide/top-10-tips-style-voice) and [turn on, turn off](https://learn.microsoft.com/en-us/style-guide/a-z-word-list-term-collections/t/turn-on-turn-off).
- [Google developer documentation style guide: API reference code comments](https://developers.google.com/style/api-reference-comments), [lists](https://developers.google.com/style/lists) and [accessibility](https://developers.google.com/style/accessibility).
