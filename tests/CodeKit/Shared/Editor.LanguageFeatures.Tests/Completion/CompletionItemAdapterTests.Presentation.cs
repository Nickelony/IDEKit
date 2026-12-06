#if AVALONIA
using Avalonia.Controls;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Markup;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Markup;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

public sealed partial class CompletionItemAdapterTests
{
	[TestMethod]
	public void Description_MarkdownDocumentation_IsTheMarkdownText()
	{
		var data = new CompletionItemAdapter(
			new CompletionItem("format") { Documentation = new MarkupContent("**Formats** its arguments.", MarkupKind.Markdown) }
		);

		// The editor's own tooltip shows this text, so the kind travels beside it and never replaces it.
		Assert.AreEqual("**Formats** its arguments.", data.Description);
	}

	[TestMethod]
	public void Description_PlainTextDocumentation_IsTheText()
	{
		var data = new CompletionItemAdapter(new CompletionItem("print") { Documentation = "Prints its arguments." });
		Assert.AreEqual("Prints its arguments.", data.Description);
	}

	[TestMethod]
	public void Description_WithoutDocumentation_IsNull()
	{
		var data = new CompletionItemAdapter(new CompletionItem("print"));
		Assert.IsNull(data.Description);
	}

	[TestMethod]
	public void Content_PlainItem_IsTheLabel()
	{
		var data = new CompletionItemAdapter(new CompletionItem("print"));
		Assert.AreEqual("print", data.Content);
	}

	[TestMethod]
	public void Content_DeprecatedItem_IsTheStruckThroughLabel()
	{
		var data = new CompletionItemAdapter(new CompletionItem("print") { Tags = [CompletionItemTag.Deprecated] });

		var content = (TextBlock)data.Content;

		Assert.AreEqual("print", content.Text);
		Assert.AreSame(TextDecorations.Strikethrough, content.TextDecorations);

		// The same element is returned on every read, and the text used for filtering is unchanged.
		Assert.AreSame(content, data.Content);
		Assert.AreEqual("print", data.Text);
	}

	[TestMethod]
	public void Content_ItemWithLabelDetails_IsARowWithTheLabelTheDetailAndTheMutedDescription()
	{
		var data = new CompletionItemAdapter(
			new CompletionItem("print")
			{
				LabelDetails = new CompletionLabelDetails { Detail = "(a, b)", Description = "game.lua" },
			}
		);

		var row = (Grid)data.Content;
		var labelAndDetail = (StackPanel)row.Children[0];
		var label = (TextBlock)labelAndDetail.Children[0];
		var detail = (TextBlock)labelAndDetail.Children[1];
		var description = (TextBlock)row.Children[1];

		Assert.AreEqual("print", label.Text);
		Assert.AreEqual("(a, b)", detail.Text);
		Assert.AreEqual("game.lua", description.Text);
		Assert.AreEqual(2, Grid.GetColumn(description), "The description sits in the last column, after the stretching spacer.");
		Assert.IsLessThan(1.0, detail.Opacity);
		Assert.IsLessThan(detail.Opacity, description.Opacity);
		Assert.AreEqual(1.0, label.Opacity);

		// The same element is returned on every read, and the text used for filtering is unchanged.
		Assert.AreSame(row, data.Content);
		Assert.AreEqual("print", data.Text);
	}

	[TestMethod]
	public void Content_TheDescriptionAndTheKind_StayClearOfAScrollBarThatTheListDrawsOverTheRows()
	{
		var described = new CompletionItemAdapter(new CompletionItem("print") { LabelDetails = new CompletionLabelDetails { Description = "game.lua" } });
		var kind = CreateShowingKind(new CompletionItem("slot") { Kind = CompletionItemKind.EnumMember });

		foreach (CompletionItemAdapter data in new[] { described, kind })
			Assert.IsGreaterThanOrEqualTo(10.0, ((TextBlock)((Grid)data.Content).Children[1]).Margin.Right);
	}

	[TestMethod]
	public void Content_ItemWithLabelDetailsAndTheDeprecatedTag_StrikesOnlyTheLabelThrough()
	{
		var data = new CompletionItemAdapter(
			new CompletionItem("print")
			{
				Tags = [CompletionItemTag.Deprecated],
				LabelDetails = new CompletionLabelDetails { Detail = "(a)" },
			}
		);

		var labelAndDetail = (StackPanel)((Grid)data.Content).Children[0];

		Assert.AreSame(TextDecorations.Strikethrough, ((TextBlock)labelAndDetail.Children[0]).TextDecorations);
		Assert.AreNotSame(TextDecorations.Strikethrough, ((TextBlock)labelAndDetail.Children[1]).TextDecorations);
	}

	[TestMethod]
	public void Content_ItemWithoutLabelDetails_StaysThePlainLabel()
	{
		var data = new CompletionItemAdapter(new CompletionItem("print") { LabelDetails = new CompletionLabelDetails() });
		Assert.AreEqual("print", data.Content);
	}

	[TestMethod]
	public void Content_WhenShowingTheKind_PutsTheKindInWordsWhereTheDescriptionGoes()
	{
		var data = CreateShowingKind(new CompletionItem("slot") { Kind = CompletionItemKind.EnumMember });

		var row = (Grid)data.Content;
		var description = (TextBlock)row.Children[1];

		Assert.AreEqual("enum member", description.Text);
		Assert.AreEqual(2, Grid.GetColumn(description));
		Assert.AreSame(row, data.Content);
		Assert.AreEqual("slot", data.Text);
	}

	[TestMethod]
	public void Content_WhenShowingTheKind_KeepsTheDescriptionOfTheItemAndThePlainLabelOfAGenericItem()
	{
		var described = CreateShowingKind(
			new CompletionItem("print")
			{
				Kind = CompletionItemKind.Keyword,
				LabelDetails = new CompletionLabelDetails { Description = "game.lua" },
			}
		);

		Assert.AreEqual("game.lua", ((TextBlock)((Grid)described.Content).Children[1]).Text);
		Assert.AreEqual("print", CreateShowingKind(new CompletionItem("print")).Content);
	}

	[TestMethod]
	public void Content_WithoutShowingTheKind_StaysThePlainLabelWhateverTheKind()
	{
		var data = new CompletionItemAdapter(new CompletionItem("print") { Kind = CompletionItemKind.Function });
		Assert.AreEqual("print", data.Content);
	}

	[TestMethod]
	public void AccessibleName_CarriesTheKindInWordsUnlessItIsGeneric()
	{
		Assert.AreEqual(
			"greet, function",
			new CompletionItemAdapter(new CompletionItem("greet") { Kind = CompletionItemKind.Function }).AccessibleName
		);

		Assert.AreEqual(
			"slot, enum member",
			new CompletionItemAdapter(new CompletionItem("slot") { Kind = CompletionItemKind.EnumMember }).AccessibleName
		);

		Assert.AreEqual("plain", new CompletionItemAdapter(new CompletionItem("plain")).AccessibleName);
	}

	[TestMethod]
	public void AccessibleName_StartsWithTheFilterTextOfTheItem()
	{
		var data = new CompletionItemAdapter(new CompletionItem("print(a, b)") { FilterText = "print", Kind = CompletionItemKind.Method });
		Assert.AreEqual("print, method", data.AccessibleName);
	}

	[TestMethod]
	public void DescribeKind_NamesTheKindInTheRowAndInTheAccessibleName()
	{
		var presentation = new CompletionPresentationOptions
		{
			ShowKind = true,
			DescribeKind = static kind => kind == CompletionItemKind.EnumMember ? "Enumerationswert" : kind.Identifier.ToUpperInvariant(),
		};

		var enumMember = new CompletionItemAdapter(new CompletionItem("slot") { Kind = CompletionItemKind.EnumMember }, hooks: null, presentation);
		var function = new CompletionItemAdapter(new CompletionItem("greet") { Kind = CompletionItemKind.Function }, hooks: null, presentation);

		Assert.AreEqual("Enumerationswert", ((TextBlock)((Grid)enumMember.Content).Children[1]).Text);
		Assert.AreEqual("slot, Enumerationswert", enumMember.AccessibleName);
		Assert.AreEqual("FUNCTION", ((TextBlock)((Grid)function.Content).Children[1]).Text);
		Assert.AreEqual("greet, FUNCTION", function.AccessibleName);
	}

	[TestMethod]
	public void DescribeKind_NullOrBlankAnswer_FallsBackToTheEnglishWords()
	{
		var blank = new CompletionPresentationOptions { ShowKind = true, DescribeKind = static _ => " " };
		var none = new CompletionPresentationOptions { ShowKind = true, DescribeKind = static _ => null! };
		var item = new CompletionItem("slot") { Kind = CompletionItemKind.EnumMember };

		Assert.AreEqual("slot, enum member", new CompletionItemAdapter(item, hooks: null, blank).AccessibleName);
		Assert.AreEqual("enum member", ((TextBlock)((Grid)new CompletionItemAdapter(item, hooks: null, none).Content).Children[1]).Text);
	}

	[TestMethod]
	public void DescribeKind_GenericKind_IsNeverAsked()
	{
		int calls = 0;

		var presentation = new CompletionPresentationOptions
		{
			ShowKind = true,
			DescribeKind = kind =>
			{
				calls++;
				return kind.Identifier;
			},
		};

		var data = new CompletionItemAdapter(new CompletionItem("plain"), hooks: null, presentation);

		Assert.AreEqual("plain", data.Content);
		Assert.AreEqual("plain", data.AccessibleName);
		Assert.AreEqual(0, calls);
	}

	private static CompletionItemAdapter CreateShowingKind(CompletionItem item) =>
		new(item, hooks: null, new CompletionPresentationOptions { ShowKind = true });

	[TestMethod]
	public void Complete_DeprecatedItem_CommitsLikeAnyOtherItem()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("pr");
		var data = new CompletionItemAdapter(new CompletionItem("print") { InsertText = "print", Tags = [CompletionItemTag.Deprecated] });

		data.Complete(editor.TextArea, new TextSegment { StartOffset = 0, Length = 2 }, EventArgs.Empty);

		// The tag changes the rendering only; the item stays committable.
		Assert.AreEqual("print", editor.Text);
	}

	[TestMethod]
	public void Text_ItemWithFilterText_IsTheFilterTextWhileTheContentStaysTheLabel()
	{
		var data = new CompletionItemAdapter(new CompletionItem("print(a, b)") { FilterText = "print" });

		// the editor filters and ranks against Text, which follows the shared item's filter text, while the
		// displayed content stays the faithful label.
		Assert.AreEqual("print", data.Text);
		Assert.AreEqual("print(a, b)", data.Content);
	}

	[TestMethod]
	public void Text_ItemWithoutFilterText_FallsBackToTheLabel()
	{
		var data = new CompletionItemAdapter(new CompletionItem("print"));
		Assert.AreEqual("print", data.Text);
	}
}
