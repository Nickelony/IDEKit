using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class WorkspaceSymbolResponseParserTests
{
	private const long Generation = 7;

	private static readonly object s_owner = new();

	private static string UriOf(string name) => FileUriConversion.FromPath(TestPaths.Script(name));

	private static object RangeOf(int line, int start, int end) =>
		new { start = new { line, character = start }, end = new { line, character = end } };

	// The wire reader of the response already drops a symbol without a name, a kind or a location, so the payloads are read one by one and handed to
	// the parser as they are, which is how the parser meets a response that a caller built.
	private static WorkspaceSymbolResponse ResponseOf(params object[] symbols) =>
		new([.. symbols.Select(static symbol => TestPayloads.Deserialize<WorkspaceSymbolPayload>(symbol))]);

	private static IReadOnlyList<WorkspaceSymbol> Parse(
		WorkspaceSymbolResponse? response,
		ILogger? logger = null,
		FileUriAuthorityPolicy authority = FileUriAuthorityPolicy.LocalOnly,
		int? maxLoggedTextCharacters = null
	)
	{
		return WorkspaceSymbolResponseParser.Parse(
			response,
			owner: s_owner,
			connectionGeneration: Generation,
			logger: logger ?? NullLogger.Instance,
			authority,
			maxLoggedTextCharacters
		);
	}

	[TestMethod]
	public void Parse_ASymbolWithTheDeprecatedTagOrTheDeprecatedFlag_IsDeprecated_AndOtherSymbolsAreNot()
	{
		IReadOnlyList<WorkspaceSymbol> symbols = Parse(
			ResponseOf(
				new
				{
					name = "tagged",
					kind = 12,
					tags = new[] { 1 },
					location = new { uri = UriOf("a.test"), range = RangeOf(0, 0, 1) },
				},

				new
				{
					name = "flagged",
					kind = 12,
					deprecated = true,
					location = new { uri = UriOf("a.test"), range = RangeOf(1, 0, 1) },
				},

				new
				{
					name = "plain",
					kind = 12,
					deprecated = false,
					location = new { uri = UriOf("a.test"), range = RangeOf(2, 0, 1) },
				},

				new
				{
					name = "unknown tag",
					kind = 12,
					tags = new[] { 9 },
					location = new { uri = UriOf("a.test"), range = RangeOf(3, 0, 1) },
				}
			)
		);

		Assert.AreSequenceEqual([true, true, false, false], [.. symbols.Select(symbol => symbol.IsDeprecated)]);
	}

	[TestMethod]
	public void Parse_WithoutAResponse_ReturnsAnEmptyList() => Assert.IsEmpty(Parse(null));

	[TestMethod]
	public void Parse_ForAnEmptyResponse_ReturnsAnEmptyList() => Assert.IsEmpty(Parse(ResponseOf()));

	[TestMethod]
	public void Parse_MapsTheNameKindContainerDocumentAndRangeOfASymbol()
	{
		WorkspaceSymbol symbol = Parse(
				ResponseOf(
					new
					{
						name = "spawn",
						kind = 12,
						containerName = "world",
						location = new { uri = UriOf("world.test"), range = RangeOf(4, 9, 14) },
					}
				)
			)
			.Single();

		Assert.AreEqual("spawn", symbol.Name);
		Assert.AreEqual(DocumentSymbolKind.Function, symbol.Kind);
		Assert.AreEqual("world", symbol.ContainerName);
		Assert.AreEqual(TestDocumentUris.Of(TestPaths.Script("world.test")).ToString(), symbol.Location.DocumentUri.ToString());
		Assert.AreEqual(new TextPositionRange(new TextPosition(4, 9), new TextPosition(4, 14)), symbol.Location.Range);
	}

	[TestMethod]
	public void Parse_KeepsTheOrderOfTheResponse()
	{
		IReadOnlyList<WorkspaceSymbol> symbols = Parse(
			ResponseOf(
				new
				{
					name = "third",
					kind = 13,
					location = new { uri = UriOf("a.test"), range = RangeOf(0, 0, 1) },
				},

				new
				{
					name = "first",
					kind = 13,
					location = new { uri = UriOf("b.test"), range = RangeOf(0, 0, 1) },
				},

				new
				{
					name = "second",
					kind = 13,
					location = new { uri = UriOf("c.test"), range = RangeOf(0, 0, 1) },
				}
			)
		);

		Assert.AreSequenceEqual(["third", "first", "second"], [.. symbols.Select(symbol => symbol.Name)]);
	}

	[TestMethod]
	public void Parse_DropsASymbolWithoutANameOrWithoutALocationAndKeepsTheOthers()
	{
		IReadOnlyList<WorkspaceSymbol> symbols = Parse(
			ResponseOf(
				new { kind = 12, location = new { uri = UriOf("a.test"), range = RangeOf(0, 0, 1) } },

				new
				{
					name = "   ",
					kind = 12,
					location = new { uri = UriOf("a.test"), range = RangeOf(0, 0, 1) },
				},

				new { name = "noLocation", kind = 12 },

				new
				{
					name = "kept",
					kind = 12,
					location = new { uri = UriOf("a.test"), range = RangeOf(0, 0, 1) },
				}
			)
		);

		Assert.AreEqual("kept", symbols.Single().Name);
	}

	[TestMethod]
	public void Parse_KeepsASymbolInADocumentThatIsNoFile()
	{
		WorkspaceSymbol symbol = Assert.ContainsSingle(
			Parse(
				ResponseOf(
					new
					{
						name = "metadata",
						kind = 5,
						location = new { uri = "csharp:/metadata/projects/x/List.cs", range = RangeOf(0, 0, 4) },
					}
				)
			)
		);

		Assert.AreEqual("csharp:/metadata/projects/x/List.cs", symbol.Location.DocumentUri.ToString());
		Assert.IsNull(symbol.Location.DocumentUri.LocalPath);
	}

	[TestMethod]
	public void Parse_DropsASymbolWhoseUriNamesNoDocumentAndLogsItAtDebug()
	{
		using var logger = new RecordingLogger();

		IReadOnlyList<WorkspaceSymbol> symbols = Parse(
			ResponseOf(
				new
				{
					name = "metadata",
					kind = 5,
					location = new { uri = "not a uri", range = RangeOf(0, 0, 4) },
				},

				new
				{
					name = "local",
					kind = 5,
					location = new { uri = UriOf("a.test"), range = RangeOf(0, 0, 4) },
				}
			),

			logger
		);

		Assert.AreEqual("local", symbols.Single().Name);

		RecordingLogger.LogEntry entry = logger.Entries.Single();

		Assert.AreEqual(LogLevel.Debug, entry.Level);
		Assert.Contains("metadata", entry.Message);
		Assert.Contains("not a uri", entry.Message);
	}

	[TestMethod]
	public void Parse_CutsTheServerTextOfADropLogAtTheLimit()
	{
		using var logger = new RecordingLogger();

		string longName = new('n', 40);

		Parse(
			ResponseOf(
				new
				{
					name = longName,
					kind = 5,
					location = new { uri = "not a uri", range = RangeOf(0, 0, 4) },
				}
			),

			logger,
			maxLoggedTextCharacters: 8
		);

		string message = logger.Entries.Single().Message;

		Assert.DoesNotContain(longName, message);
		Assert.Contains("[cut: 40 characters", message);
	}

	[TestMethod]
	public void Parse_ByDefault_DropsASymbolOnAnotherMachine()
	{
		IReadOnlyList<WorkspaceSymbol> symbols = Parse(
			ResponseOf(
				new
				{
					name = "remote",
					kind = 12,
					location = new { uri = "file://server/share/remote.test", range = RangeOf(1, 0, 3) },
				}
			)
		);

		Assert.IsEmpty(symbols);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void Parse_WithAllowRemote_OnWindows_KeepsASymbolOnAnotherMachineAsAUncPath()
	{
		IReadOnlyList<WorkspaceSymbol> symbols = Parse(
			ResponseOf(
				new
				{
					name = "remote",
					kind = 12,
					location = new { uri = "file://server/share/remote.test", range = RangeOf(1, 0, 3) },
				}
			),

			authority: FileUriAuthorityPolicy.AllowRemote
		);

		Assert.AreEqual(TestDocumentUris.Of(@"\\server\share\remote.test").ToString(), symbols.Single().Location.DocumentUri.ToString());
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(27)]
	[DataRow(99)]
	public void Parse_ForAKindTheProtocolDoesNotDefine_ReadsTheSymbolAsGeneric(int protocolKind)
	{
		WorkspaceSymbol symbol = Parse(
				ResponseOf(
					new
					{
						name = "future",
						kind = protocolKind,
						location = new { uri = UriOf("a.test") },
					}
				)
			)
			.Single();

		Assert.AreSame(DocumentSymbolKind.Generic, symbol.Kind);
	}

	[TestMethod]
	public void Parse_ForALocationWithoutARange_KeepsTheSymbolWithoutARange()
	{
		WorkspaceSymbol symbol = Parse(
				ResponseOf(
					new
					{
						name = "lazy",
						kind = 5,
						location = new { uri = UriOf("a.test") },
					}
				)
			)
			.Single();

		Assert.IsNull(symbol.Location.Range);
	}

	[TestMethod]
	public void Parse_ForAMalformedRange_KeepsTheSymbolWithoutARange()
	{
		WorkspaceSymbol symbol = Parse(
				ResponseOf(
					new
					{
						name = "odd",
						kind = 5,
						location = new { uri = UriOf("a.test"), range = RangeOf(-1, 0, 4) },
					}
				)
			)
			.Single();

		Assert.IsNull(symbol.Location.Range);
	}

	[TestMethod]
	public void Parse_ForABlankContainerName_ReportsNone()
	{
		WorkspaceSymbol symbol = Parse(
				ResponseOf(
					new
					{
						name = "Util",
						kind = 5,
						containerName = "  ",
						location = new { uri = UriOf("a.test"), range = RangeOf(0, 0, 4) },
					}
				)
			)
			.Single();

		Assert.IsNull(symbol.ContainerName);
	}

	[TestMethod]
	public void Parse_StampsEverySymbolWithAnOfferThatCarriesItsPayloadItsOwnerAndTheGeneration()
	{
		WorkspaceSymbolResponse response = ResponseOf(
			new
			{
				name = "first",
				kind = 5,
				location = new { uri = UriOf("a.test") },
				data = new { id = 1 },
			},

			new
			{
				name = "second",
				kind = 5,
				location = new { uri = UriOf("b.test") },
				data = new { id = 2 },
			}
		);

		IReadOnlyList<WorkspaceSymbol> symbols = Parse(response);

		Assert.HasCount(2, symbols);

		for (int i = 0; i < symbols.Count; i++)
		{
			var offer = (WorkspaceSymbolOffer)symbols[i].Data!;

			Assert.AreSame(response.Symbols[i], offer.Payload);
			Assert.AreSame(s_owner, offer.Owner);
			Assert.AreEqual(Generation, offer.ConnectionGeneration);
		}
	}

	[TestMethod]
	public void ParseResolved_ReadsTheRangeTheServerAddedAndInheritsTheOwnerAndGenerationOfTheOffer()
	{
		object owner = new();
		const long offerGeneration = 3;

		var offer = new WorkspaceSymbolOffer(new WorkspaceSymbolPayload { Name = "Util" }, owner, offerGeneration);

		WorkspaceSymbolPayload resolved = TestPayloads.Deserialize<WorkspaceSymbolPayload>(
			new
			{
				name = "Util",
				kind = 5,
				location = new { uri = UriOf("util.test"), range = RangeOf(7, 6, 10) },
			}
		);

		WorkspaceSymbol? symbol = WorkspaceSymbolResponseParser.ParseResolved(resolved, offer, NullLogger.Instance);

		Assert.IsNotNull(symbol);
		Assert.AreEqual(new TextPositionRange(new TextPosition(7, 6), new TextPosition(7, 10)), symbol.Location.Range);

		var stamped = (WorkspaceSymbolOffer)symbol.Data!;

		Assert.AreSame(resolved, stamped.Payload);
		Assert.AreSame(owner, stamped.Owner);
		Assert.AreEqual(offerGeneration, stamped.ConnectionGeneration);
	}

	[TestMethod]
	public void ParseResolved_ForAnAnswerThatIsNoUsableSymbol_ReturnsNull()
	{
		var offer = new WorkspaceSymbolOffer(new WorkspaceSymbolPayload { Name = "Util" }, s_owner, Generation);

		WorkspaceSymbolPayload withoutName = TestPayloads.Deserialize<WorkspaceSymbolPayload>(
			new { kind = 5, location = new { uri = UriOf("a.test") } }
		);

		WorkspaceSymbolPayload withoutLocation = TestPayloads.Deserialize<WorkspaceSymbolPayload>(new { name = "Util", kind = 5 });

		WorkspaceSymbolPayload remote = TestPayloads.Deserialize<WorkspaceSymbolPayload>(
			new
			{
				name = "Util",
				kind = 5,
				location = new { uri = "not a uri" },
			}
		);

		Assert.IsNull(WorkspaceSymbolResponseParser.ParseResolved(withoutName, offer, NullLogger.Instance));
		Assert.IsNull(WorkspaceSymbolResponseParser.ParseResolved(withoutLocation, offer, NullLogger.Instance));
		Assert.IsNull(WorkspaceSymbolResponseParser.ParseResolved(remote, offer, NullLogger.Instance));
	}
}
