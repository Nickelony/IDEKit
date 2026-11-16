using Nickelony.CodeKit.LanguageFeatures.InlineCompletions;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class InlineCompletionTests
{
	private static readonly DocumentUri s_documentUri = TestDocumentUris.Of("a.lua");

	[TestMethod]
	public void Request_KeepsItsFields_AndComparesByValue()
	{
		var request = new InlineCompletionRequest(
			documentUri: s_documentUri,
			documentText: "abc",
			caretOffset: 2,
			triggerKind: InlineCompletionTriggerKind.Invoked
		);

		Assert.AreEqual(2, request.CaretOffset);
		Assert.AreEqual(InlineCompletionTriggerKind.Invoked, request.TriggerKind);

		Assert.AreEqual(
			request,

			new InlineCompletionRequest(
				documentUri: s_documentUri,
				documentText: "abc",
				caretOffset: 2,
				triggerKind: InlineCompletionTriggerKind.Invoked
			)
		);

		Assert.AreNotEqual(request, new InlineCompletionRequest(s_documentUri, "abc", 2));
	}

	[TestMethod]
	public void Request_RejectsBadArguments()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new InlineCompletionRequest(null!, "abc", 0));
		Assert.ThrowsExactly<ArgumentNullException>(() => new InlineCompletionRequest(s_documentUri, null!, 0));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new InlineCompletionRequest(s_documentUri, "abc", 4));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new InlineCompletionRequest(s_documentUri, "abc", -1));

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			new InlineCompletionRequest(documentUri: s_documentUri, documentText: "abc", caretOffset: 0, triggerKind: (InlineCompletionTriggerKind)9)
		);
	}

	[TestMethod]
	public void Item_KeepsTheTextTheRangeAndTheSnippetFlag()
	{
		var item = new InlineCompletionItem("for", new TextRange(1, 2)) { IsSnippet = true };

		Assert.AreEqual("for", item.InsertText);
		Assert.AreEqual(new TextRange(1, 2), item.Range);
		Assert.IsTrue(item.IsSnippet);
		Assert.IsNull(new InlineCompletionItem("x").Range);
	}

	[TestMethod]
	public void Item_RejectsMissingAndEmptyText()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new InlineCompletionItem(null!));
		Assert.ThrowsExactly<ArgumentException>(() => new InlineCompletionItem(string.Empty));
	}
}
