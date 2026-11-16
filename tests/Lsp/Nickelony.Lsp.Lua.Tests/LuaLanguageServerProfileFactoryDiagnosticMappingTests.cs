using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Lua.Tests;

/// <summary>
/// Pins the diagnostic mapping rules of the profile that the Lua factory creates by publishing LuaLS diagnostics
/// through it.
/// </summary>
[TestClass]
public sealed class LuaLanguageServerProfileFactoryDiagnosticMappingTests
{
	[TestMethod]
	public async Task BlankMessage_IsShownAsTheLuaFallbackMessage()
	{
		IReadOnlyList<Diagnostic> diagnostics = await MapAsync(
				content: "local value = 1",
				range: new RangePayload(new PositionPayload(0, 0), new PositionPayload(0, 5)),
				message: "   "
			)
			.ConfigureAwait(false);

		Assert.HasCount(1, diagnostics);
		Assert.AreEqual("Unknown Lua diagnostic.", diagnostics[0].Message);
	}

	[TestMethod]
	[DataRow('.')]
	[DataRow(':')]
	[DataRow('\'')]
	[DataRow('"')]
	[DataRow('_')]
	[DataRow('a')]
	[DataRow('7')]
	public async Task WordRule_AcceptsLuaNameCharacters(char character)
	{
		// The rule extends the identifier rule with '.', ':', '\'', and '"', so member accesses and quoted
		// names resolve as one selectable run in the range anchor.
		Diagnostic diagnostic = await DiagnosticMappingTestHelpers.MapAnchoredAtTheLastLetterAsync(MapAsync, character).ConfigureAwait(false);

		Assert.AreEqual(0, diagnostic.Range.Offset);
		Assert.AreEqual(3, diagnostic.Range.EndOffset);
	}

	[TestMethod]
	[DataRow(' ')]
	[DataRow('\t')]
	[DataRow('(')]
	[DataRow('-')]
	public async Task WordRule_RejectsNonNameCharacters(char character)
	{
		Diagnostic diagnostic = await DiagnosticMappingTestHelpers.MapAnchoredAtTheLastLetterAsync(MapAsync, character).ConfigureAwait(false);

		Assert.AreEqual(2, diagnostic.Range.Offset);
		Assert.AreEqual(3, diagnostic.Range.EndOffset);
	}

	private static async Task<IReadOnlyList<Diagnostic>> MapAsync(string content, RangePayload range, string message)
	{
		string filePath = TestPaths.Script("mapping.lua");

		using var client = new FakeStatefulLanguageServerClient();
		using var provider = LanguageServerFeatureProvider.Create(LuaLanguageServerProfileFactory.Create(), [TestPaths.Root], client);

		provider.OpenDocument(TestDocumentUris.Of(filePath), content);

		// The provider tracks the document at version 1, so the published diagnostics map against its content.
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 1, TestPolling.DefaultTimeout).ConfigureAwait(false));

		client.PublishDiagnostics(
			new PublishDiagnosticsParams(
				new Uri(filePath).AbsoluteUri,
				Version: 1,
				Diagnostics: [new DiagnosticPayload(range, Severity: Protocol.DiagnosticSeverity.Warning, message, Source: null, Code: null)]
			)
		);

		return provider.GetDiagnostics(TestDocumentUris.Of(filePath)).Diagnostics;
	}
}
