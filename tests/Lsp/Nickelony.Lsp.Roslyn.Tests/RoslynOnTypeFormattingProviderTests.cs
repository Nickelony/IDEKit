using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.Formatting;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Testing;

namespace Nickelony.Lsp.Roslyn.Tests;

/// <summary>
/// Covers the edits that the Roslyn language server writes after a typed character, through a scripted client
/// that replays the answer of a real server: the documentation skeleton above a method after <c>///</c>.
/// </summary>
[TestClass]
public sealed class RoslynOnTypeFormattingProviderTests
{
	private const string AutoInsertMethod = "textDocument/_vs_onAutoInsert";

	// A method under a comment line that holds the three slashes, with the caret after them.
	private const string Source = "class C\r\n{\r\n    ///\r\n    public int Add(int left, string right) => 1;\r\n}\r\n";
	private const int Caret = 19;

	private static readonly string s_workspaceRoot = Path.Combine(Path.GetTempPath(), "ls-roslyn-autoinsert-" + Guid.NewGuid().ToString("N"));
	private static readonly string s_filePath = Path.Combine(s_workspaceRoot, "Probe.cs");

	private static readonly FormattingOptions s_options = new() { TabSize = 4, InsertSpaces = true };

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task GetOnTypeFormattingEditsAsync_ThirdSlash_WritesTheDocumentationSkeletonWithoutTheTabStop()
	{
		using FakeStatefulLanguageServerClient client = CreateClient(SkeletonAnswer, out List<JsonElement> sent);
		using LanguageServerFeatureProvider provider = CreateProvider(client);

		var roslyn = new RoslynOnTypeFormattingProvider(provider);

		IReadOnlyList<TextEdit> edits = await AskAsync(roslyn, '/') ?? throw new InvalidOperationException("The provider answered no edit.");

		TextEdit textEdit = Assert.ContainsSingle(edits);

		// The server writes at the caret, after the three slashes, and the text keeps the indentation the server wrote.
		Assert.AreEqual(new TextPositionRange(new TextPosition(2, 7), new TextPosition(2, 7)), textEdit.Range);

		Assert.AreEqual(
			"class C\r\n{\r\n    /// <summary>\r\n    /// \r\n    /// </summary>\r\n    /// <param name=\"left\"></param>\r\n"
				+ "    /// <param name=\"right\"></param>\r\n    /// <returns></returns>\r\n    public int Add(int left, string right) => 1;\r\n}\r\n",

			Source.Insert(Caret, textEdit.NewText)
		);

		// The request carries the document, the caret, the character and the options under the names of the Visual Studio extension.
		JsonElement parameters = Assert.ContainsSingle(sent);

		Assert.AreEqual("/", parameters.GetProperty("_vs_ch").GetString());
		Assert.AreEqual(2, parameters.GetProperty("_vs_position").GetProperty("line").GetInt32());
		Assert.AreEqual(7, parameters.GetProperty("_vs_position").GetProperty("character").GetInt32());
		Assert.AreEqual(new Uri(s_filePath).AbsoluteUri, parameters.GetProperty("_vs_textDocument").GetProperty("uri").GetString());
		Assert.AreEqual(4, parameters.GetProperty("_vs_options").GetProperty("tabSize").GetInt32());
		Assert.IsTrue(parameters.GetProperty("_vs_options").GetProperty("insertSpaces").GetBoolean());
	}

	[TestMethod]
	public async Task GetOnTypeFormattingEditsAsync_AnAnswerThatIsNull_ReturnsNull()
	{
		using FakeStatefulLanguageServerClient client = CreateClient(JsonSerializer.SerializeToElement<object?>(null), out _);
		using LanguageServerFeatureProvider provider = CreateProvider(client);

		Assert.IsNull(await AskAsync(new RoslynOnTypeFormattingProvider(provider), '\''));
	}

	[TestMethod]
	public async Task GetOnTypeFormattingEditsAsync_AnAnswerThatHoldsNoEdit_ReturnsAnEmptyList()
	{
		using FakeStatefulLanguageServerClient client = CreateClient(JsonSerializer.SerializeToElement(new { _vs_textEdit = (object?)null }), out _);
		using LanguageServerFeatureProvider provider = CreateProvider(client);

		IReadOnlyList<TextEdit>? edits = await AskAsync(new RoslynOnTypeFormattingProvider(provider), '\'');

		Assert.IsNotNull(edits);
		Assert.IsEmpty(edits);
	}

	[TestMethod]
	public async Task GetOnTypeFormattingEditsAsync_ACharacterTheServerDoesNotList_AsksNoAutoInsert()
	{
		using FakeStatefulLanguageServerClient client = CreateClient(SkeletonAnswer, out List<JsonElement> sent);
		using LanguageServerFeatureProvider provider = CreateProvider(client);

		// The provider the wrapper holds answers the character, and the fake server advertises no on-type formatting, so nothing goes out.
		Assert.IsNull(await AskAsync(new RoslynOnTypeFormattingProvider(provider), ';'));
		Assert.IsEmpty(sent);
	}

	[TestMethod]
	public void TriggerCharacters_ListTheCharactersTheRoslynServerListsForAutoInsert()
	{
		using FakeStatefulLanguageServerClient client = CreateClient(SkeletonAnswer, out _);
		using LanguageServerFeatureProvider provider = CreateProvider(client);

		IOnTypeFormattingTriggerCharacters characters = new RoslynOnTypeFormattingProvider(provider);

		Assert.AreSequenceEqual(
			['\'', '/', '\n', '"'],
			characters.TriggerCharacters,
			Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder
		);

		Assert.AreSequenceEqual(RoslynOnTypeFormattingProvider.AutoInsertTriggerCharacters, characters.TriggerCharacters);
	}

	[TestMethod]
	public async Task GetOnTypeFormattingEditsAsync_AnAnswerWhoseRangeEndsBeforeItStarts_ReturnsNull()
	{
		JsonElement reversed = JsonSerializer.SerializeToElement(
			new
			{
				_vs_textEdit = new
				{
					range = new { start = new { line = 2, character = 5 }, end = new { line = 1, character = 0 } },
					newText = "x",
				},
			}
		);

		using FakeStatefulLanguageServerClient client = CreateClient(reversed, out _);
		using LanguageServerFeatureProvider provider = CreateProvider(client);

		Assert.IsNull(await AskAsync(new RoslynOnTypeFormattingProvider(provider), '/'));
	}

	[TestMethod]
	public void Constructor_WithoutAProvider_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new RoslynOnTypeFormattingProvider(null!));

	[TestMethod]
	public void Constructor_WithAProviderAndATarget_ThrowsForAMissingArgument()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new RoslynOnTypeFormattingProvider(null!, new RecordingTarget()));
		Assert.ThrowsExactly<ArgumentNullException>(() => new RoslynOnTypeFormattingProvider(new RecordingWrapped(), null!));
	}

	[TestMethod]
	public async Task GetOnTypeFormattingEditsAsync_WithAProviderAndATarget_SendsTheAutoInsertRequestThroughTheTarget()
	{
		var wrapped = new RecordingWrapped();
		var target = new RecordingTarget();

		var roslyn = new RoslynOnTypeFormattingProvider(wrapped, target);

		Assert.IsNull(await AskAsync(roslyn, '/'));

		Assert.AreEqual(AutoInsertMethod, Assert.ContainsSingle(target.Requested));
		Assert.AreEqual(0, wrapped.Asked);

		// Any other character goes to the wrapped provider, and the target hears nothing.
		Assert.IsNull(await AskAsync(roslyn, ';'));

		Assert.AreEqual(1, wrapped.Asked);
		Assert.HasCount(1, target.Requested);
	}

	[TestMethod]
	public void TriggerCharacters_WhenTheWrappedProviderListsNone_AreTheAutoInsertCharactersAlone()
	{
		IOnTypeFormattingTriggerCharacters characters = new RoslynOnTypeFormattingProvider(new RecordingWrapped(), new RecordingTarget());

		Assert.AreSequenceEqual(RoslynOnTypeFormattingProvider.AutoInsertTriggerCharacters, characters.TriggerCharacters);
	}

	[TestMethod]
	public void TriggerCharacters_WhenTheWrappedProviderListsSome_JoinTheAutoInsertCharacters()
	{
		IOnTypeFormattingTriggerCharacters characters = new RoslynOnTypeFormattingProvider(
			new RecordingWrappedWithCharacters(),
			new RecordingTarget()
		);

		Assert.AreSequenceEqual([.. RoslynOnTypeFormattingProvider.AutoInsertTriggerCharacters, ';'], characters.TriggerCharacters);
	}

	[TestMethod]
	public async Task GetOnTypeFormattingEditsAsync_WithoutARequest_Throws()
	{
		using FakeStatefulLanguageServerClient client = CreateClient(SkeletonAnswer, out _);
		using LanguageServerFeatureProvider provider = CreateProvider(client);

		await Assert
			.ThrowsExactlyAsync<ArgumentNullException>(() =>
				new RoslynOnTypeFormattingProvider(provider).GetOnTypeFormattingEditsAsync(null!, TestContext.CancellationToken)
			)
			.ConfigureAwait(false);
	}

	[TestMethod]
	[DataRow("null")]
	[DataRow("{}")]
	[DataRow("""{"_vs_textEdit":null}""")]
	[DataRow("""{"_vs_textEdit":{"range":{"start":{"line":0},"end":{"line":0,"character":0}},"newText":"x"}}""")]
	[DataRow("""{"_vs_textEdit":{"range":{"start":{"line":0,"character":0},"end":{"line":0,"character":0}}}}""")]
	public void AutoInsertAnswerParser_AnAnswerWithoutAUsableEdit_ReadsNoEdit(string json)
	{
		using var document = JsonDocument.Parse(json);
		Assert.IsNull(AutoInsertAnswerParser.Parse(document.RootElement));
	}

	[TestMethod]
	public void AutoInsertAnswerParser_AnEditWithoutTheSnippetFormat_ReadsPlainText()
	{
		using var document = JsonDocument.Parse(
			"""{"_vs_textEditFormat":1,"_vs_textEdit":{"range":{"start":{"line":1,"character":2},"end":{"line":3,"character":4}},"newText":"a$0b"}}"""
		);

		AutoInsertEdit edit = AutoInsertAnswerParser.Parse(document.RootElement) ?? throw new InvalidOperationException("No edit was read.");

		Assert.IsFalse(edit.IsSnippet);
		Assert.AreEqual("a$0b", edit.NewText);
		Assert.AreEqual(new TextPositionRange(new TextPosition(1, 2), new TextPosition(3, 4)), edit.Range);
	}

	[TestMethod]
	[DataRow("plain", "plain")]
	[DataRow("a $0 b", "a  b")]
	[DataRow("a$1b${2}c", "abc")]
	[DataRow("<p>${1:name}</p>", "<p>name</p>")]
	[DataRow("price \\$5 and \\\\ and \\}", "price $5 and \\ and }")]
	[DataRow("${1:a\\}b}", "a}b")]
	[DataRow("$name ${x} ${1", "$name ${x} ${1")]
	[DataRow("trailing \\", "trailing \\")]
	public void SnippetPlainText_Reduce_DropsTheTabStopsAndKeepsTheirDefaults(string snippet, string expected) =>
		Assert.AreEqual(expected, SnippetPlainText.Reduce(snippet));

	private static JsonElement SkeletonAnswer { get; } =
		JsonDocument
			.Parse(
				"""
				{ "_vs_textEditFormat": 2,
				  "_vs_textEdit": {
				    "range": { "start": { "line": 2, "character": 7 }, "end": { "line": 2, "character": 7 } },
				    "newText": " <summary>\r\n    /// $0\r\n    /// </summary>\r\n    /// <param name=\"left\"></param>\r\n    /// <param name=\"right\"></param>\r\n    /// <returns></returns>" } }
				"""
			)
			.RootElement.Clone();

	private static FakeStatefulLanguageServerClient CreateClient(JsonElement answer, out List<JsonElement> sent)
	{
		var requests = new List<JsonElement>();
		sent = requests;

		var client = new FakeStatefulLanguageServerClient();

		client.CustomRequestHandlers[AutoInsertMethod] = (parameters, _) =>
		{
			requests.Add(parameters.Clone());
			return Task.FromResult(answer);
		};

		return client;
	}

	private static LanguageServerFeatureProvider CreateProvider(FakeStatefulLanguageServerClient client)
	{
		var provider = LanguageServerFeatureProvider.Create(
			RoslynLanguageServerProfileFactory.Create(RoslynLanguage.CSharp),
			[s_workspaceRoot],
			client
		);

		provider.OpenDocument(TestDocumentUris.Of(s_filePath), Source);

		return provider;
	}

	// A target that records the method of each request and answers the fallback value, without a server.
	private sealed class RecordingTarget : IDocumentRequestTarget
	{
		internal List<string> Requested { get; } = [];

		public Task<TResult> SendDocumentRequestAsync<TResult>(DocumentRequest<TResult> request, CancellationToken cancellationToken = default)
		{
			Requested.Add(request.Method);
			return Task.FromResult(request.FallbackValue);
		}
	}

	// A wrapped provider that is no LanguageServerFeatureProvider and lists no trigger characters.
	private class RecordingWrapped : IOnTypeFormattingProvider
	{
		internal int Asked { get; private set; }

		public Task<IReadOnlyList<TextEdit>?> GetOnTypeFormattingEditsAsync(OnTypeFormattingRequest request, CancellationToken cancellationToken = default)
		{
			Asked++;
			return Task.FromResult<IReadOnlyList<TextEdit>?>(null);
		}
	}

	private sealed class RecordingWrappedWithCharacters : RecordingWrapped, IOnTypeFormattingTriggerCharacters
	{
		public IReadOnlyList<char> TriggerCharacters { get; } = ['/', ';'];
	}

	private Task<IReadOnlyList<TextEdit>?> AskAsync(RoslynOnTypeFormattingProvider provider, char character)
	{
		return provider.GetOnTypeFormattingEditsAsync(
			new OnTypeFormattingRequest(
				documentUri: TestDocumentUris.Of(s_filePath),
				documentText: Source,
				caretOffset: Caret,
				triggerCharacter: character,
				options: s_options
			),

			TestContext.CancellationToken
		);
	}
}
