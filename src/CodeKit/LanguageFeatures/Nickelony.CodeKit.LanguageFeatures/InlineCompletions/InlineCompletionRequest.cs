using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.InlineCompletions;

/// <summary>Describes an inline completion request against an immutable document snapshot.</summary>
/// <remarks>
/// Record equality compares the document URI, the text, the caret and the trigger.
/// </remarks>
public sealed record InlineCompletionRequest
{
	/// <param name="documentUri">The URI of the document the text belongs to.</param>
	/// <param name="documentText">The current document snapshot text.</param>
	/// <param name="caretOffset">The zero-based UTF-16 caret offset within <paramref name="documentText"/>.</param>
	/// <param name="triggerKind">Why the request was made.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="documentText"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="caretOffset"/> is negative or greater than the length of <paramref name="documentText"/>,
	/// or <paramref name="triggerKind"/> is not defined.
	/// </exception>
	public InlineCompletionRequest(
		DocumentUri documentUri,
		string documentText,
		int caretOffset,
		InlineCompletionTriggerKind triggerKind = InlineCompletionTriggerKind.Automatic
	)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(documentText);

		TextOffsetValidation.ValidateOffset(documentText, offset: caretOffset, parameterName: nameof(caretOffset), offsetDescription: "caret");

		if (!Enum.IsDefined(triggerKind))
			throw new ArgumentOutOfRangeException(nameof(triggerKind), triggerKind, "The trigger kind is not defined.");

		DocumentUri = documentUri;
		DocumentText = documentText;
		CaretOffset = caretOffset;
		TriggerKind = triggerKind;
	}

	/// <summary>The URI of the document the text belongs to.</summary>
	public DocumentUri DocumentUri { get; }

	/// <summary>The current document snapshot text.</summary>
	public string DocumentText { get; }

	/// <summary>The zero-based UTF-16 caret offset within <see cref="DocumentText"/>.</summary>
	public int CaretOffset { get; }

	/// <summary>Why the request was made.</summary>
	public InlineCompletionTriggerKind TriggerKind { get; }
}
