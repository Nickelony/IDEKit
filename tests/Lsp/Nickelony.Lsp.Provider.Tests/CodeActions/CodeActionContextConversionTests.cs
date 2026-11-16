using Nickelony.CodeKit.LanguageFeatures.Diagnostics;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class CodeActionContextConversionTests
{
	private const string Text = "local a = 1\nlocal b = 2";

	private static DiagnosticEntry Entry(TextRange range, string message, Protocol.RangePayload staleRange, string? code = null)
	{
		var diagnostic = new Diagnostic(DiagnosticSeverity.Warning, message, range);

		var payload = new Protocol.DiagnosticPayload(
			Range: staleRange,
			Severity: Protocol.DiagnosticSeverity.Warning,
			message,
			Source: "test",
			Code: code is null ? null : System.Text.Json.JsonSerializer.SerializeToElement(code)
		);

		return new DiagnosticEntry(diagnostic, payload);
	}

	[TestMethod]
	public void ToProtocol_WithoutCachedDiagnostics_ReturnsAnEmptyContext()
	{
		var request = new CodeActionRequest(TestDocumentUris.Of("doc"), Text, new TextRange(0, 5));

		Protocol.CodeActionContextPayload context = CodeActionContextConversion.ToProtocol(
			request,
			lineMap: TextLineMap.Build(Text),
			diagnostics: [],
			sourceContent: Text
		);

		Assert.IsEmpty(context.Diagnostics);
	}

	[TestMethod]
	public void ToProtocol_ForCachedDiagnosticsOfOtherText_ReturnsAnEmptyContext()
	{
		var request = new CodeActionRequest(TestDocumentUris.Of("doc"), Text, new TextRange(0, 5));
		DiagnosticEntry entry = Entry(new TextRange(0, 5), "warn", new Protocol.RangePayload(new(0, 0), new(0, 5)));

		Protocol.CodeActionContextPayload context = CodeActionContextConversion.ToProtocol(
			request,
			lineMap: TextLineMap.Build(Text),
			diagnostics: [entry],
			sourceContent: "other text"
		);

		Assert.IsEmpty(context.Diagnostics);
	}

	[TestMethod]
	public void ToProtocol_KeepsOnlyTheDiagnosticsThatIntersectTheRequestedRange()
	{
		var request = new CodeActionRequest(TestDocumentUris.Of("doc"), Text, new TextRange(0, 5));

		DiagnosticEntry inRange = Entry(new TextRange(2, 2), "inside", new Protocol.RangePayload(new(9, 9), new(9, 9)));
		DiagnosticEntry outOfRange = Entry(new TextRange(14, 3), "outside", new Protocol.RangePayload(new(1, 2), new(1, 5)));

		Protocol.CodeActionContextPayload context = CodeActionContextConversion.ToProtocol(
			request,
			lineMap: TextLineMap.Build(Text),
			diagnostics: [inRange, outOfRange],
			sourceContent: Text
		);

		Assert.HasCount(1, context.Diagnostics);
		Assert.AreEqual("inside", context.Diagnostics[0].Message);
	}

	[TestMethod]
	public void ToProtocol_CarriesTheKindFilterOfTheRequest()
	{
		var plain = new CodeActionRequest(TestDocumentUris.Of("doc"), Text, new TextRange(0, 5));

		CodeActionRequest filtered = plain with { Only = ["quickfix", "refactor"] };
		DiagnosticEntry entry = Entry(new TextRange(2, 2), "inside", new Protocol.RangePayload(new(9, 9), new(9, 9)));

		Assert.IsNull(
			CodeActionContextConversion.ToProtocol(request: plain, lineMap: TextLineMap.Build(Text), diagnostics: [], sourceContent: Text).Only
		);

		Assert.AreSequenceEqual(
			["quickfix", "refactor"],
			CodeActionContextConversion.ToProtocol(request: filtered, lineMap: TextLineMap.Build(Text), diagnostics: [], sourceContent: Text).Only
		);

		Assert.AreSequenceEqual(
			["quickfix", "refactor"],

			CodeActionContextConversion
				.ToProtocol(request: filtered, lineMap: TextLineMap.Build(Text), diagnostics: [entry], sourceContent: Text)
				.Only
		);

		Assert.AreSequenceEqual(
			["quickfix", "refactor"],

			CodeActionContextConversion
				.ToProtocol(request: filtered, lineMap: TextLineMap.Build(Text), diagnostics: [entry], sourceContent: "other text")
				.Only
		);
	}

	[TestMethod]
	[DataRow(null, null)]
	[DataRow(CodeActionTriggerKind.Invoked, Protocol.CodeActionTriggerKind.Invoked)]
	[DataRow(CodeActionTriggerKind.Automatic, Protocol.CodeActionTriggerKind.Automatic)]
	public void ToProtocol_CarriesTheTriggerKindOfTheRequestOnEveryPath(CodeActionTriggerKind? kind, Protocol.CodeActionTriggerKind? expected)
	{
		var plain = new CodeActionRequest(TestDocumentUris.Of("doc"), Text, new TextRange(0, 5)) { TriggerKind = kind };

		CodeActionRequest named = plain with { Diagnostics = [] };
		DiagnosticEntry entry = Entry(new TextRange(2, 2), "inside", new Protocol.RangePayload(new(9, 9), new(9, 9)));

		var lineMap = TextLineMap.Build(Text);

		Assert.AreEqual(expected, CodeActionContextConversion.ToProtocol(request: plain, lineMap, diagnostics: [], sourceContent: Text).TriggerKind);

		Assert.AreEqual(
			expected,
			CodeActionContextConversion.ToProtocol(request: plain, lineMap, diagnostics: [entry], sourceContent: "other text").TriggerKind
		);

		Assert.AreEqual(
			expected,
			CodeActionContextConversion.ToProtocol(request: plain, lineMap, diagnostics: [entry], sourceContent: Text).TriggerKind
		);

		Assert.AreEqual(
			expected,
			CodeActionContextConversion.ToProtocol(request: named, lineMap, diagnostics: [entry], sourceContent: Text).TriggerKind
		);
	}

	[TestMethod]
	public void ToProtocol_WithDiagnosticsNamedByTheRequest_SendsThemInsteadOfTheCache()
	{
		var named = new Diagnostic(DiagnosticSeverity.Error, "host says", new TextRange(1, 3)) { Source = "host", Code = "H1" };
		var request = new CodeActionRequest(TestDocumentUris.Of("doc"), Text, new TextRange(0, 5)) { Diagnostics = [named] };

		DiagnosticEntry cached = Entry(new TextRange(2, 2), "cached", new Protocol.RangePayload(new(9, 9), new(9, 9)));

		Protocol.CodeActionContextPayload context = CodeActionContextConversion.ToProtocol(
			request,
			lineMap: TextLineMap.Build(Text),
			diagnostics: [cached],
			sourceContent: Text
		);

		Assert.HasCount(1, context.Diagnostics);

		Protocol.DiagnosticPayload sent = context.Diagnostics[0];

		Assert.AreEqual("host says", sent.Message);
		Assert.AreEqual(Protocol.DiagnosticSeverity.Error, sent.Severity);
		Assert.AreEqual("host", sent.Source);
		Assert.AreEqual("H1", sent.Code?.GetString());
		Assert.AreEqual(new Protocol.RangePayload(new(0, 1), new(0, 4)), sent.Range);
	}

	[TestMethod]
	public void ToProtocol_WithAnEmptyDiagnosticListNamedByTheRequest_SendsNoneEvenWhenTheCacheHasSome()
	{
		var request = new CodeActionRequest(TestDocumentUris.Of("doc"), Text, new TextRange(0, 5)) { Diagnostics = [] };
		DiagnosticEntry cached = Entry(new TextRange(2, 2), "cached", new Protocol.RangePayload(new(9, 9), new(9, 9)));

		Assert.IsEmpty(
			CodeActionContextConversion.ToProtocol(request, lineMap: TextLineMap.Build(Text), diagnostics: [cached], sourceContent: Text).Diagnostics
		);
	}

	[TestMethod]
	public void ToProtocol_WithANamedDiagnosticTheCacheHolds_EchoesTheServersOwnPayload()
	{
		DiagnosticEntry cached = Entry(
			range: new TextRange(2, 2),
			message: "inside",
			staleRange: new Protocol.RangePayload(new(9, 9), new(9, 9)),
			code: "W100"
		);

		var request = new CodeActionRequest(TestDocumentUris.Of("doc"), Text, new TextRange(0, 5)) { Diagnostics = [cached.Diagnostic] };

		Protocol.DiagnosticPayload sent = CodeActionContextConversion
			.ToProtocol(request, lineMap: TextLineMap.Build(Text), diagnostics: [cached], sourceContent: Text)
			.Diagnostics[0];

		Assert.AreEqual(new Protocol.RangePayload(new(0, 2), new(0, 4)), sent.Range);
		Assert.AreEqual("test", sent.Source);
		Assert.AreEqual("W100", sent.Code?.GetString());
	}

	[TestMethod]
	public void ToProtocol_WithANamedDiagnosticTheCacheHoldsForOtherText_BuildsItFromItsOwnFields()
	{
		DiagnosticEntry cached = Entry(
			range: new TextRange(2, 2),
			message: "inside",
			staleRange: new Protocol.RangePayload(new(9, 9), new(9, 9)),
			code: "W100"
		);

		var request = new CodeActionRequest(TestDocumentUris.Of("doc"), Text, new TextRange(0, 5)) { Diagnostics = [cached.Diagnostic] };

		Protocol.DiagnosticPayload sent = CodeActionContextConversion
			.ToProtocol(request, lineMap: TextLineMap.Build(Text), diagnostics: [cached], sourceContent: "other text")
			.Diagnostics[0];

		Assert.AreEqual(new Protocol.RangePayload(new(0, 2), new(0, 4)), sent.Range);
		Assert.AreEqual("inside", sent.Message);
		Assert.IsNull(sent.Code);
	}

	[TestMethod]
	public void ToProtocol_WithANamedDiagnosticOfNoSeverity_OmitsTheSeverity()
	{
		var named = new Diagnostic(DiagnosticSeverity.None, "plain", new TextRange(0, 1));
		var request = new CodeActionRequest(TestDocumentUris.Of("doc"), Text, new TextRange(0, 5)) { Diagnostics = [named] };

		Assert.IsNull(
			CodeActionContextConversion
				.ToProtocol(request, lineMap: TextLineMap.Build(Text), diagnostics: [], sourceContent: Text)
				.Diagnostics[0]
				.Severity
		);
	}

	[TestMethod]
	public void ToProtocol_RemapsOnlyTheRangeAndEchoesTheServersOwnPayload()
	{
		var request = new CodeActionRequest(TestDocumentUris.Of("doc"), Text, new TextRange(0, 5));

		DiagnosticEntry entry = Entry(
			range: new TextRange(2, 2),
			message: "inside",
			staleRange: new Protocol.RangePayload(new(9, 9), new(9, 9)),
			code: "W100"
		);

		Protocol.DiagnosticPayload echoed = CodeActionContextConversion
			.ToProtocol(request, lineMap: TextLineMap.Build(Text), diagnostics: [entry], sourceContent: Text)
			.Diagnostics[0];

		Assert.AreEqual(new Protocol.RangePayload(new(0, 2), new(0, 4)), echoed.Range);
		Assert.AreEqual("test", echoed.Source);
		Assert.AreEqual("W100", echoed.Code?.GetString());
	}
}
