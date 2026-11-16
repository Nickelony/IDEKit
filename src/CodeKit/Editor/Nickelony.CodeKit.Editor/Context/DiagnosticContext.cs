using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;

namespace Nickelony.CodeKit.Editor.Context;

/// <summary>
/// One diagnostic of an open document, placed by line and character in the text the editor shows now.
/// </summary>
/// <param name="Severity">How serious the diagnostic is.</param>
/// <param name="Message">What is wrong.</param>
/// <param name="Code">The code the producer gave the diagnostic, or <see langword="null"/> for none.</param>
/// <param name="Source">The tool that produced the diagnostic, or <see langword="null"/> for none.</param>
/// <param name="Range">The zero-based range the diagnostic covers; an empty range marks a position.</param>
public sealed record DiagnosticContext(DiagnosticSeverity Severity, string Message, string? Code, string? Source, TextPositionRange Range);
