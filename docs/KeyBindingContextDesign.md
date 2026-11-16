# Key-binding context tokens - design rationale

A binding can be scoped to a host-defined **context token**, so one control hosts several mutually
exclusive modes, such as geometry editing and texture editing, without a catalog per mode. This document
covers the model, the conflict table its one rule produces, the decisions that follow from it, and the rejected
alternatives.

## 1. Why a token

Focus and mode are different dimensions. Focus is a stack: with one service and dispatcher per pane, the
chain asks the focused pane's dispatcher first, and a `NotHandled` outcome falls through to the next one:

```csharp
chain.Dispatch(keyStroke, context);   // one dispatcher per focusable pane
```

A mode changes inside one control. Without a token, a host would express each mode as one more service and
dispatcher pair, and that costs:

- **Pairs multiply.** The host keeps one pair per mode alive and swaps or re-orders the pairs on every mode
  change.
- **Shared bindings multiply.** Every chord the modes share (`Ctrl+S`, `Ctrl+Z`, `F5`, camera keys) is
  declared in every catalog, or moved into a shared catalog where it cannot be customized per mode.
- **A mode switch strands a chord.** The pending-chord buffer lives on a dispatcher, so a mode change between
  `Ctrl+K` and the next stroke moves another dispatcher ahead of the one that holds the buffer.
- **Nothing is declarable.** No catalog can say "this binding exists only in geometry mode", so a shortcut UI
  cannot list or filter it, `Validate` cannot report "`Ctrl+E` is taken in texture mode", and conflict
  analysis cannot see that the *same chord in two different modes is legal*.

The same gap appears in any state that is not focus: a timeline versus a viewport, a numeric transform HUD that
swallows single-letter keys, or a modal drag.

## 2. The model

A **context token** is an opaque, host-authored string that names the state a binding belongs to.

- `null` means **always active**. This is where the shared `Ctrl+S` and `F5` bindings go.
- Any other value is a token the host defines, such as `"geometry"`.
- The host guarantees that at most one token is active at a time, and it publishes the active token, or `null`.

That guarantee keeps the model cheap, and everything below follows from it.

### 2.1 The one rule

> **Two bindings conflict when their contexts can be active at the same time**: the same token, or either
> one is `null` (always).

The rule decides which bindings compete:

| Situation | Co-active? | Result |
|---|---|---|
| Same chord, same token, two commands | yes | conflict (`KeyBindingOutcome.Conflict` under `Reject`) |
| Same chord, one always and one context-scoped | yes | conflict; only the context-scoped side can take the chord over (2.2) |
| Same chord, two different tokens | no | **legal** |
| Chord `A` is a strict prefix of chord `B`, same token | yes | `KeyBindingOutcome.PrefixConflict` |
| Chord `A` is a strict prefix of chord `B`, one always | yes | `PrefixConflict` |
| Chord `A` is a strict prefix of chord `B`, different tokens | no | legal |

Because tokens are mutually exclusive, co-activeness is decidable in one string comparison. The
"one chord resolves to at most one command" invariant survives as "one chord resolves to at most one command
*per active context*". That is why this design is small: it needs no parser, no evaluator and no precedence
rule beyond the two-probe lookup in section 2.2.

### 2.2 Precedence and lookup

A lookup is two exact probes: the active token first, then the always-active context.

```text
TryGetCommandId(chord, null)       -> probe (always, chord)
TryGetCommandId(chord, "geometry") -> probe ("geometry", chord); if miss, probe (always, chord)
```

The order decides one asymmetric case. A context-scoped command's override, under
`KeyBindingConflictPolicy.Replace` or in a loaded document, may shadow a remappable always-active default.
Both claims stay in the map. The token probe finds the override in its own context, and in every other context
the default still dispatches and `GetBindings` still reports it. The reverse is refused: an always-active
override never displaces a context-scoped binding, because that binding's command would become unreachable in
its own context.

`IsChordPrefix(chord, token, predicate)` uses the same two buckets, except that it does not offer the
predicate an always-active command whose every chord under the prefix is claimed by the token's context,
because that chord resolves to the command of the context.

## 3. Decisions

- **The token is an init-only `Context` property of the descriptor.** The constructor already ends in a
  `params` tail, so a positional argument would force a second public overload.
- **An empty or whitespace token is rejected, never normalized.** Treating it as the always-active context would
  make a mistyped token resolve the always-active bindings instead of failing at declaration. Tokens compare
  ordinally, like command ids.
- **The service exposes the tokens the catalog declares.** A host that publishes `"Geometry"` while the catalog
  declares `"geometry"` would silently fall back to the always-active bindings, and the set lets the host fail at
  startup.
- **A lookup takes a required context, and `null` means always active.** A one-argument overload would only
  forward to the two-argument form, because a missing context and a `null` context mean the same.
- **`Validate` and `ApplyAsync` take no context.** The context of a proposal comes from the descriptor of its
  command, and the contexts of everything it can collide with come from the catalog, so the service already holds
  both sides.
- **The prefix probe takes the predicate that tells whether a command can run.** "Is this stroke the start of a
  chord" means either that a longer chord is bound under it or that a command that can run completes one. The
  dispatcher needs the second meaning, and a predicate that accepts every command asks the first alone.
- **The token is never persisted.** The context of a command is a property of its catalog descriptor, so an
  override stores chords for a command id and nothing else. A user override of a mode-specific command stays in
  its mode, and two override entries may claim one chord when their commands belong to different contexts.
- **The host supplies the token with each stroke.** The package owns the buffer and the sequencing, and the host
  owns what the current mode is. A per-call argument, rather than a delegate in the constructor, keeps the
  dispatcher free of a second source of truth for host state and makes the mode-change rule directly testable.
- **A mode change drops a pending chord.** Checking the buffered strokes again in the new mode would resurrect a
  chord the user never started there, and the meaning of the strokes is mode-specific by assumption.
- **The chain returns the outcome of the pending dispatcher directly.** The tempting rule, in which a
  `NotHandled` outcome continues into the priority walk, is unsound: a wrong continuation stroke must end the chord
  rather than reach a lower-priority context, and the dispatcher reports it as `Abandoned`, which is final. A
  buffered chord whose context has become inactive is abandoned first, so a mode change never swallows the stroke.
- **Conflict analysis compares co-active bindings only.** `Replace` never reaches across contexts, because two
  different tokens are never co-active, and a chord owned by a command in another context is no conflict.
- **A claim that collides with a preserved entry is a conflict in every context.** A preserved entry has no
  descriptor, so its context is unknown. The alternative would accept a document that loads now and fails once its
  command is cataloged. Only a claim the operation introduces is checked, so a collision that a loaded document
  already carries does not block an unrelated mutation.

## 4. Non-goals

- **No expression language.** No `editorTextFocus && !inSnippetMode`. A mode is one token, and a condition that
  varies independently of a mode is the `CanRunCommand` predicate of a dispatcher.
- **No multiple tokens per command** and **no token hierarchy**. "Applies in several modes" is expressed by
  declaring the command's chord in the always-active context, which is the same thing for a mutually exclusive
  dimension.
- **No per-binding conditions in the user override file.** A predicate is application structure, not user
  data; a persisted predicate would need a serializable condition language and would let an edited settings
  file change dispatch semantics.
- **No context-specific outcome or policy.** A collision between co-active contexts reports
  `KeyBindingOutcome.Conflict` or `PrefixConflict` under the ordinary `KeyBindingConflictPolicy` values.
- **No context-specific cancel trigger.** Escape, focus loss, and any idle timeout cancel a chord whatever the
  active token; the only token-driven cancellation is the mode-change drop in section 3.

## 5. How this composes with the priority chain

The [guide](KeyBindingsHostingGuide.md#dispatch-and-hosting) says which mechanism serves modes and which serves panes.
The two compose without interference. Every pane's dispatcher receives the one active token, so a mode-scoped
binding resolves only while its mode is active, and the chain still routes a chord continuation to the dispatcher
that owns it.

## 6. Rejected alternatives

- **A `when` expression over host keys**, as the `when` clause of VS Code. Rejected: VS Code keeps several
  bindings per key and lets the last matching one win, so a catalog is never conflict-free and a clash shows only
  as advice. Here `Validate` and `ApplyAsync` refuse a clash up front, which needs "can these two bindings hold
  together?" decided before the keys have values. That question has an answer only for keys the host declares
  independent or exclusive, so the package would need a registry of host keys and a parser, an evaluator and an
  error surface on top, and would hold a second copy of host state. The condition a host needs is availability,
  which it already answers per command in `CanRunCommand` at dispatch.
- **Several commands on one chord in one context, with the first that can run winning.** Rejected: "one chord
  resolves to at most one command per active context" is the invariant behind the lookup, the bindings of a
  command, the display text and every conflict outcome. Relaxing it makes dispatch order-sensitive and turns
  `Conflict` into advice. A tier of a `KeyBindingDispatcherChain` gives the same behavior with a catalog per
  condition, and the [guide](KeyBindingsHostingGuide.md#two-commands-on-one-chord) shows it.
- **An ordered rule list in which the last matching rule wins**, as VS Code answers that question. Rejected: it
  makes dispatch order-sensitive.
- **Per-binding conditions stored in the user override file.** Rejected: predicates are application structure,
  and a persisted condition language would let a settings file change dispatch semantics. It would also break the
  guarantee that a settings document only maps commands to chords.
- **A token hierarchy** (`geometry` implies `viewport`). Rejected: it reintroduces overlap ambiguity, and the
  always-active context already expresses "applies everywhere".
- **Expressing modes with one service/dispatcher pair per mode** (a host-side workaround). Rejected as the
  *design* for the costs section 1 lists. It remains a valid host-side workaround for a host that does not use the
  context model.
- **A separate `KeyboardBindingMode` enum shipped by the package.** Rejected: the package does not know the host's
  modes, and a closed enum would force every host into the same vocabulary.
