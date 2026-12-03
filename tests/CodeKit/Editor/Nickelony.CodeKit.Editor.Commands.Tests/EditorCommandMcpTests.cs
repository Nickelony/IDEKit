using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Nickelony.CodeKit.Editor.Context;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Commands.Tests;

/// <summary>
/// Covers the editor commands through the agent bridge with a stock MCP client,
/// as an agent reaches them: the commands it lists, the diagnostics of a file that is not open, and a proposed change
/// that a scripted review accepts.
/// </summary>
[TestClass]
public sealed class EditorCommandMcpTests
{
	private static readonly string s_closedPath = TestPaths.Script("closed.lua");
	private static readonly DocumentUri s_closed = TestDocumentUris.Of(s_closedPath);

	// A host that serves every kind of editor command: the diagnostics of a file that is not open, the text of that file, and a review that accepts.
	private static EditorCommandTestHost CreateHost(List<ChangeReviewRequest> reviews, EditorCommandOptions? options = null)
	{
		var problem = new ContextDiagnostic(
			Severity: DiagnosticSeverity.Error,
			Message: "undefined global 'prnt'",
			Code: "undefined-global",
			Source: "lua",
			Range: new TextPositionRange(new TextPosition(1, 2), new TextPosition(1, 6))
		);

		return new EditorCommandTestHost(
			options,

			readDiagnostics: (uri, _) =>
				Task.FromResult<DocumentDiagnostics?>(
					new DocumentDiagnostics(DocumentUri: uri, IsOpen: false, Version: null, Diagnostics: [problem])
				),

			readWorkspaceDiagnostics: _ =>
				Task.FromResult<IReadOnlyList<DocumentDiagnostics>>([
					new DocumentDiagnostics(DocumentUri: s_closed, IsOpen: false, Version: null, Diagnostics: [problem]),
				]),

			readText: (_, _) => Task.FromResult<string?>("local x = 1\n  prnt(x)\n"),
			symbolProviderFor: _ => new RecordingDocumentSymbolProvider([]),
			workspaceSymbolProviders: () => [new FakeWorkspaceSymbolProvider([])],

			reviewChange: (request, _) =>
			{
				reviews.Add(request);

				return Task.FromResult<IReadOnlyList<DocumentReviewDecision>>([
					.. request.Documents.Select(document => new DocumentReviewDecision(
						DocumentUri: document.DocumentUri,
						AcceptedCount: 1,
						RejectedCount: 0,
						PendingCount: 0
					)),
				]);
			}
		);
	}

	[TestMethod]
	public async Task ListCommands_ShowsEveryEditorCommandTheHostOffersWithItsKind()
	{
		using EditorCommandTestHost host = CreateHost([]);
		await using var bridge = EditorMcpTestHost.Start(host);

		McpClient client = await bridge.ConnectAsync();

		string[] lines = EditorMcpTestHost.TextOf(await EditorMcpTestHost.CallAsync(client, "list_commands")).Split('\n');

		string[] expected =
		[
			"editor.getContext | query",
			"editor.openDocument | action",
			"editor.goTo | action",
			"editor.select | action",
			"editor.revealLine | action",
			"editor.getDiagnostics | query",
			"editor.getWorkspaceDiagnostics | query",
			"editor.getDocumentSymbols | query",
			"editor.searchWorkspaceSymbols | query",
			"editor.proposeChange | action",
		];

		foreach (string prefix in expected)
			Assert.IsTrue(lines.Any(line => line.StartsWith(prefix, StringComparison.Ordinal)), $"list_commands does not list '{prefix}'.");
	}

	[TestMethod]
	public async Task DescribeCommand_TheProposeCommand_ShowsTheEditsAndTheTextThatMustOccurOnce()
	{
		using EditorCommandTestHost host = CreateHost([]);
		await using var bridge = EditorMcpTestHost.Start(host);

		McpClient client = await bridge.ConnectAsync();

		string description = EditorMcpTestHost.TextOf(
			await EditorMcpTestHost.CallAsync(client, "describe_command", """{"id":"editor.proposeChange"}""")
		);

		Assert.Contains("oldText", description);
		Assert.Contains("occur once", description);
		Assert.Contains("waits while the user reviews", description);
		Assert.Contains("the user accepts or rejects each changed hunk", description);
		Assert.Contains("when the user should see the change before it happens", description);
	}

	[TestMethod]
	public async Task DescribeCommand_TheContextAndSelectCommands_NameTheUserWhoSeesTheEditor()
	{
		using EditorCommandTestHost host = CreateHost([]);
		await using var bridge = EditorMcpTestHost.Start(host);

		McpClient client = await bridge.ConnectAsync();

		string context = EditorMcpTestHost.TextOf(
			await EditorMcpTestHost.CallAsync(client, "describe_command", """{"id":"editor.getContext"}""")
		);

		string select = EditorMcpTestHost.TextOf(
			await EditorMcpTestHost.CallAsync(client, "describe_command", """{"id":"editor.select"}""")
		);

		Assert.Contains("Reads what the user sees", context);
		Assert.Contains("learn what the user means by this or here", context);
		Assert.Contains("so the user sees what you mean", select);
	}

	[TestMethod]
	public async Task QueryCommand_TheDiagnosticsOfAFileThatIsNotOpen_AnswersThemThroughTheBridge()
	{
		using EditorCommandTestHost host = CreateHost([]);
		await using var bridge = EditorMcpTestHost.Start(host);

		McpClient client = await bridge.ConnectAsync();

		CallToolResult result = await EditorMcpTestHost.CallAsync(
			client,
			"query_command",
			JsonSerializer.Serialize(new { id = "editor.getDiagnostics", arguments = new { path = s_closedPath } })
		);

		Assert.AreNotEqual(true, result.IsError, EditorMcpTestHost.TextOf(result));

		using var answer = JsonDocument.Parse(EditorMcpTestHost.TextOf(result));
		JsonElement root = answer.RootElement;

		Assert.AreEqual(s_closedPath, root.GetProperty("path").GetString());
		Assert.IsFalse(root.GetProperty("isOpen").GetBoolean());
		Assert.AreEqual(1, root.GetProperty("total").GetInt32());
		Assert.AreEqual("undefined global 'prnt'", root.GetProperty("diagnostics")[0].GetProperty("message").GetString());
		Assert.AreEqual(1, root.GetProperty("diagnostics")[0].GetProperty("range").GetProperty("start").GetProperty("line").GetInt32());
	}

	[TestMethod]
	public async Task QueryCommand_AnActionLikeTheProposedChange_IsRefusedBecauseItChangesState()
	{
		using EditorCommandTestHost host = CreateHost([]);
		await using var bridge = EditorMcpTestHost.Start(host);

		McpClient client = await bridge.ConnectAsync();

		CallToolResult result = await EditorMcpTestHost.CallAsync(
			client,
			"query_command",
			"""{"id":"editor.proposeChange","arguments":{"edits":[]}}"""
		);

		Assert.AreEqual(true, result.IsError);
		Assert.StartsWith("Refused", EditorMcpTestHost.TextOf(result));
	}

	[TestMethod]
	public async Task RunCommand_AProposedChangeThatAScriptedReviewAccepts_AnswersWhatWasKept()
	{
		var reviews = new List<ChangeReviewRequest>();

		using EditorCommandTestHost host = CreateHost(reviews);
		await using var bridge = EditorMcpTestHost.Start(host);

		McpClient client = await bridge.ConnectAsync();

		string arguments = JsonSerializer.Serialize(
			new
			{
				id = "editor.proposeChange",

				arguments = new
				{
					edits = new[]
					{
						new
						{
							path = s_closedPath,
							oldText = "prnt(x)",
							newText = "print(x)",
						},
					},

					description = "Fix the call",
				},
			}
		);

		CallToolResult result = await EditorMcpTestHost.CallAsync(client, "run_command", arguments);

		Assert.AreNotEqual(true, result.IsError, EditorMcpTestHost.TextOf(result));

		ChangeReviewRequest review = Assert.ContainsSingle(reviews);

		Assert.AreEqual("Fix the call", review.Title);
		Assert.AreEqual("local x = 1\n  print(x)\n", Assert.ContainsSingle(review.Documents).Text);

		using var answer = JsonDocument.Parse(EditorMcpTestHost.TextOf(result));
		JsonElement file = answer.RootElement.GetProperty("files")[0];

		Assert.AreEqual(s_closedPath, file.GetProperty("path").GetString());
		Assert.AreEqual(1, file.GetProperty("accepted").GetInt32());
		Assert.IsTrue(answer.RootElement.GetProperty("resolved").GetBoolean());
	}

	[TestMethod]
	public async Task RunCommand_AProposedChangeToATextThatOccursTwice_AnswersUnavailableAndOpensNoReview()
	{
		var reviews = new List<ChangeReviewRequest>();

		using EditorCommandTestHost host = CreateHost(reviews);
		await using var bridge = EditorMcpTestHost.Start(host);

		McpClient client = await bridge.ConnectAsync();

		string arguments = JsonSerializer.Serialize(
			new
			{
				id = "editor.proposeChange",

				arguments = new
				{
					edits = new[]
					{
						new
						{
							path = s_closedPath,
							oldText = "x",
							newText = "y",
						},
					},
				},
			}
		);

		CallToolResult result = await EditorMcpTestHost.CallAsync(client, "run_command", arguments);

		Assert.AreEqual(true, result.IsError);
		Assert.StartsWith("Unavailable", EditorMcpTestHost.TextOf(result));
		Assert.Contains("more than once", EditorMcpTestHost.TextOf(result));
		Assert.IsEmpty(reviews);
	}

	[TestMethod]
	public async Task QueryCommand_APathOutsideTheWorkspaceFolders_AnswersInvalidArgumentsWithTheFolders()
	{
		using EditorCommandTestHost host = CreateHost([], new EditorCommandOptions { WorkspaceRootFolderPaths = [TestPaths.Root] });
		await using var bridge = EditorMcpTestHost.Start(host);

		McpClient client = await bridge.ConnectAsync();

		string arguments = JsonSerializer.Serialize(
			new { id = "editor.getDiagnostics", arguments = new { path = Path.Combine(TestPaths.SecondaryRoot, "x.lua") } }
		);

		CallToolResult result = await EditorMcpTestHost.CallAsync(client, "query_command", arguments);

		Assert.AreEqual(true, result.IsError);
		Assert.StartsWith("InvalidArguments", EditorMcpTestHost.TextOf(result));
		Assert.Contains(TestPaths.Root, EditorMcpTestHost.TextOf(result));
	}
}
