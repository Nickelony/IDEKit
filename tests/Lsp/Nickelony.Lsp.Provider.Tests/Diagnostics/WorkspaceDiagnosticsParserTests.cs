using System.Collections.ObjectModel;
using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class WorkspaceDiagnosticsParserTests
{
	private static DiagnosticPayload Payload(
		int startLine,
		int startCharacter,
		int endLine,
		int endCharacter,
		string? message = "problem",
		Protocol.DiagnosticSeverity? severity = Protocol.DiagnosticSeverity.Warning,
		string? source = null,
		JsonElement? code = null
	)
	{
		return new DiagnosticPayload(
			Range: new RangePayload(new PositionPayload(startLine, startCharacter), new PositionPayload(endLine, endCharacter)),
			severity,
			message,
			source,
			code
		);
	}

	private static ReadOnlyCollection<WorkspaceDiagnostic> Parse(params DiagnosticPayload[] payloads) =>
		WorkspaceDiagnosticsParser.Parse(payloads, DiagnosticMappingPolicy.Default);

	[TestMethod]
	public void Parse_WithNoPayloads_ReturnsAnEmptySet()
	{
		Assert.IsEmpty(WorkspaceDiagnosticsParser.Parse(null, DiagnosticMappingPolicy.Default));
		Assert.IsEmpty(Parse());
	}

	[TestMethod]
	public void Parse_KeepsThePositionsTheServerGaveAndMapsTheAttribution()
	{
		ReadOnlyCollection<WorkspaceDiagnostic> parsed = Parse(
			Payload(
				startLine: 3,
				startCharacter: 4,
				endLine: 3,
				endCharacter: 9,
				message: "  Undefined global `x`.  ",
				severity: Protocol.DiagnosticSeverity.Error,
				source: "Lua Diagnostics.",
				code: JsonSerializer.SerializeToElement("undefined-global")
			)
		);

		WorkspaceDiagnostic diagnostic = Assert.ContainsSingle(parsed);

		Assert.AreEqual(CodeKit.Text.Diagnostics.DiagnosticSeverity.Error, diagnostic.Severity);
		Assert.AreEqual("Undefined global `x`.", diagnostic.Message);
		Assert.AreEqual(new TextPositionRange(new TextPosition(3, 4), new TextPosition(3, 9)), diagnostic.Range);
		Assert.AreEqual("Lua Diagnostics.", diagnostic.Source);
		Assert.AreEqual("undefined-global", diagnostic.Code);
	}

	[TestMethod]
	public void Parse_ReadsANumericCodeAsItsJsonText()
	{
		WorkspaceDiagnostic diagnostic = Assert.ContainsSingle(
			Parse(Payload(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 1, code: JsonSerializer.SerializeToElement(1002)))
		);

		Assert.AreEqual("1002", diagnostic.Code);
	}

	[TestMethod]
	public void Parse_ReplacesABlankMessageWithTheFallbackOfThePolicy()
	{
		WorkspaceDiagnostic diagnostic = Assert.ContainsSingle(
			WorkspaceDiagnosticsParser.Parse(
				[Payload(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 1, message: "  ")],

				DiagnosticMappingPolicy.Default with
				{
					UnknownMessage = "Unknown test diagnostic.",
				}
			)
		);

		Assert.AreEqual("Unknown test diagnostic.", diagnostic.Message);
	}

	[TestMethod]
	public void Parse_ClampsNegativeCoordinatesAndCollapsesAReversedRangeToItsStart()
	{
		ReadOnlyCollection<WorkspaceDiagnostic> parsed = Parse(
			Payload(startLine: -2, startCharacter: -1, endLine: 4, endCharacter: -7),
			Payload(startLine: 5, startCharacter: 3, endLine: 2, endCharacter: 8)
		);

		Assert.AreEqual(new TextPositionRange(new TextPosition(0, 0), new TextPosition(4, 0)), parsed[0].Range);
		Assert.AreEqual(new TextPositionRange(new TextPosition(5, 3), new TextPosition(5, 3)), parsed[1].Range);
	}

	[TestMethod]
	public void Parse_LeavesOutADiagnosticWithoutARange()
	{
		var withoutRange = new DiagnosticPayload(
			Range: null,
			Severity: Protocol.DiagnosticSeverity.Error,
			Message: "no range",
			Source: null,
			Code: null
		);

		WorkspaceDiagnostic diagnostic = Assert.ContainsSingle(
			Parse(withoutRange, Payload(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 1, message: "kept"))
		);

		Assert.AreEqual("kept", diagnostic.Message);
	}

	[TestMethod]
	public void Parse_OrdersByStartThenErrorsFirstThenTheOrderTheServerPublished()
	{
		ReadOnlyCollection<WorkspaceDiagnostic> parsed = Parse(
			Payload(startLine: 2, startCharacter: 0, endLine: 2, endCharacter: 1, message: "late"),

			Payload(
				startLine: 1,
				startCharacter: 5,
				endLine: 1,
				endCharacter: 6,
				message: "warning second",
				severity: Protocol.DiagnosticSeverity.Warning
			),

			Payload(startLine: 1, startCharacter: 5, endLine: 1, endCharacter: 6, message: "error", severity: Protocol.DiagnosticSeverity.Error),

			Payload(
				startLine: 1,
				startCharacter: 5,
				endLine: 1,
				endCharacter: 6,
				message: "warning third",
				severity: Protocol.DiagnosticSeverity.Warning
			),

			Payload(startLine: 1, startCharacter: 0, endLine: 1, endCharacter: 1, message: "early")
		);

		Assert.AreSequenceEqual(["early", "error", "warning second", "warning third", "late"], parsed.Select(diagnostic => diagnostic.Message));
	}
}
