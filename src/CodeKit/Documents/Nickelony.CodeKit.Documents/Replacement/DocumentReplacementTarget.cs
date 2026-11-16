using Nickelony.CodeKit.Documents;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Replacement;

/// <summary>Describes one prepared document replacement for <see cref="DocumentReplacementApplier"/>.</summary>
/// <remarks>
/// Every member is required and init-only,
/// so same-typed values cannot be swapped by argument position, and the string members reject a <see langword="null"/>
/// value in their init accessors. <see cref="Identity"/> carries the document instance, URI, and preflight version
/// through the same <see cref="DocumentRequestIdentity"/> value the replacement requests use, and its URI
/// is the one the applier groups by and reports, so a result names the document as the store does. The before values
/// drive no-op detection and the change record; the applier does not verify they still match.
/// </remarks>
public sealed record DocumentReplacementTarget
{
	// The initializers only satisfy nullable analysis; every construction path assigns the fields
	// through the validating init accessors below.
	private readonly string _beforeContent = string.Empty;
	private readonly string _afterContent = string.Empty;

	/// <summary>The document instance, URI, and the version the replacement expects.</summary>
	public required DocumentRequestIdentity Identity { get; init; }

	/// <summary>The content of the document before the replacement.</summary>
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

	/// <summary>The file format of the document before the replacement.</summary>
	public required TextFileFormat BeforeFileFormat { get; init; }

	/// <summary>The content of the document after the replacement.</summary>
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

	/// <summary>The file format of the document after the replacement.</summary>
	public required TextFileFormat AfterFileFormat { get; init; }
}
