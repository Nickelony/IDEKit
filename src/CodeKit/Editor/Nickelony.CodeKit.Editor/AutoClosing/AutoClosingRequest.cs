using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.AutoClosing;

/// <summary>Carries the inputs of an auto-closing action resolution.</summary>
/// <remarks>
/// <para>
/// Built on the keystroke path and passed by <see langword="in"/>, so a resolver
/// call copies nothing. The caret is clamped to the snapshot bounds. A <see langword="null"/> tracking callback
/// means nothing is tracked, so no closing text qualifies under <see cref="AutoClosingTrackingMode.TrackedOnly"/>;
/// a wrapping request resolves only an insert, never a skip.
/// </para>
/// <para>
/// <paramref name="ScopeAtOffset"/> classifies the insertion point at an offset, as a string, a comment or plain code,
/// so the resolver can keep a pair out of the kinds that <see cref="AutoClosingPair.NotIn"/> names and can leave
/// the text of another scope out of its lookahead. A <see langword="null"/> callback treats all text as code.
/// </para>
/// </remarks>
public readonly record struct AutoClosingRequest(
	ITextSnapshot Snapshot,
	int CaretOffset,
	string InputText,
	AutoClosingOptions Options,
	bool IsWrappingSelection = false,
	Func<int, bool>? IsTrackedClosingText = null,
	Func<int, AutoClosingScopeKinds>? ScopeAtOffset = null
);
