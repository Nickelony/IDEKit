using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

public sealed partial class CompletionItemTests
{
	[TestMethod]
	public void WithAdditionalTextEdits_ReplacesTheEditsAndKeepsEveryOtherField()
	{
		var original = new CompletionItem("label")
		{
			Detail = "detail",
			InsertText = "text",
			SortText = "0001",
			AdditionalTextEdits = [new CompletionTextEdit(new TextRange(0, 1), newText: "old")],
		};

		CompletionTextEdit replacement = new(new TextRange(2, 0), newText: "new");
		CompletionItem replaced = original.WithAdditionalTextEdits([replacement]);

		Assert.AreSequenceEqual([replacement], [.. replaced.AdditionalTextEdits]);
		Assert.AreEqual("detail", replaced.Detail);
		Assert.AreEqual("text", replaced.InsertText);
		Assert.AreEqual("0001", replaced.SortText);
		Assert.HasCount(1, original.AdditionalTextEdits);
		Assert.AreNotSame(original, replaced);
	}

	[TestMethod]
	public void WithAdditionalTextEdits_AnEmptyList_DropsTheEdits()
	{
		var original = new CompletionItem("label") { AdditionalTextEdits = [new CompletionTextEdit(new TextRange(0, 1), newText: "old")] };
		Assert.IsEmpty(original.WithAdditionalTextEdits([]).AdditionalTextEdits);
	}

	[TestMethod]
	public void WithAdditionalTextEdits_Null_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new CompletionItem("label").WithAdditionalTextEdits(null!));
}
