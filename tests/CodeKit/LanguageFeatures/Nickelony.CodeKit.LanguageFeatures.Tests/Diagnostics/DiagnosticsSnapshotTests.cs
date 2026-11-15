using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class DiagnosticsSnapshotTests
{
	[TestMethod]
	public void Constructor_KeepsTheDiagnosticsAndTheVersion()
	{
		var diagnostic = new Diagnostic(severity: DiagnosticSeverity.Warning, message: "message", range: TextRange.FromBounds(0, 1));
		var snapshot = new DiagnosticsSnapshot([diagnostic], version: 3);

		Assert.AreSame(diagnostic, Assert.ContainsSingle(snapshot.Diagnostics));
		Assert.AreEqual(3L, snapshot.Version);
	}

	[TestMethod]
	public void Constructor_WithoutAVersion_StatesNone() => Assert.IsNull(new DiagnosticsSnapshot([], version: null).Version);

	[TestMethod]
	public void Constructor_NullDiagnostics_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new DiagnosticsSnapshot(null!, version: 1));

	[TestMethod]
	public void Constructor_NegativeVersion_Throws() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DiagnosticsSnapshot([], version: -1));

	[TestMethod]
	public void Empty_HoldsNoDiagnosticsAndNoVersion()
	{
		Assert.IsEmpty(DiagnosticsSnapshot.Empty.Diagnostics);
		Assert.IsNull(DiagnosticsSnapshot.Empty.Version);
	}

	[TestMethod]
	public void GetDiagnosticsSnapshot_OfASourceThatDoesNotOverrideIt_ReadsTheDiagnosticsAndStatesNoVersion()
	{
		var diagnostic = new Diagnostic(severity: DiagnosticSeverity.Error, message: "broken", range: TextRange.FromBounds(2, 4));
		IDiagnosticsSource source = new PlainSource([diagnostic]);

		DiagnosticsSnapshot snapshot = source.GetDiagnosticsSnapshot(TestDocumentUris.Of("doc.lua"));

		Assert.AreSame(diagnostic, Assert.ContainsSingle(snapshot.Diagnostics));
		Assert.IsNull(snapshot.Version);
	}

	private sealed class PlainSource(IReadOnlyList<Diagnostic> diagnostics) : IDiagnosticsSource
	{
		public event EventHandler<DiagnosticsUpdatedEventArgs>? DiagnosticsUpdated
		{
			add { }
			remove { }
		}

		public IReadOnlyList<Diagnostic> GetDiagnostics(DocumentUri documentUri) => diagnostics;
	}
}
