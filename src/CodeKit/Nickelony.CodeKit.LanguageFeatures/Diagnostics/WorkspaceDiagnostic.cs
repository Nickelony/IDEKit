using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.CodeKit.Text.Validation;

namespace Nickelony.CodeKit.LanguageFeatures.Diagnostics;

/// <summary>Represents one diagnostic of a document that the host has not opened, located by line and character.</summary>
/// <remarks>
/// A source reads no text of an unopened document, so the range carries the line and character the producer reported, counted the way
/// the producer counts lines, instead of the offsets a <see cref="Diagnostic"/> holds. A host that lists the problem converts the range with the text
/// of the file when it shows or opens it. Instances compare by value over every member.
/// </remarks>
public sealed record WorkspaceDiagnostic
{
	private readonly string? _source;
	private readonly string? _code;

	/// <param name="severity">
	/// The diagnostic severity. Unknown values are accepted and passed through; a renderer maps them to its default presentation.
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
	/// The optional producer-assigned code of the diagnostic, or <see langword="null"/> when the producer did not supply one; a blank assignment
	/// is treated as absent.
	/// </summary>
	public string? Code
	{
		get => _code;
		init => _code = OptionalTextNormalizer.Normalize(value);
	}
}
