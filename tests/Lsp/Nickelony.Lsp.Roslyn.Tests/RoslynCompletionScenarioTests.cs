using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Testing;

namespace Nickelony.Lsp.Roslyn.Tests;

/// <summary>
/// Covers the completions that the Roslyn language server leaves to the client, end to end through a scripted client
/// that replays the answers of a real server: the listed item changes nothing, and the resolved item carries the whole
/// change as the edit and the caret of the command.
/// </summary>
[TestClass]
public sealed class RoslynCompletionScenarioTests
{
	private static readonly string s_workspaceRoot = Path.Combine(Path.GetTempPath(), "ls-roslyn-completion-" + Guid.NewGuid().ToString("N"));
	private static readonly string s_filePath = Path.Combine(s_workspaceRoot, "Probe.cs");
	private static readonly string s_documentUri = new Uri(s_filePath).AbsoluteUri;

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task GetCompletionItemsAsync_OverrideItem_ListsTheEditOfTheTypedWordAndWaitsForTheResolve()
	{
		using FakeStatefulLanguageServerClient client = CreateClient(
			RoslynCompletionTestHelpers.OverrideList(s_documentUri),
			RoslynCompletionTestHelpers.OverrideResolved(s_documentUri)
		);

		using LanguageServerFeatureProvider provider = CreateProvider(client, RoslynCompletionTestHelpers.OverrideSource);

		CompletionItem item = await ListAsync(provider, RoslynCompletionTestHelpers.OverrideSource, RoslynCompletionTestHelpers.OverrideCaret);

		Assert.AreEqual("Describe()", item.Label);
		Assert.IsTrue(item.CanResolve);
		Assert.IsTrue(item.ResolveBeforeCommit);
		Assert.IsNull(item.Command);

		// The listed edit stands on the empty word after "override ", so committing the listed item changes nothing more than that word.
		Assert.AreEqual(new TextRange(RoslynCompletionTestHelpers.OverrideCaret, 0), item.TextEdit?.InsertRange);
	}

	[TestMethod]
	public async Task ResolveAsync_OverrideItem_CommitsTheWholeOverrideWithTheCaretInsideItsBody()
	{
		using FakeStatefulLanguageServerClient client = CreateClient(
			RoslynCompletionTestHelpers.OverrideList(s_documentUri),
			RoslynCompletionTestHelpers.OverrideResolved(s_documentUri)
		);

		using LanguageServerFeatureProvider provider = CreateProvider(client, RoslynCompletionTestHelpers.OverrideSource);

		CompletionItem resolved = await (
			await ListAsync(provider, RoslynCompletionTestHelpers.OverrideSource, RoslynCompletionTestHelpers.OverrideCaret)
		).ResolveAsync(TestContext.CancellationToken);

		Assert.IsNull(resolved.Command);
		Assert.AreEqual(CompletionInsertTextMode.AsIs, resolved.InsertTextMode);
		Assert.AreEqual(CompletionInsertTextFormat.PlainText, resolved.InsertTextFormat);
		Assert.IsNotNull(resolved.Documentation);

		CompletionTextEdit edit = resolved.TextEdit ?? throw new InvalidOperationException("The resolved item has no edit.");

		// The edit replaces "override " and the empty word, from the first character of the keyword.
		Assert.AreEqual(new TextRange(139, 9), edit.InsertRange);
		Assert.AreEqual(RoslynCompletionTestHelpers.OverrideResultCaret, edit.InsertRange.Offset + edit.CaretOffsetInNewText);
		Assert.AreEqual(RoslynCompletionTestHelpers.OverrideResult, Apply(RoslynCompletionTestHelpers.OverrideSource, edit));
	}

	[TestMethod]
	public async Task ResolveAsync_AwaitItem_CommitsTheAsyncModifierOfTheMethodToo()
	{
		using FakeStatefulLanguageServerClient client = CreateClient(
			RoslynCompletionTestHelpers.AwaitList(s_documentUri),
			RoslynCompletionTestHelpers.AwaitResolved(s_documentUri)
		);

		using LanguageServerFeatureProvider provider = CreateProvider(client, RoslynCompletionTestHelpers.AwaitSource);

		CompletionItem listed = await ListAsync(provider, RoslynCompletionTestHelpers.AwaitSource, RoslynCompletionTestHelpers.AwaitCaret);

		Assert.AreEqual(new CompletionTextEdit(new TextRange(124, 4), newText: "awai"), listed.TextEdit);

		CompletionItem resolved = await listed.ResolveAsync(TestContext.CancellationToken);
		CompletionTextEdit edit = resolved.TextEdit ?? throw new InvalidOperationException("The resolved item has no edit.");

		Assert.IsNull(resolved.Command);

		// The edit starts above the word, in the line of the method, and the server names no caret, so the caret stays after the text.
		Assert.IsLessThan(listed.TextEdit!.Value.InsertRange.Offset, edit.InsertRange.Offset);
		Assert.IsNull(edit.CaretOffsetInNewText);

		Assert.AreEqual(RoslynCompletionTestHelpers.AwaitResult, Apply(RoslynCompletionTestHelpers.AwaitSource, edit));
	}

	[TestMethod]
	public async Task ResolveAsync_ProviderWithoutTheProfileHook_KeepsTheListedEditAndDropsTheCommand()
	{
		using FakeStatefulLanguageServerClient client = CreateClient(
			RoslynCompletionTestHelpers.OverrideList(s_documentUri),
			RoslynCompletionTestHelpers.OverrideResolved(s_documentUri)
		);

		LanguageServerProfile profile = RoslynLanguageServerProfileFactory.Create(RoslynLanguage.CSharp);

		using var provider = LanguageServerFeatureProvider.Create(
			profile with
			{
				Hooks = new LanguageServerProfileHooks { ClientCompletionEditFactory = null },
			},

			[s_workspaceRoot],
			client
		);

		provider.OpenDocument(TestDocumentUris.Of(s_filePath), RoslynCompletionTestHelpers.OverrideSource);

		CompletionItem resolved = await (
			await ListAsync(provider, RoslynCompletionTestHelpers.OverrideSource, RoslynCompletionTestHelpers.OverrideCaret)
		).ResolveAsync(TestContext.CancellationToken);

		Assert.IsNull(resolved.Command);
		Assert.AreEqual(new TextRange(RoslynCompletionTestHelpers.OverrideCaret, 0), resolved.TextEdit?.InsertRange);
		Assert.IsNull(resolved.TextEdit?.CaretOffsetInNewText);
	}

	private static FakeStatefulLanguageServerClient CreateClient(JsonElement list, JsonElement resolved)
	{
		return new()
		{
			SupportsCompletionResolve = true,
			CompletionResponse = list,
			CompletionResolveResponse = resolved,
		};
	}

	private static LanguageServerFeatureProvider CreateProvider(FakeStatefulLanguageServerClient client, string source)
	{
		var provider = LanguageServerFeatureProvider.Create(
			RoslynLanguageServerProfileFactory.Create(RoslynLanguage.CSharp),
			[s_workspaceRoot],
			client
		);

		provider.OpenDocument(TestDocumentUris.Of(s_filePath), source);

		return provider;
	}

	private async Task<CompletionItem> ListAsync(LanguageServerFeatureProvider provider, string source, int caret)
	{
		IReadOnlyList<CompletionItem> items = await provider.GetCompletionItemsAsync(
			new CompletionRequest(TestDocumentUris.Of(s_filePath), source, caret),
			TestContext.CancellationToken
		);

		return Assert.ContainsSingle(items);
	}

	// The text after the edit is applied to the text it was answered for.
	private static string Apply(string source, CompletionTextEdit edit) =>
		string.Concat(source.AsSpan(0, edit.InsertRange.Offset), edit.NewText, source.AsSpan(edit.InsertRange.EndOffset));
}
