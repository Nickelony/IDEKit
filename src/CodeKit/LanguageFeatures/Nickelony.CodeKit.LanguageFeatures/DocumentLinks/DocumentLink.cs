using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Validation;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.DocumentLinks;

/// <summary>Represents a range of a document that links to a file or a URL.</summary>
/// <remarks>
/// A provider that computes targets on demand lists a link without a <see cref="Target"/>,
/// and <see cref="IDocumentLinkResolver"/> completes the one the user chose. Instances use reference equality,
/// and <see cref="Data"/> carries an opaque provider payload that the resolver reads.
/// </remarks>
public sealed class DocumentLink
{
	private string? _tooltip;

	/// <param name="range">
	/// The span of the link in the text of the request, whose offsets are zero-based UTF-16 code units.
	/// </param>
	/// <param name="target">
	/// The document or URL the link points to, or <see langword="null"/> when the provider resolves it on demand.
	/// </param>
	/// <exception cref="ArgumentException"><paramref name="range"/> is empty.</exception>
	public DocumentLink(TextRange range, DocumentUri? target = null)
	{
		if (range.IsEmpty)
			throw new ArgumentException("A link covers at least one character.", nameof(range));

		Range = range;
		Target = target;
	}

	/// <summary>The span of the link in the text of the request.</summary>
	public TextRange Range { get; }

	/// <summary>
	/// The document or URL the link points to, or <see langword="null"/> when the provider resolves the target
	/// through <see cref="IDocumentLinkResolver"/>.
	/// </summary>
	/// <remarks>
	/// The target is a file or any other document, whose <see cref="DocumentUri.Scheme"/> tells the host
	/// how to open it.
	/// </remarks>
	public DocumentUri? Target { get; }

	/// <summary>The text that explains the link; blank values are treated as absent and others are trimmed.</summary>
	public string? Tooltip
	{
		get => _tooltip;
		init => _tooltip = OptionalTextNormalizer.Normalize(value);
	}

	/// <summary>The opaque provider payload, which the provider reads again when it resolves the link.</summary>
	public object? Data { get; init; }
}
