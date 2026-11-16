using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.LinkedEditing;

/// <summary>Describes a request for the ranges that change together with the one at a document offset.</summary>
public sealed record LinkedEditingRangeRequest
{
	/// <param name="documentUri">The URI of the document the text belongs to. A local provider may ignore it.</param>
	/// <param name="documentText">The current document snapshot text.</param>
	/// <param name="caretOffset">
	/// The zero-based UTF-16 offset of the caret within <paramref name="documentText"/>.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="documentText"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="caretOffset"/> is negative or greater than the length of <paramref name="documentText"/>.
	/// </exception>
	public LinkedEditingRangeRequest(DocumentUri documentUri, string documentText, int caretOffset)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(documentText);

		TextOffsetValidation.ValidateOffset(documentText, offset: caretOffset, parameterName: nameof(caretOffset), offsetDescription: "caret");

		DocumentUri = documentUri;
		DocumentText = documentText;
		CaretOffset = caretOffset;
	}

	/// <summary>The URI of the document the text belongs to.</summary>
	public DocumentUri DocumentUri { get; }

	/// <summary>The current document snapshot text.</summary>
	public string DocumentText { get; }

	/// <summary>The zero-based UTF-16 offset of the caret within <see cref="DocumentText"/>.</summary>
	public int CaretOffset { get; }
}
