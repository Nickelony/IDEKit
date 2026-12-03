using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

/// <summary>
/// Pins the editor-neutral <see cref="DiagnosticSpanConversion"/> that every editor binding composes
/// into its diagnostic renderer.
/// </summary>
[TestClass]
public sealed class DiagnosticSpanConversionTests
{
	[TestMethod]
	public void ToSpans_MapsOffsetsAndSeverityInOrder()
	{
		var diagnostics = new List<Diagnostic>
		{
			new(severity: DiagnosticSeverity.Error, message: "first", range: TextRange.FromBounds(1, 5)),
			new(severity: DiagnosticSeverity.Hint, message: "second", range: TextRange.FromBounds(7, 7)),
		};

		IReadOnlyList<DiagnosticSpan> spans = DiagnosticSpanConversion.ToSpans(diagnostics);

		Assert.HasCount(2, spans);
		Assert.AreEqual(1, spans[0].Range.Offset);
		Assert.AreEqual(5, spans[0].Range.EndOffset);
		Assert.AreEqual(DiagnosticSeverity.Error, spans[0].Severity);
		Assert.AreEqual(7, spans[1].Range.Offset);
		Assert.AreEqual(7, spans[1].Range.EndOffset);
		Assert.AreEqual(DiagnosticSeverity.Hint, spans[1].Severity);
	}

	[TestMethod]
	public void ToSpans_NullDiagnostics_ThrowsArgumentNullException() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => DiagnosticSpanConversion.ToSpans(null!));

	[TestMethod]
	public void ToSpans_NullEntry_ThrowsArgumentException()
	{
		// A null entry is a caller error: the host finds out where it projects, not inside a render pass.
		IReadOnlyList<Diagnostic> diagnostics =
		[
			new Diagnostic(severity: DiagnosticSeverity.Error, message: "first", range: TextRange.FromBounds(1, 2)),
			null!,
		];

		Assert.ThrowsExactly<ArgumentException>(() => DiagnosticSpanConversion.ToSpans(diagnostics));
	}
}
