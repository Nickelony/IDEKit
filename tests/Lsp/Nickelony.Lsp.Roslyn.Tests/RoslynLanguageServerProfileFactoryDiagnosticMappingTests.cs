using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using DiagnosticTags = Nickelony.CodeKit.Text.Diagnostics.DiagnosticTags;

namespace Nickelony.Lsp.Roslyn.Tests;

/// <summary>
/// Pins the diagnostic mapping rules of the profile that the Roslyn factory creates by pulling diagnostics through it.
/// </summary>
[TestClass]
public sealed class RoslynLanguageServerProfileFactoryDiagnosticMappingTests
{
	private const string DocumentDiagnosticMethod = "textDocument/diagnostic";

	private static readonly string s_workspaceRoot = Path.Combine(Path.GetTempPath(), "ls-roslyn-mapping-tests-" + Guid.NewGuid().ToString("N"));

	[TestMethod]
	public async Task BlankMessage_IsShownAsTheFallbackMessage()
	{
		IReadOnlyList<Diagnostic> diagnostics = await MapAsync(
				content: "Module M",
				range: new RangePayload(new PositionPayload(0, 0), new PositionPayload(0, 6)),
				message: "   "
			)
			.ConfigureAwait(false);

		Assert.HasCount(1, diagnostics);
		Assert.AreEqual("Unknown diagnostic.", diagnostics[0].Message);
	}

	[TestMethod]
	[DataRow('.')]
	[DataRow('_')]
	[DataRow('a')]
	[DataRow('7')]
	public async Task WordRule_AcceptsNameCharactersAndTheDot(char character)
	{
		// The rule extends the identifier rule with '.', so a dotted member access resolves as one selectable run in the range anchor.
		Diagnostic diagnostic = await DiagnosticMappingTestHelpers.MapAnchoredAtTheLastLetterAsync(MapAsync, character).ConfigureAwait(false);

		Assert.AreEqual(0, diagnostic.Range.Offset);
		Assert.AreEqual(3, diagnostic.Range.EndOffset);
	}

	[TestMethod]
	[DataRow(' ')]
	[DataRow('\t')]
	[DataRow(':')]
	[DataRow('\'')]
	[DataRow('"')]
	[DataRow('(')]
	[DataRow('-')]
	public async Task WordRule_RejectsOtherCharacters(char character)
	{
		Diagnostic diagnostic = await DiagnosticMappingTestHelpers.MapAnchoredAtTheLastLetterAsync(MapAsync, character).ConfigureAwait(false);

		Assert.AreEqual(2, diagnostic.Range.Offset);
		Assert.AreEqual(3, diagnostic.Range.EndOffset);
	}

	[TestMethod]
	[DataRow("CS0612")]
	[DataRow("CS0618")]
	[DataRow("CS0619")]
	public async Task ACompilerCodeForAnObsoleteMember_IsTaggedAsDeprecated(string code)
	{
		IReadOnlyList<Diagnostic> diagnostics = await MapAsync(
				content: "Module M",
				range: new RangePayload(new PositionPayload(0, 0), new PositionPayload(0, 6)),
				message: "obsolete",
				code: JsonSerializer.SerializeToElement(code)
			)
			.ConfigureAwait(false);

		Assert.AreEqual(DiagnosticTags.Deprecated, Assert.ContainsSingle(diagnostics).Tags);
	}

	[TestMethod]
	public async Task ATaggedDiagnosticOfAnotherCode_KeepsItsTagsAndGainsNone()
	{
		IReadOnlyList<Diagnostic> diagnostics = await MapAsync(
				content: "Module M",
				range: new RangePayload(new PositionPayload(0, 0), new PositionPayload(0, 6)),
				message: "unused",
				code: JsonSerializer.SerializeToElement("CS8019"),
				tags: [DiagnosticTag.Unnecessary]
			)
			.ConfigureAwait(false);

		Assert.AreEqual(DiagnosticTags.Unnecessary, Assert.ContainsSingle(diagnostics).Tags);
	}

	private static Task<IReadOnlyList<Diagnostic>> MapAsync(string content, RangePayload range, string message) =>
		MapAsync(content, range, message, code: null, tags: null);

	private static async Task<IReadOnlyList<Diagnostic>> MapAsync(
		string content,
		RangePayload range,
		string message,
		JsonElement? code = null,
		IReadOnlyList<DiagnosticTag>? tags = null
	)
	{
		string filePath = Path.Combine(s_workspaceRoot, "Scripts", "Module.vb");

		using var client = new FakeLanguageServerClient { ConnectionGeneration = 1, SupportsPullDiagnostics = true };
		using var provider = LanguageServerFeatureProvider.Create(TestRoslynLanguages.TestProfile, [s_workspaceRoot], client);

		client.SendRequestHandler = (method, _, _) =>
			Task.FromResult<object?>(
				string.Equals(method, DocumentDiagnosticMethod, StringComparison.Ordinal)
					? new DocumentDiagnosticReportPayload(
						DocumentDiagnosticReportPayload.FullKind,
						"r1",
						[new DiagnosticPayload(range, Severity: DiagnosticSeverity.Warning, message, Source: null, code, tags)]
					)
					: null
			);

		provider.OpenDocument(TestDocumentUris.Of(filePath), content);

		// The pulled report flows through the same mapping as a pushed one.
		Assert.IsTrue(
			await TestPolling
				.ForConditionAsync(() => provider.GetDiagnostics(TestDocumentUris.Of(filePath)).Diagnostics.Count == 1, TestPolling.DefaultTimeout)
				.ConfigureAwait(false)
		);

		return provider.GetDiagnostics(TestDocumentUris.Of(filePath)).Diagnostics;
	}
}
