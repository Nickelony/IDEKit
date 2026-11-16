using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Formatting;

/// <summary>Describes a request to format a whole document.</summary>
public sealed record FormattingRequest
{
	/// <param name="documentUri">The URI of the document the text belongs to. A local provider may ignore it.</param>
	/// <param name="documentText">The current document snapshot text.</param>
	/// <param name="options">The formatting options.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/>, <paramref name="documentText"/> or <paramref name="options"/>
	/// is <see langword="null"/>.
	/// </exception>
	public FormattingRequest(DocumentUri documentUri, string documentText, FormattingOptions options)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		ArgumentNullException.ThrowIfNull(documentText);
		ArgumentNullException.ThrowIfNull(options);

		DocumentUri = documentUri;
		DocumentText = documentText;
		Options = options;
	}

	/// <summary>The URI of the document the text belongs to.</summary>
	public DocumentUri DocumentUri { get; }

	/// <summary>The current document snapshot text.</summary>
	public string DocumentText { get; }

	/// <summary>The formatting options.</summary>
	public FormattingOptions Options { get; }
}
