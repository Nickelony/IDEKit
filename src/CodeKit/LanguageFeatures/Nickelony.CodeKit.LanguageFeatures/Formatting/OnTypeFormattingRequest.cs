using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Formatting;

/// <summary>Describes a request to format around the caret after a character was typed.</summary>
public sealed record OnTypeFormattingRequest
{
	/// <param name="documentUri">The URI of the document the text belongs to. A local provider may ignore it.</param>
	/// <param name="documentText">The document text after the character was typed.</param>
	/// <param name="caretOffset">
	/// The zero-based UTF-16 offset of the caret in <paramref name="documentText"/>, which follows the typed character.
	/// </param>
	/// <param name="triggerCharacter">The typed character that triggered the request.</param>
	/// <param name="options">The formatting options.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/>, <paramref name="documentText"/>,
	/// <paramref name="triggerCharacter"/> or <paramref name="options"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="caretOffset"/> is negative or greater than the length of <paramref name="documentText"/>.
	/// </exception>
	public OnTypeFormattingRequest(DocumentUri documentUri, string documentText, int caretOffset, string triggerCharacter, FormattingOptions options)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		ArgumentNullException.ThrowIfNull(documentText);
		ArgumentNullException.ThrowIfNull(triggerCharacter);
		ArgumentNullException.ThrowIfNull(options);

		TextOffsetValidation.ValidateOffset(documentText, offset: caretOffset, parameterName: nameof(caretOffset), offsetDescription: "caret");

		DocumentUri = documentUri;
		DocumentText = documentText;
		CaretOffset = caretOffset;
		TriggerCharacter = triggerCharacter;
		Options = options;
	}

	/// <summary>The URI of the document the text belongs to.</summary>
	public DocumentUri DocumentUri { get; }

	/// <summary>The document text after the character was typed.</summary>
	public string DocumentText { get; }

	/// <summary>
	/// The zero-based UTF-16 offset of the caret in <see cref="DocumentText"/>, which follows the typed character.
	/// </summary>
	public int CaretOffset { get; }

	/// <summary>The typed character that triggered the request.</summary>
	public string TriggerCharacter { get; }

	/// <summary>The formatting options.</summary>
	public FormattingOptions Options { get; }
}
