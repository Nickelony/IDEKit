using Nickelony.CodeKit.LanguageFeatures.Markup;

namespace Nickelony.CodeKit.LanguageFeatures.InlayHints;

/// <summary>
/// Represents a label shown between two characters of a document, such as the name of a parameter or an inferred type.
/// </summary>
/// <remarks>
/// A hint is drawn but not part of the text: a host takes horizontal space for it and leaves the caret,
/// the selection and the document unchanged. Instances use reference equality, and <see cref="Data"/> carries an opaque
/// provider payload that the resolver reads.
/// </remarks>
public sealed class InlayHint
{
	/// <param name="offset">
	/// The zero-based UTF-16 offset in the text of the request that the hint is drawn before.
	/// </param>
	/// <param name="label">The text of the hint.</param>
	/// <param name="kind">What the hint tells.</param>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="offset"/> is negative, or <paramref name="kind"/> is not defined.
	/// </exception>
	/// <exception cref="ArgumentException"><paramref name="label"/> is empty.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="label"/> is <see langword="null"/>.</exception>
	public InlayHint(int offset, string label, InlayHintKind kind = InlayHintKind.Other)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(offset);
		ArgumentException.ThrowIfNullOrEmpty(label);

		if (!Enum.IsDefined(kind))
			throw new ArgumentOutOfRangeException(nameof(kind), kind, "The hint kind is not defined.");

		Offset = offset;
		Label = label;
		Kind = kind;
	}

	/// <summary>The offset in the text of the request that the hint is drawn before.</summary>
	public int Offset { get; }

	/// <summary>The text of the hint, without its padding.</summary>
	public string Label { get; }

	/// <summary>What the hint tells.</summary>
	public InlayHintKind Kind { get; }

	/// <summary>Whether the hint is drawn with a space before it.</summary>
	public bool PaddingLeft { get; init; }

	/// <summary>Whether the hint is drawn with a space after it.</summary>
	public bool PaddingRight { get; init; }

	/// <summary>The text that explains the hint, or <see langword="null"/> when the provider lists none.</summary>
	/// <remarks>
	/// A provider that computes the tooltip on demand lists
	/// the hint without one, and <see cref="IInlayHintResolver"/> completes it.
	/// </remarks>
	public MarkupContent? Tooltip { get; init; }

	/// <summary>The opaque provider payload, which the provider reads again when it resolves the hint.</summary>
	public object? Data { get; init; }
}
