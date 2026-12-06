using System.Collections.ObjectModel;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.CodeKit.Text.Validation;

namespace Nickelony.CodeKit.LanguageFeatures.Diagnostics;

/// <summary>Represents a single diagnostic produced for a document snapshot.</summary>
/// <remarks>
/// Instances use structural value equality over every member, with <see cref="RelatedInformation"/> compared element
/// by element in order, so hosts can diff diagnostic lists with the default comparer and deduplicate across producers;
/// use <see cref="object.ReferenceEquals(object?, object?)"/> for identity-sensitive checks.
/// </remarks>
public sealed class Diagnostic : IEquatable<Diagnostic>
{
	private string? _source;
	private string? _code;

	private Uri? _codeLink;
	private ReadOnlyCollection<DiagnosticRelatedInformation> _relatedInformation = CollectionSnapshots.Empty<DiagnosticRelatedInformation>();

	/// <param name="severity">
	/// The diagnostic severity. Unknown values are accepted and passed through; a renderer maps
	/// them to its default presentation.
	/// </param>
	/// <param name="message">The diagnostic message.</param>
	/// <param name="range">
	/// The zero-based diagnostic range. An empty range marks a position, and exact-offset selection still reaches
	/// it at its offset.
	/// </param>
	/// <exception cref="ArgumentException"><paramref name="message"/> is blank.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="message"/> is <see langword="null"/>.</exception>
	public Diagnostic(DiagnosticSeverity severity, string message, TextRange range)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(message);

		Severity = severity;
		Message = message;
		Range = range;
	}

	/// <summary>The severity of the diagnostic; an unknown value passes through unchanged.</summary>
	public DiagnosticSeverity Severity { get; }

	/// <summary>The message that the diagnostic shows, which is never blank.</summary>
	public string Message { get; }

	/// <summary>
	/// The optional identifier of the tool that produced the diagnostic (LSP <c>Diagnostic.source</c>),
	/// or <see langword="null"/> when the producer did not supply one; a blank assignment is treated as absent.
	/// </summary>
	public string? Source
	{
		get => _source;
		init => _source = OptionalTextNormalizer.Normalize(value);
	}

	/// <summary>
	/// The optional producer-assigned code of the diagnostic (LSP <c>Diagnostic.code</c>),
	/// or <see langword="null"/> when the producer did not supply one; a blank assignment is treated as absent.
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
	/// <remarks>
	/// An editor fades the text of an <see cref="DiagnosticTags.Unnecessary"/> diagnostic and strikes through the text
	/// of a <see cref="DiagnosticTags.Deprecated"/> one, whatever the severity.
	/// </remarks>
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

	/// <summary>The diagnostic span as a <see cref="TextRange"/>.</summary>
	/// <remarks>
	/// A host finds the diagnostics
	/// near a range with <see cref="TextRange.IntersectsWith(TextRange)"/>:
	/// <c>diagnostic.Range.IntersectsWith(range)</c>. <see cref="TextRange.OverlapsWith(TextRange)"/> asks for a
	/// shared character instead, and <see cref="TextRange.Touches(int)"/> is the rule of a caret.
	/// </remarks>
	public TextRange Range { get; }

	/// <summary>Determines whether the diagnostic span contains the supplied offset.</summary>
	/// <param name="offset">The zero-based offset to check.</param>
	/// <returns>
	/// <see langword="true"/> when the offset falls within the diagnostic span; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// The span uses an inclusive start and exclusive end. An empty span contains exactly its offset, so a zero-length
	/// diagnostic stays reachable through exact-offset selection; a negative offset never matches because the span
	/// starts at zero or later.
	/// </remarks>
	public bool ContainsOffset(int offset) => Range.IsEmpty ? offset == Range.Offset : Range.Contains(offset);

	/// <summary>Returns a copy of the diagnostic that covers another range and keeps every other member.</summary>
	/// <param name="range">The range of the copy.</param>
	/// <returns>The copy.</returns>
	public Diagnostic WithRange(TextRange range)
	{
		return new Diagnostic(Severity, Message, range)
		{
			Source = Source,
			Code = Code,
			CodeLink = CodeLink,
			Tags = Tags,
			RelatedInformation = RelatedInformation,
		};
	}

	/// <inheritdoc/>
	public bool Equals(Diagnostic? other)
	{
		if (other is null || Severity != other.Severity || Range != other.Range || Tags != other.Tags || CodeLink != other.CodeLink)
			return false;

		return string.Equals(Message, other.Message, StringComparison.Ordinal)
			&& string.Equals(Source, other.Source, StringComparison.Ordinal)
			&& string.Equals(Code, other.Code, StringComparison.Ordinal)
			&& RelatedInformation.SequenceEqual(other.RelatedInformation);
	}

	/// <inheritdoc/>
	public override bool Equals(object? obj) => obj is Diagnostic other && Equals(other);

	/// <summary>
	/// Determines whether two diagnostics are equal using the same structural value
	/// equality as <see cref="Equals(Diagnostic?)"/>; hosts can diff diagnostic lists with <c>==</c>.
	/// </summary>
	/// <param name="left">The left diagnostic.</param>
	/// <param name="right">The right diagnostic.</param>
	/// <returns><see langword="true"/> when the diagnostics are equal; otherwise, <see langword="false"/>.</returns>
	public static bool operator ==(Diagnostic? left, Diagnostic? right) => left is null ? right is null : left.Equals(right);

	/// <summary>
	/// Determines whether two diagnostics are not equal using the same structural value equality
	/// as <see cref="Equals(Diagnostic?)"/>.
	/// </summary>
	/// <param name="left">The left diagnostic.</param>
	/// <param name="right">The right diagnostic.</param>
	/// <returns>
	/// <see langword="true"/> when the diagnostics are not equal; otherwise, <see langword="false"/>.
	/// </returns>
	public static bool operator !=(Diagnostic? left, Diagnostic? right) => !(left == right);

	/// <inheritdoc/>
	public override int GetHashCode()
	{
		var hash = new HashCode();

		hash.Add(Severity);
		hash.Add(Message, StringComparer.Ordinal);
		hash.Add(Source, StringComparer.Ordinal);
		hash.Add(Code, StringComparer.Ordinal);
		hash.Add(Range);
		hash.Add(Tags);
		hash.Add(CodeLink);

		foreach (DiagnosticRelatedInformation related in RelatedInformation)
			hash.Add(related);

		return hash.ToHashCode();
	}
}
