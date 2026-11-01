using Nickelony.CodeKit.Text.Diagnostics;

namespace Nickelony.Samples;

/// <summary>One diagnostic as the query command that reads diagnostics reports it.</summary>
/// <param name="Severity">How serious the diagnostic is.</param>
/// <param name="Code">The code the producer gave the diagnostic, or <see langword="null"/> for none.</param>
/// <param name="Source">The tool that produced the diagnostic, or <see langword="null"/> for none.</param>
/// <param name="Message">What is wrong.</param>
/// <param name="Offset">The zero-based offset of the first character the diagnostic covers, in the text as it is now.</param>
/// <param name="Length">The number of UTF-16 code units it covers; 0 marks a position.</param>
/// <param name="Start">The position of <paramref name="Offset"/>.</param>
/// <param name="End">The position of the end of the range, which is exclusive.</param>
internal sealed record DiagnosticReading(
	DiagnosticSeverity Severity,
	string? Code,
	string? Source,
	string Message,
	int Offset,
	int Length,
	SamplePosition Start,
	SamplePosition End
);
