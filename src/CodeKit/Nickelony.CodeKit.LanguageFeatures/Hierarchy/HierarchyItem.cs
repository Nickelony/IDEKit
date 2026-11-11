using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Validation;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Hierarchy;

/// <summary>Represents one symbol of a call or type hierarchy: a function that calls or is called, or a type that extends or is extended.</summary>
/// <remarks>
/// The item can lie in a document that the host has not opened, so its ranges use the line and character model of <see cref="TextPosition"/>
/// and are stored as supplied. Instances use reference equality, and <see cref="Data"/> carries an opaque provider payload that the provider reads
/// again when the host expands the item.
/// </remarks>
public sealed class HierarchyItem
{
	private string? _detail;

	/// <param name="name">The display name of the symbol.</param>
	/// <param name="kind">The semantic category of the symbol.</param>
	/// <param name="documentUri">The URI of the document that declares the symbol.</param>
	/// <param name="range">The range of the whole declaration.</param>
	/// <param name="selectionRange">The range of the name of the symbol, which lies inside <paramref name="range"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="documentUri"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="name"/> is blank.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined <see cref="DocumentSymbolKind"/> value.</exception>
	public HierarchyItem(string name, DocumentSymbolKind kind, DocumentUri documentUri, TextPositionRange range, TextPositionRange selectionRange)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(documentUri);

		if (!Enum.IsDefined(kind))
		{
			throw new ArgumentOutOfRangeException(
				nameof(kind),
				kind,
				"The kind is not a defined symbol kind; default(DocumentSymbolKind) is not a valid kind."
			);
		}

		Name = name;
		Kind = kind;
		DocumentUri = documentUri;
		Range = range;
		SelectionRange = selectionRange;
	}

	/// <summary>The display name of the symbol.</summary>
	public string Name { get; }

	/// <summary>The semantic category of the symbol, in the vocabulary of the document symbols.</summary>
	public DocumentSymbolKind Kind { get; }

	/// <summary>The URI of the document that declares the symbol.</summary>
	public DocumentUri DocumentUri { get; }

	/// <summary>The range of the whole declaration.</summary>
	public TextPositionRange Range { get; }

	/// <summary>The range of the name of the symbol, which a host selects when it opens the item.</summary>
	public TextPositionRange SelectionRange { get; }

	/// <summary>
	/// The short line shown beside the name, such as the signature or the container; a blank value is treated as absent and any other is trimmed.
	/// </summary>
	public string? Detail
	{
		get => _detail;
		init => _detail = OptionalTextNormalizer.Normalize(value);
	}

	/// <summary>Indicates whether the symbol is deprecated, which a host draws struck through.</summary>
	public bool IsDeprecated { get; init; }

	/// <summary>The opaque provider payload, which the provider reads again when it expands the item.</summary>
	public object? Data { get; init; }
}
