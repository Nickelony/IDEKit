using System.Text.Json;
using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;
using static Nickelony.Lsp.Provider.Tests.PayloadTestHelpers;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers the command of a completion item: a command that the server executes becomes the item's command,
/// and a command that only the client can run becomes the edit that the profile builds from it, in the answer
/// to the request and in the resolved item.
/// </summary>
[TestClass]
public sealed class CompletionCommandTests
{
	private const long Generation = 5;

	private const string ServerCommand = "server.afterInsert";
	private const string ClientCommand = "client.completeWhole";

	// The word under the caret is "ov" at offsets 7 to 9, and the client edit replaces the whole line "    ov", from offset 3, with a method.
	private const string RequestedText = "x\r\n    ov";
	private const string Written = "public void M()\r\n    {\r\n    }";

	private static readonly string s_filePath = TestPaths.Script("command.test");
	private static readonly DocumentUri s_document = DocumentUri.FromLocalPath(s_filePath);

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public void Parse_CommandThatTheServerExecutes_BecomesTheCommandOfTheItem()
	{
		using SynchronizerTestHost host = CreateHost(client => client.ExecuteCommandNames = [ServerCommand]);

		CompletionItem item = ParseOne(host, ItemWithCommand(ServerCommand, "first", 2), factory: null);

		Assert.IsNotNull(item.Command);
		Assert.AreEqual(ServerCommand, item.Command.Name);
		Assert.AreEqual("After insert", item.Command.Title);
		Assert.HasCount(2, item.Command.Arguments);
		Assert.AreEqual("first", ((JsonElement)item.Command.Arguments[0]!).GetString());
		Assert.AreEqual(2, ((JsonElement)item.Command.Arguments[1]!).GetInt32());
	}

	[TestMethod]
	public void Parse_CommandThatTheServerExecutes_NeverGoesToTheProfile()
	{
		using SynchronizerTestHost host = CreateHost(client => client.ExecuteCommandNames = [ServerCommand]);

		int asked = 0;

		CompletionItem item = ParseOne(
			host,
			ItemWithCommand(ServerCommand),

			factory: _ =>
			{
				asked++;
				return null;
			}
		);

		Assert.IsNotNull(item.Command);
		Assert.AreEqual(0, asked);
	}

	[TestMethod]
	public void Parse_CommandThatOnlyTheClientCanRunAndNoProfileEdit_DropsTheCommandAndKeepsTheEdit()
	{
		using var logger = new RecordingLogger();
		using SynchronizerTestHost host = CreateHost(logger: logger);

		CompletionItem item = ParseOne(host, ItemWithCommand(ClientCommand), factory: null);

		Assert.IsNull(item.Command);
		Assert.AreEqual(new CompletionTextEdit(new TextRange(7, 2), newText: "ov"), item.TextEdit);
		Assert.IsEmpty(logger.Entries.Where(entry => entry.Level >= LogLevel.Warning));
	}

	[TestMethod]
	public void Parse_CommandThatTheProfileTurnsIntoAnEdit_CommitsTheEditInPlaceOfTheItemsOwn()
	{
		using SynchronizerTestHost host = CreateHost();

		CompletionItem item = ParseOne(host, ItemWithCommand(ClientCommand), factory: Whole(caret: 3 + 22));

		Assert.IsNull(item.Command);

		// The edit starts at the line start, offset 3, and the caret of the server counts from the start of the document: 22 characters into the text.
		Assert.AreEqual(new CompletionTextEdit(new TextRange(3, 6), newText: Written) { CaretOffsetInNewText = 22 }, item.TextEdit);
		Assert.AreEqual(CompletionInsertTextMode.AsIs, item.InsertTextMode);
		Assert.AreEqual(CompletionInsertTextFormat.PlainText, item.InsertTextFormat);
	}

	[TestMethod]
	[DataRow(1, DisplayName = "Before the edit")]
	[DataRow(500, DisplayName = "Past the text")]
	public void Parse_CaretOutsideTheText_LeavesTheCaretAfterTheEdit(int caret)
	{
		using SynchronizerTestHost host = CreateHost();

		CompletionItem item = ParseOne(host, ItemWithCommand(ClientCommand), factory: Whole(caret));

		Assert.IsNotNull(item.TextEdit);
		Assert.IsNull(item.TextEdit.Value.CaretOffsetInNewText);
	}

	[TestMethod]
	public void Parse_SnippetEdit_IsASnippetWithoutACaretOffset()
	{
		using SynchronizerTestHost host = CreateHost();

		CompletionItem item = ParseOne(host, ItemWithCommand(ClientCommand), factory: Whole(caret: 10, isSnippet: true));

		Assert.AreEqual(CompletionInsertTextFormat.Snippet, item.InsertTextFormat);
		Assert.IsNotNull(item.TextEdit);
		Assert.IsNull(item.TextEdit.Value.CaretOffsetInNewText);
	}

	[TestMethod]
	public void Parse_ProfileThatReturnsNothing_KeepsTheItemsOwnEdit()
	{
		using SynchronizerTestHost host = CreateHost();

		CompletionItem item = ParseOne(host, ItemWithCommand(ClientCommand), factory: _ => null);

		Assert.IsNull(item.Command);
		Assert.AreEqual(new CompletionTextEdit(new TextRange(7, 2), newText: "ov"), item.TextEdit);
	}

	[TestMethod]
	public void Parse_ProfileThatThrows_KeepsTheItemsOwnEditAndLogsAWarning()
	{
		using var logger = new RecordingLogger();
		using SynchronizerTestHost host = CreateHost(logger: logger);

		CompletionItem item = ParseOne(
			host,
			ItemWithCommand(ClientCommand),
			factory: _ => throw new InvalidOperationException("The profile fell over.")
		);

		Assert.IsNull(item.Command);
		Assert.AreEqual(new CompletionTextEdit(new TextRange(7, 2), newText: "ov"), item.TextEdit);
		Assert.HasCount(1, logger.Entries.Where(entry => entry.Level == LogLevel.Warning));
	}

	[TestMethod]
	public void Parse_EditOutsideTheText_KeepsTheItemsOwnEdit()
	{
		using SynchronizerTestHost host = CreateHost();

		CompletionItem item = ParseOne(
			host,
			ItemWithCommand(ClientCommand),

			factory: _ => new ClientCompletionEdit
			{
				Range = new TextPositionRange(new TextPosition(40, 0), new TextPosition(40, 3)),
				NewText = Written,
			}
		);

		Assert.AreEqual(new CompletionTextEdit(new TextRange(7, 2), newText: "ov"), item.TextEdit);
	}

	[TestMethod]
	public void Parse_Item_IsResolvedBeforeItCommits()
	{
		using SynchronizerTestHost host = CreateHost();
		Assert.IsTrue(ParseOne(host, ItemWithCommand(ClientCommand), factory: null).ResolveBeforeCommit);
	}

	[TestMethod]
	public async Task Callback_ResolvedItemWithACommandThatTheProfileTurnsIntoAnEdit_CommitsThatEditInPlaceOfTheListedOne()
	{
		using SynchronizerTestHost host = CreateHost(client =>
			client.SendRequestHandler = (_, _, _) => Task.FromResult<object?>(ItemWithCommand(ClientCommand))
		);

		host.Documents.Synchronize(s_filePath, RequestedText);

		CompletionItem resolved = await CallbackOf(host, Whole(caret: 3 + 22))(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsNull(resolved.Command);
		Assert.AreEqual(new CompletionTextEdit(new TextRange(3, 6), newText: Written) { CaretOffsetInNewText = 22 }, resolved.TextEdit);
		Assert.AreEqual(CompletionInsertTextMode.AsIs, resolved.InsertTextMode);
		Assert.IsTrue(resolved.ResolveBeforeCommit);
		Assert.AreEqual("ov", resolved.Label);
	}

	[TestMethod]
	public async Task Callback_ResolvedItemWithACommandThatTheServerExecutes_AdoptsTheCommand()
	{
		using SynchronizerTestHost host = CreateHost(client =>
		{
			client.ExecuteCommandNames = [ServerCommand];
			client.SendRequestHandler = (_, _, _) => Task.FromResult<object?>(ItemWithCommand(ServerCommand, "first"));
		});

		host.Documents.Synchronize(s_filePath, RequestedText);

		CompletionItem resolved = await CallbackOf(host, factory: null)(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsNotNull(resolved.Command);
		Assert.AreEqual(ServerCommand, resolved.Command.Name);
		Assert.AreEqual(new CompletionTextEdit(new TextRange(7, 2), newText: "ov"), resolved.TextEdit);
	}

	[TestMethod]
	public async Task Callback_AfterTheDocumentMovedOn_DropsTheCommandAndKeepsTheListedEdit()
	{
		using SynchronizerTestHost host = CreateHost(client =>
			client.SendRequestHandler = (_, _, _) => Task.FromResult<object?>(ItemWithCommand(ClientCommand))
		);

		host.Documents.Synchronize(s_filePath, RequestedText + "e");

		CompletionItem resolved = await CallbackOf(host, Whole(caret: 3 + 22))(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsNull(resolved.Command);
		Assert.AreEqual(new CompletionTextEdit(new TextRange(7, 2), newText: "ov"), resolved.TextEdit);
	}

	private static SynchronizerTestHost CreateHost(Action<FakeLanguageServerClient>? configure = null, ILogger? logger = null)
	{
		var client = new FakeLanguageServerClient { ConnectionGeneration = Generation, SupportsCompletionResolve = true };

		configure?.Invoke(client);

		return new SynchronizerTestHost(client, logger: logger);
	}

	// The item as listed: it replaces the word "ov", and the server will send its command with the resolved item.
	private static CompletionItemPayload ItemWithCommand(string command, params object[] arguments)
	{
		return DeserializeCompletionItemPayload(
			new
			{
				label = "ov",
				kind = 2,
				data = new { resultId = 3 },
				textEdit = new { range = RangeOf(startLine: 1, startCharacter: 4, endLine: 1, endCharacter: 6), newText = "ov" },

				command = new
				{
					title = "After insert",
					command,
					arguments,
				},
			}
		);
	}

	private static object RangeOf(int startLine, int startCharacter, int endLine, int endCharacter) =>
		new { start = new { line = startLine, character = startCharacter }, end = new { line = endLine, character = endCharacter } };

	// A profile that turns any client command into the edit of the whole line "    ov", from its start.
	private static Func<ClientCompletionCommand, ClientCompletionEdit?> Whole(int caret, bool isSnippet = false)
	{
		return _ => new ClientCompletionEdit
		{
			Range = new TextPositionRange(new TextPosition(1, 0), new TextPosition(1, 6)),
			NewText = Written,
			IsSnippet = isSnippet,
			ResultingCaretOffset = caret,
		};
	}

	private static CompletionItem ParseOne(
		SynchronizerTestHost host,
		CompletionItemPayload payload,
		Func<ClientCompletionCommand, ClientCompletionEdit?>? factory
	)
	{
		var resolver = new CompletionItemResolver(host.Context, host.Runner, factory);
		var lineMap = TextLineMap.Build(RequestedText);

		CompletionCommandResult command = resolver.CreateCommandReader().Read(payload, lineMap);

		return CompletionResponseParser.ParseItem(itemPayload: payload, priorityRank: 0, lineMap, command: command)
			?? throw new InvalidOperationException("The item has no label.");
	}

	private static Func<CancellationToken, Task<CompletionItem>> CallbackOf(
		SynchronizerTestHost host,
		Func<ClientCompletionCommand, ClientCompletionEdit?>? factory
	)
	{
		var resolver = new CompletionItemResolver(host.Context, host.Runner, factory);
		var lineMap = TextLineMap.Build(RequestedText);

		CompletionResolveFactory resolveFactory =
			resolver.CreateFactory(s_document, RequestedText, lineMap) ?? throw new InvalidOperationException("No factory.");

		CompletionItemPayload listed = ItemWithCommand(ClientCommand) with { Command = null };

		CompletionItem item = CompletionResponseParser.ParseItem(listed, priorityRank: 0, lineMap) ?? throw new InvalidOperationException("No item.");

		return resolveFactory(item, listed, 0);
	}
}
