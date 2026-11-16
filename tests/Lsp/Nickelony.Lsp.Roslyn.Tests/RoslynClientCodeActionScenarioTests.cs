using System.Text.Json;
using System.Text.Json.Nodes;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Roslyn.Tests;

/// <summary>
/// Covers the code actions that the Roslyn language server leaves to the client, end to end through a scripted client:
/// the provider offers them only when the options ask, and choosing one resolves it into an edit of the document.
/// </summary>
[TestClass]
public sealed class RoslynClientCodeActionScenarioTests
{
	private const string CodeActionMethod = "textDocument/codeAction";
	private const string ResolveMethod = "codeAction/resolve";
	private const string ResolveFixAllMethod = "codeAction/resolveFixAll";

	private static readonly string s_workspaceRoot = Path.Combine(Path.GetTempPath(), "ls-roslyn-code-actions-" + Guid.NewGuid().ToString("N"));
	private static readonly string s_filePath = Path.Combine(s_workspaceRoot, "Probe.cs");

	private static readonly string s_documentUri = new Uri(s_filePath).AbsoluteUri;

	private static readonly TextRange s_variable = new(RoslynCodeActionTestHelpers.Source.IndexOf("unused", StringComparison.Ordinal), 6);

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task GetCodeActionsAsync_WithTheOptionSet_OffersTheFixAllActionAndTheNestedMenuBesideTheQuickFix()
	{
		using FakeLanguageServerClient client = CreateClient(out _);
		using LanguageServerFeatureProvider provider = CreateProvider(client, offer: true);

		IReadOnlyList<CodeAction> actions = await GetActionsAsync(provider);

		Assert.AreSequenceEqual(
			[RoslynCodeActionTestHelpers.QuickFixTitle, RoslynCodeActionTestHelpers.FixAllTitle, RoslynCodeActionTestHelpers.NestedMenuTitle],
			actions.Select(action => action.Title)
		);

		CodeAction fixAll = actions[1];
		CodeAction menu = actions[2];

		Assert.AreSequenceEqual(
			["Document", "Project", "Solution", "Containing member", "Containing type"],
			fixAll.Children.Select(scope => scope.Title)
		);

		Assert.AreSequenceEqual(["Suppress CS0168", "Configure CS0168 severity"], menu.Children.Select(group => group.Title));
		Assert.AreSequenceEqual(["in Source", "Fix All: in Source"], menu.Children[0].Children.Select(action => action.Title));
	}

	[TestMethod]
	public async Task GetCodeActionsAsync_WithoutTheOption_OmitsTheActionsThatTheServerLeavesToTheClient()
	{
		using FakeLanguageServerClient client = CreateClient(out _);
		using LanguageServerFeatureProvider provider = CreateProvider(client, offer: false);

		IReadOnlyList<CodeAction> actions = await GetActionsAsync(provider);

		Assert.AreEqual(RoslynCodeActionTestHelpers.QuickFixTitle, Assert.ContainsSingle(actions).Title);
	}

	[TestMethod]
	public async Task ResolveAsync_ForAnActionOfTheNestedMenu_AsksTheServerForItsEditAndChangesTheDocument()
	{
		using FakeLanguageServerClient client = CreateClient(out List<(string Method, JsonElement Parameters)> sent);
		using LanguageServerFeatureProvider provider = CreateProvider(client, offer: true);

		CodeAction inSource = (await GetActionsAsync(provider))[2].Children[0].Children[0];

		Assert.AreEqual("in Source", inSource.Title);
		Assert.IsNull(inSource.Edit);

		CodeAction resolved = await ((ICodeActionResolver)provider).ResolveAsync(inSource, TestContext.CancellationToken);

		Assert.AreEqual(ResolveMethod, sent[^1].Method);

		Assert.AreSequenceEqual(
			["Suppress or configure issues", "Suppress CS0168", "in Source"],
			sent[^1].Parameters.GetProperty("data").GetProperty("CodeActionPath").EnumerateArray().Select(segment => segment.GetString())
		);

		Assert.IsNotNull(resolved.Edit);

		Assert.Contains(
			"#pragma warning disable CS0168\r\n        int unused;",
			RoslynCodeActionTestHelpers.Apply(resolved.Edit, RoslynCodeActionTestHelpers.Source)
		);
	}

	[TestMethod]
	public async Task ResolveAsync_ForAScopeOfAFixAllAction_SendsTheScopeToResolveFixAllAndChangesTheDocument()
	{
		using FakeLanguageServerClient client = CreateClient(out List<(string Method, JsonElement Parameters)> sent);
		using LanguageServerFeatureProvider provider = CreateProvider(client, offer: true);

		CodeAction project = (await GetActionsAsync(provider))[1].Children[1];

		Assert.AreEqual("Project", project.Title);

		CodeAction resolved = await ((ICodeActionResolver)provider).ResolveAsync(project, TestContext.CancellationToken);

		Assert.AreEqual(ResolveFixAllMethod, sent[^1].Method);
		Assert.AreEqual("Project", sent[^1].Parameters.GetProperty("scope").GetString());
		Assert.AreEqual("Fix All: Remove unused variable", sent[^1].Parameters.GetProperty("title").GetString());

		Assert.IsNotNull(resolved.Edit);

		Assert.IsFalse(
			RoslynCodeActionTestHelpers.Apply(resolved.Edit, RoslynCodeActionTestHelpers.Source).Contains("int unused;", StringComparison.Ordinal)
		);
	}

	[TestMethod]
	public async Task ResolveAsync_ForAnActionThatTheServerAnswersWithNoEdit_ReturnsTheActionUnchanged()
	{
		using FakeLanguageServerClient client = CreateClient(out _);
		using LanguageServerFeatureProvider provider = CreateProvider(client, offer: true);

		CodeAction error = (await GetActionsAsync(provider))[2].Children[1].Children[1];

		Assert.AreEqual("Error", error.Title);

		// The scripted server answers only the actions whose edits the tests below ask for.
		Assert.AreSame(error, await ((ICodeActionResolver)provider).ResolveAsync(error, TestContext.CancellationToken));
	}

	private static FakeLanguageServerClient CreateClient(out List<(string Method, JsonElement Parameters)> sent)
	{
		var requests = new List<(string Method, JsonElement Parameters)>();

		var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = 1,
			SupportsCodeActions = true,
			SupportsCodeActionResolve = true,
		};

		client.SendRequestHandler = (method, parameters, _) =>
		{
			JsonElement serialized = JsonSerializer.SerializeToElement(parameters);

			lock (requests)
				requests.Add((method, serialized));

			return Task.FromResult<object?>(Answer(method, serialized));
		};

		sent = requests;
		return client;
	}

	private static object? Answer(string method, JsonElement parameters)
	{
		if (method == CodeActionMethod)
			return RoslynCodeActionTestHelpers.Response(s_documentUri);

		string? last = parameters.GetProperty("data").GetProperty("CodeActionPath").EnumerateArray().Last().GetString();

		return (method, last) switch
		{
			(ResolveMethod, "in Source") => Resolved(
				"in Source",
				"""{"range":{"start":{"line":4,"character":0},"end":{"line":4,"character":0}},"newText":"#pragma warning disable CS0168\r\n"}"""
			),

			(ResolveFixAllMethod, "Remove unused variable") => Resolved(
				"Fix All: Remove unused variable",
				"""{"range":{"start":{"line":4,"character":0},"end":{"line":5,"character":0}},"newText":""}"""
			),

			_ => null,
		};
	}

	private static CodeActionPayload Resolved(string title, string textEdit)
	{
		var action = new JsonObject
		{
			["title"] = title,
			["kind"] = "quickfix",

			["edit"] = new JsonObject
			{
				["documentChanges"] = new JsonArray(
					new JsonObject
					{
						["textDocument"] = new JsonObject { ["version"] = null, ["uri"] = s_documentUri },
						["edits"] = new JsonArray(JsonNode.Parse(textEdit)),
					}
				),
			},
		};

		return JsonSerializer.Deserialize<CodeActionPayload>(action.ToJsonString(), LspSerialization.ForPayloads())!;
	}

	private static LanguageServerFeatureProvider CreateProvider(FakeLanguageServerClient client, bool offer)
	{
		var options = new RoslynLanguageServerOptions { OfferNestedAndFixAllCodeActions = offer };

		var provider = LanguageServerFeatureProvider.Create(
			RoslynLanguageServerProfileFactory.Create(RoslynLanguage.CSharp, options),
			[s_workspaceRoot],
			client
		);

		provider.OpenDocument(TestDocumentUris.Of(s_filePath), RoslynCodeActionTestHelpers.Source);

		return provider;
	}

	private Task<IReadOnlyList<CodeAction>> GetActionsAsync(LanguageServerFeatureProvider provider)
	{
		return provider.GetCodeActionsAsync(
			new CodeActionRequest(TestDocumentUris.Of(s_filePath), RoslynCodeActionTestHelpers.Source, s_variable),
			TestContext.CancellationToken
		);
	}
}
