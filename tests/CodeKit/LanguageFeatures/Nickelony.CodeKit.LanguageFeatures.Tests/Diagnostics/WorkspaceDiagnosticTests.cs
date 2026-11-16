using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Testing;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class WorkspaceDiagnosticTests
{
	private static readonly TextPositionRange s_range = new(new TextPosition(1, 2), new TextPosition(1, 5));

	[TestMethod]
	public void Constructor_KeepsTheValuesItWasGiven()
	{
		var diagnostic = new WorkspaceDiagnostic(DiagnosticSeverity.Warning, "message", s_range);

		Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
		Assert.AreEqual("message", diagnostic.Message);
		Assert.AreEqual(s_range, diagnostic.Range);
		Assert.IsNull(diagnostic.Source);
		Assert.IsNull(diagnostic.Code);
	}

	[TestMethod]
	public void Constructor_RejectsABlankMessage()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new WorkspaceDiagnostic(DiagnosticSeverity.Error, null!, s_range));
		Assert.ThrowsExactly<ArgumentException>(() => new WorkspaceDiagnostic(DiagnosticSeverity.Error, "  ", s_range));
	}

	[TestMethod]
	public void SourceAndCode_TreatABlankAssignmentAsAbsent()
	{
		var diagnostic = new WorkspaceDiagnostic(DiagnosticSeverity.Error, "message", s_range) { Source = " ", Code = "" };

		Assert.IsNull(diagnostic.Source);
		Assert.IsNull(diagnostic.Code);
	}

	[TestMethod]
	public void Equality_ComparesEveryMember()
	{
		var diagnostic = new WorkspaceDiagnostic(DiagnosticSeverity.Error, "message", s_range) { Source = "lua", Code = "undefined-global" };

		Assert.AreEqual(
			diagnostic,
			new WorkspaceDiagnostic(DiagnosticSeverity.Error, "message", s_range) { Source = "lua", Code = "undefined-global" }
		);

		Assert.AreNotEqual(diagnostic, new WorkspaceDiagnostic(DiagnosticSeverity.Error, "message", s_range) { Source = "lua" });

		Assert.AreNotEqual(
			diagnostic,
			new WorkspaceDiagnostic(DiagnosticSeverity.Hint, "message", s_range) { Source = "lua", Code = "undefined-global" }
		);
	}

	[TestMethod]
	public void EventArgs_StoreTheDocumentAndCopyTheDiagnostics()
	{
		IReadOnlyList<WorkspaceDiagnostic> diagnostics = [new(DiagnosticSeverity.Warning, "message", s_range)];

		var eventArgs = new WorkspaceDiagnosticsUpdatedEventArgs(TestDocumentUris.Of("doc.lua"), diagnostics);

		Assert.AreEqual(TestDocumentUris.Of("doc.lua").ToString(), eventArgs.DocumentUri.ToString());
		Assert.AreNotSame(diagnostics, eventArgs.Diagnostics);
		Assert.AreSequenceEqual(diagnostics, eventArgs.Diagnostics);
	}

	[TestMethod]
	public void EventArgs_RejectANullArgumentAndANullElement()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new WorkspaceDiagnosticsUpdatedEventArgs(null!, []));
		Assert.ThrowsExactly<ArgumentNullException>(() => new WorkspaceDiagnosticsUpdatedEventArgs(TestDocumentUris.Of("a.lua"), null!));
		Assert.ThrowsExactly<ArgumentException>(() => new WorkspaceDiagnosticsUpdatedEventArgs(TestDocumentUris.Of("a.lua"), [null!]));
	}

	[TestMethod]
	public void EventArgs_AcceptAnEmptyList() =>
		Assert.IsEmpty(new WorkspaceDiagnosticsUpdatedEventArgs(TestDocumentUris.Of("a.lua"), []).Diagnostics);
}
