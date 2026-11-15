using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class DiagnosticsUpdatedEventArgsTests
{
	[TestMethod]
	public void Constructor_NullElement_ThrowsArgumentException() =>
		Assert.ThrowsExactly<ArgumentException>(() => new DiagnosticsUpdatedEventArgs(TestDocumentUris.Of("a.lua"), [null!], version: null));

	[TestMethod]
	public void Constructor_StoresDocumentUriAndCopiesDiagnostics()
	{
		IReadOnlyList<Diagnostic> diagnostics =
		[
			new Diagnostic(severity: DiagnosticSeverity.Warning, message: "message", range: TextRange.FromBounds(0, 1)),
		];

		var eventArgs = new DiagnosticsUpdatedEventArgs(TestDocumentUris.Of("doc.lua"), diagnostics, version: null);

		Assert.AreEqual(TestDocumentUris.Of("doc.lua").ToString(), eventArgs.DocumentUri.ToString());

		// The payload owns a defensive copy, so it is a distinct instance with the same contents and stays valid
		// after the source collection is released.
		Assert.AreNotSame(diagnostics, eventArgs.Diagnostics);
		Assert.AreSequenceEqual([.. diagnostics], [.. eventArgs.Diagnostics]);
	}

	[TestMethod]
	public void Constructor_EmptyDiagnostics_AreAccepted()
	{
		var eventArgs = new DiagnosticsUpdatedEventArgs(TestDocumentUris.Of("doc.lua"), [], version: null);
		Assert.IsEmpty(eventArgs.Diagnostics);
	}

	[TestMethod]
	public void Constructor_WithoutAVersion_StatesNone() =>
		Assert.IsNull(new DiagnosticsUpdatedEventArgs(TestDocumentUris.Of("doc.lua"), [], version: null).Version);

	[TestMethod]
	public void Constructor_WithAVersion_CarriesIt() =>
		Assert.AreEqual(7L, new DiagnosticsUpdatedEventArgs(TestDocumentUris.Of("doc.lua"), [], version: 7).Version);

	[TestMethod]
	public void Constructor_NegativeVersion_Throws() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DiagnosticsUpdatedEventArgs(TestDocumentUris.Of("doc.lua"), [], version: -1));
}
