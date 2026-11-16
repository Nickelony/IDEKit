namespace Nickelony.CodeKit.Text.Diagnostics;

/// <summary>
/// Describes a document range, its diagnostic severity and the tags that change how its text is drawn.
/// </summary>
/// <param name="Range">The document range the diagnostic covers.</param>
/// <param name="Severity">How serious the diagnostic is.</param>
/// <param name="Tags">The tags of the diagnostic; <see cref="DiagnosticTags.None"/> when it has none.</param>
/// <remarks>
/// Offsets are zero-based UTF-16 code-unit positions.
/// A consumer clamps the range to the document when it renders the segment, and it widens an empty
/// range to one code unit when the document is non-empty. A renderer decides the visual treatment of every severity,
/// including <see cref="DiagnosticSeverity.None"/> (unspecified) and unrecognized values.
/// </remarks>
public readonly record struct DiagnosticSegment(TextRange Range, DiagnosticSeverity Severity, DiagnosticTags Tags = DiagnosticTags.None);
