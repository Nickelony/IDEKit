using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.InlineValues;

/// <summary>
/// Describes a request for the values of a range of a document snapshot, while a debugger is stopped.
/// </summary>
/// <remarks>
/// Record equality compares the document URI, the text, the range and the context.
/// </remarks>
public sealed record InlineValueRequest
{
	/// <param name="documentUri">The URI of the document the text belongs to.</param>
	/// <param name="documentText">The current document snapshot text.</param>
	/// <param name="range">The range of the text to list the values of; an empty range lists none.</param>
	/// <param name="context">The stopped debugger, whose location a provider does not list values past.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="documentText"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="range"/> or the stopped location of <paramref name="context"/> does not fit
	/// within <paramref name="documentText"/>.
	/// </exception>
	public InlineValueRequest(DocumentUri documentUri, string documentText, TextRange range, InlineValueContext context)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(documentText);

		TextOffsetValidation.ValidateRange(textLength: documentText.Length, range, parameterName: nameof(range), rangeDescription: "inline value");

		TextOffsetValidation.ValidateRange(
			textLength: documentText.Length,
			range: context.StoppedLocation,
			parameterName: nameof(context),
			rangeDescription: "stopped location"
		);

		DocumentUri = documentUri;
		DocumentText = documentText;
		Range = range;
		Context = context;
	}

	/// <summary>The URI of the document the text belongs to.</summary>
	public DocumentUri DocumentUri { get; }

	/// <summary>The current document snapshot text.</summary>
	public string DocumentText { get; }

	/// <summary>The range of the text to list the values of.</summary>
	public TextRange Range { get; }

	/// <summary>The stopped debugger the values describe.</summary>
	public InlineValueContext Context { get; }
}
