using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Replacement;

/// <summary>Represents the confirmed before and after content and format of a document target.</summary>
public sealed record DocumentReplacementChange
{
	// The initializers only satisfy nullable analysis; every construction path assigns the fields
	// through the validating init accessors below.
	private DocumentUri? _documentUri;

	private readonly string _beforeContent = string.Empty;
	private readonly string _afterContent = string.Empty;

	/// <summary>The URI of the changed document.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public required DocumentUri DocumentUri
	{
		get => _documentUri ?? throw new InvalidOperationException("The document URI was not set.");
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_documentUri = value;
		}
	}

	/// <summary>The content of the document before the change.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public required string BeforeContent
	{
		get => _beforeContent;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_beforeContent = value;
		}
	}

	/// <summary>The content of the document after the change.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public required string AfterContent
	{
		get => _afterContent;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_afterContent = value;
		}
	}

	/// <summary>
	/// The document format before the change, or <see langword="null"/> when the producing path does not track it.
	/// </summary>
	public TextFileFormat? BeforeFileFormat { get; init; }

	/// <summary>
	/// The document format after the change, or <see langword="null"/> when the producing path does not track it.
	/// </summary>
	public TextFileFormat? AfterFileFormat { get; init; }
}
