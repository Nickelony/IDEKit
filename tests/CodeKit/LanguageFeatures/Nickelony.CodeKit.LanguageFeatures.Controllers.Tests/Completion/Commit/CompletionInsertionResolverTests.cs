using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Commit;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>Verifies which text a completion item inserts and where the caret lands, without an editor.</summary>
[TestClass]
public sealed class CompletionInsertionResolverTests
{
	[TestMethod]
	public void Resolve_NullItem_ThrowsArgumentNullException() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => CompletionInsertionResolver.Resolve(null!));

	[TestMethod]
	public void Resolve_PlainItem_InsertsTheInsertTextWithoutACaret()
	{
		CompletionInsertion insertion = CompletionInsertionResolver.Resolve(new CompletionItem("print") { InsertText = "print()" });

		Assert.AreEqual("print()", insertion.Text);
		Assert.IsNull(insertion.CaretOffsetInText);
	}

	[TestMethod]
	public void Resolve_ItemWithoutInsertText_InsertsTheLabel()
	{
		CompletionInsertion insertion = CompletionInsertionResolver.Resolve(new CompletionItem("print"));
		Assert.AreEqual("print", insertion.Text);
	}

	[TestMethod]
	public void Resolve_ItemWithATextEdit_PrefersTheEditText()
	{
		var item = new CompletionItem("print") { InsertText = "ignored", TextEdit = new CompletionTextEdit(new TextRange(0, 2), newText: "printf") };
		Assert.AreEqual("printf", CompletionInsertionResolver.Resolve(item).Text);
	}

	[TestMethod]
	public void Resolve_PlainItemWhoseEditNamesACaret_PlacesTheCaretThere()
	{
		var item = new CompletionItem("print") { TextEdit = new CompletionTextEdit(new TextRange(0, 2), newText: "print()") { CaretOffsetInNewText = 6 } };

		CompletionInsertion insertion = CompletionInsertionResolver.Resolve(item);

		Assert.AreEqual("print()", insertion.Text);
		Assert.AreEqual(6, insertion.CaretOffsetInText);
	}

	[TestMethod]
	public void Resolve_SnippetWhoseEditNamesACaret_LeavesTheCaretToTheSnippet()
	{
		var item = new CompletionItem("call")
		{
			InsertTextFormat = CompletionInsertTextFormat.Snippet,
			TextEdit = new CompletionTextEdit(new TextRange(0, 2), newText: "call($0)") { CaretOffsetInNewText = 1 },
		};

		Assert.AreEqual(5, CompletionInsertionResolver.Resolve(item).CaretOffsetInText);
	}

	[TestMethod]
	public void Resolve_SnippetWithAFinalTabstop_ExpandsAndPlacesTheCaretThere()
	{
		var item = new CompletionItem("call") { InsertText = "call($0)", InsertTextFormat = CompletionInsertTextFormat.Snippet };

		CompletionInsertion insertion = CompletionInsertionResolver.Resolve(item);

		Assert.AreEqual("call()", insertion.Text);
		Assert.AreEqual(5, insertion.CaretOffsetInText);
	}

	[TestMethod]
	public void Resolve_SnippetWithoutAFinalTabstop_ExpandsAndLeavesTheCaretAfterTheText()
	{
		var item = new CompletionItem("call") { InsertText = "call(${1:arg})", InsertTextFormat = CompletionInsertTextFormat.Snippet };

		CompletionInsertion insertion = CompletionInsertionResolver.Resolve(item);

		Assert.AreEqual("call(arg)", insertion.Text);
		Assert.IsNull(insertion.CaretOffsetInText);
	}

	[TestMethod]
	public void Resolve_SnippetTextEdit_ExpandsTheEditText()
	{
		var item = new CompletionItem("call")
		{
			TextEdit = new CompletionTextEdit(new TextRange(0, 1), newText: "go($0)"),
			InsertTextFormat = CompletionInsertTextFormat.Snippet,
		};

		CompletionInsertion insertion = CompletionInsertionResolver.Resolve(item);

		Assert.AreEqual("go()", insertion.Text);
		Assert.AreEqual(3, insertion.CaretOffsetInText);
	}

	[TestMethod]
	public void Resolve_Expansion_PlacesTheCaretAfterTheFinalTabstopText()
	{
		CompletionInsertion insertion = CompletionInsertionResolver.Resolve(SnippetExpander.Default.Expand("call(${1:a})${0:tail}"));

		Assert.AreEqual("call(a)tail", insertion.Text);
		Assert.AreEqual("call(a)tail".Length, insertion.CaretOffsetInText);
	}

	[TestMethod]
	public void Resolve_ExpansionWithoutAFinalTabstop_LeavesTheCaretAfterTheText()
	{
		CompletionInsertion insertion = CompletionInsertionResolver.Resolve(SnippetExpander.Default.Expand("call(${1:a})"));

		Assert.AreEqual("call(a)", insertion.Text);
		Assert.IsNull(insertion.CaretOffsetInText);
	}

	[TestMethod]
	public void Resolve_SnippetItem_CarriesThePlaceholdersOfItsExpansion()
	{
		var item = new CompletionItem("call") { InsertText = "call(${1:a}, ${2:b})$0", InsertTextFormat = CompletionInsertTextFormat.Snippet };

		CompletionInsertion insertion = CompletionInsertionResolver.Resolve(item);

		Assert.IsNotNull(insertion.Placeholders);
		Assert.AreSequenceEqual([1, 2, 0], [.. insertion.Placeholders.Select(placeholder => placeholder.Index)]);
		Assert.AreEqual(new TextRange(5, 1), insertion.Placeholders[0].Range);
	}

	[TestMethod]
	public void Resolve_SnippetItemWithACustomExpander_InsertsWhatTheExpanderReturns()
	{
		var item = new CompletionItem("call") { InsertText = "call(@arg@)", InsertTextFormat = CompletionInsertTextFormat.Snippet };

		CompletionInsertion insertion = CompletionInsertionResolver.Resolve(item, new AtSignExpander());

		Assert.AreEqual("call(arg)", insertion.Text);
		Assert.IsNotNull(insertion.Placeholders);
		Assert.AreEqual(new TextRange(5, 3), insertion.Placeholders.Single().Range);
	}

	[TestMethod]
	public void Resolve_SnippetItemWithoutAnExpander_UsesTheLspDialect()
	{
		var item = new CompletionItem("call") { InsertText = "call(${1:arg})", InsertTextFormat = CompletionInsertTextFormat.Snippet };

		Assert.AreEqual("call(arg)", CompletionInsertionResolver.Resolve(item).Text);
		Assert.AreEqual("call(arg)", CompletionInsertionResolver.Resolve(item, SnippetExpander.Default).Text);
	}

	[TestMethod]
	public void Resolve_PlainItem_NeverConsultsTheExpander()
	{
		var item = new CompletionItem("call") { InsertText = "call(@arg@)" };
		Assert.AreEqual("call(@arg@)", CompletionInsertionResolver.Resolve(item, new ThrowingExpander()).Text);
	}

	[TestMethod]
	public void Resolve_ExpanderReturnsADefaultExpansion_InsertsTheSnippetTextAsPlainText()
	{
		var item = new CompletionItem("call") { InsertText = "call($0)", InsertTextFormat = CompletionInsertTextFormat.Snippet };

		CompletionInsertion insertion = CompletionInsertionResolver.Resolve(item, new DefaultExpansionExpander());

		Assert.AreEqual("call($0)", insertion.Text);
		Assert.IsNull(insertion.CaretOffsetInText);
		Assert.IsNull(insertion.Placeholders);
	}

	/// <summary>A dialect in which text between two at signs is a placeholder that shows its own name.</summary>
	private sealed class AtSignExpander : ISnippetExpander
	{
		public SnippetExpansion Expand(string snippet)
		{
			int open = snippet.IndexOf('@');
			int close = snippet.LastIndexOf('@');

			string name = snippet[(open + 1)..close];

			return new SnippetExpansion(
				snippet[..open] + name + snippet[(close + 1)..],
				[new SnippetPlaceholder(Index: 1, new TextRange(open, name.Length), Choices: null)]
			);
		}
	}

	private sealed class ThrowingExpander : ISnippetExpander
	{
		public SnippetExpansion Expand(string snippet) => throw new InvalidOperationException("The expander must not run.");
	}

	private sealed class DefaultExpansionExpander : ISnippetExpander
	{
		public SnippetExpansion Expand(string snippet) => default;
	}

	[TestMethod]
	public void Resolve_PlainItem_CarriesNoPlaceholders() =>
		Assert.IsNull(CompletionInsertionResolver.Resolve(new CompletionItem("print") { InsertText = "print()" }).Placeholders);

	[TestMethod]
	public void Resolve_DefaultExpansion_ThrowsArgumentNullException() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => CompletionInsertionResolver.Resolve(default));

	[TestMethod]
	public void Resolve_PlainItemWithTabstopSyntax_InsertsTheTextVerbatim()
	{
		var item = new CompletionItem("call") { InsertText = "call(${1:arg})" };

		CompletionInsertion insertion = CompletionInsertionResolver.Resolve(item);

		Assert.AreEqual("call(${1:arg})", insertion.Text);
		Assert.IsNull(insertion.Placeholders);
	}

	[TestMethod]
	public void Resolve_SnippetItem_InsertsTheTextOfItsExpansion()
	{
		var item = new CompletionItem("call") { InsertText = "call(${1:a}, ${2:b})$0", InsertTextFormat = CompletionInsertTextFormat.Snippet };

		CompletionInsertion insertion = CompletionInsertionResolver.Resolve(item);

		Assert.AreEqual("call(a, b)", insertion.Text);
		Assert.AreEqual(SnippetExpander.Default.Expand(item.InsertText).Text, insertion.Text);
	}

	[TestMethod]
	public void Resolve_SnippetWithATextEdit_ExpandsTheEditTextAndCarriesItsPlaceholders()
	{
		var item = new CompletionItem("call")
		{
			InsertText = "ignored(${1:x})",
			TextEdit = new CompletionTextEdit(new TextRange(0, 1), newText: "go(${1:arg})"),
			InsertTextFormat = CompletionInsertTextFormat.Snippet,
		};

		CompletionInsertion insertion = CompletionInsertionResolver.Resolve(item);

		Assert.AreEqual("go(arg)", insertion.Text);
		Assert.IsNotNull(insertion.Placeholders);
		Assert.AreEqual(new TextRange(3, 3), insertion.Placeholders[0].Range);
	}
}
