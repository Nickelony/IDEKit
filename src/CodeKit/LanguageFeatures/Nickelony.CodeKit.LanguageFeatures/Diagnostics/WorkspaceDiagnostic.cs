using System.Collections.ObjectModel;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.CodeKit.Text.Validation;

namespace Nickelony.CodeKit.LanguageFeatures.Diagnostics;

/// <summary>
/// Represents one diagnostic of a document that the host has not opened, located by line and character.
/// </summary>
/// <remarks>
/// A source reads no text of an unopened document, so the range carries the line and character the producer reported,
/// counted the way the producer counts lines, instead of the offsets a <see cref="Diagnostic"/> holds.
/// A host that lists the problem converts the range with the text of the file when it shows
/// or opens it. Instances compare by value over every member, and <see cref="RelatedInformation"/> element by element
/// in order.
/// </remarks>
public sealed record WorkspaceDiagnostic
{
	private readonly string? _source;
	private readonly string? _code;

	private readonly Uri? _codeLink;
	private readonly ReadOnlyCollection<DiagnosticRelatedInformation> _relatedInformation = CollectionSnapshots.Empty<DiagnosticRelatedInformation>();

	/// <param name="severity">
	/// The diagnostic severity. Unknown values are accepted and passed through; a renderer maps
	/// them to its default presentation.
	/// </param>
	/// <param name="message">The diagnostic message.</param>
	/// <param name="range">The zero-based diagnostic range. An empty range marks a position.</param>
	/// <exception cref="ArgumentException"><paramref name="message"/> is blank.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="message"/> is <see langword="null"/>.</exception>
	public WorkspaceDiagnostic(DiagnosticSeverity severity, string message, TextPositionRange range)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(message);

		Severity = severity;
		Message = message;
		Range = range;
	}

	/// <summary>The diagnostic severity.</summary>
	public DiagnosticSeverity Severity { get; }

	/// <summary>The diagnostic message.</summary>
	public string Message { get; }

	/// <summary>The zero-based diagnostic range.</summary>
	public TextPositionRange Range { get; }

	/// <summary>
	/// The optional identifier of the tool that produced the diagnostic, or <see langword="null"/> when the producer
	/// did not supply one; a blank assignment is treated as absent.
	/// </summary>
	public string? Source
	{
		get => _source;
		init => _source = OptionalTextNormalizer.Normalize(value);
	}

	/// <summary>
	/// The optional producer-assigned code of the diagnostic, or <see langword="null"/> when the producer
	/// did not supply one; a blank assignment is treated as absent.
	/// </summary>
	public string? Code
	{
		get => _code;
		init => _code = OptionalTextNormalizer.Normalize(value);
	}

	/// <summary>
	/// The absolute link to the documentation of <see cref="Code"/>, or <see langword="null"/> when the producer
	/// gave none.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned link is not an absolute URI.</exception>
	public Uri? CodeLink
	{
		get => _codeLink;
		init
		{
			if (value is { IsAbsoluteUri: false })
				throw new ArgumentException("The code link must be an absolute URI.", nameof(value));

			_codeLink = value;
		}
	}

	/// <summary>
	/// The tags that change how an editor draws the text of the diagnostic;
	/// <see cref="DiagnosticTags.None"/> when it has none.
	/// </summary>
	public DiagnosticTags Tags { get; init; }

	/// <summary>
	/// The places that explain the diagnostic, in the order the producer gave them; empty when it gave none.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned list contains a <see langword="null"/> element.</exception>
	/// <remarks>
	/// The diagnostic keeps an owned copy of the assigned list, and a <see langword="null"/> assignment leaves
	/// the list empty.
	/// </remarks>
	public IReadOnlyList<DiagnosticRelatedInformation> RelatedInformation
	{
		get => _relatedInformation;
		init => _relatedInformation = CollectionSnapshots.Capture(value, "related information", nameof(value));
	}

	/// <inheritdoc/>
	public bool Equals(WorkspaceDiagnostic? other)
	{
		if (other is null)
			return false;

		if (ReferenceEquals(this, other))
			return true;

		return Severity == other.Severity
			&& Range == other.Range
			&& Tags == other.Tags
			&& CodeLink == other.CodeLink
			&& string.Equals(Message, other.Message, StringComparison.Ordinal)
			&& string.Equals(Source, other.Source, StringComparison.Ordinal)
			&& string.Equals(Code, other.Code, StringComparison.Ordinal)
			&& RelatedInformation.SequenceEqual(other.RelatedInformation);
	}

	/// <inheritdoc/>
	public override int GetHashCode()
	{
		var hash = new HashCode();

		hash.Add(Severity);
		hash.Add(Message, StringComparer.Ordinal);
		hash.Add(Range);
		hash.Add(Source, StringComparer.Ordinal);
		hash.Add(Code, StringComparer.Ordinal);
		hash.Add(CodeLink);
		hash.Add(Tags);

		foreach (DiagnosticRelatedInformation related in RelatedInformation)
			hash.Add(related);

		return hash.ToHashCode();
	}
}
