using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
#if AVALONIAEDIT
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIAEDIT

/// <summary>
/// Covers the choice of the items that size a completion window, the clamp of the measured width, and the bound on the number of items that one
/// measurement lays out; the measured widths themselves are pinned in the <c>CompletionWindowSizingTests.Measurement.cs</c> partial.
/// </summary>
[STATestClass]
#if !AVALONIAEDIT
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed partial class CompletionWindowSizingTests
{
	[TestMethod]
	public void SelectWidestItems_NotMoreItemsThanTheLimit_ReturnsTheItemsThemselves()
	{
		ICompletionData[] items = [new StubCompletionData("a"), new StubCompletionData("bb"), new StubCompletionData("ccc")];

		ICompletionData[] selected = CompletionWindowSizing.SelectWidestItems(items, getDisplayInfo: null, maxCount: 3);

		Assert.AreSame(items, selected);
	}

	[TestMethod]
	public void SelectWidestItems_MoreItemsThanTheLimit_KeepsTheLongestInTheirOriginalOrder()
	{
		var shortFirst = new StubCompletionData("a");
		var medium = new StubCompletionData("bbbbb");
		var shortSecond = new StubCompletionData("cc");
		var longest = new StubCompletionData("ddddddd");
		var shortThird = new StubCompletionData("eee");
		var alsoLongest = new StubCompletionData("fffffff");

		ICompletionData[] selected = CompletionWindowSizing.SelectWidestItems(
			[shortFirst, medium, shortSecond, longest, shortThird, alsoLongest],
			getDisplayInfo: null,
			maxCount: 3
		);

		CollectionAssert.AreEqual(new ICompletionData[] { medium, longest, alsoLongest }, selected);
	}

	[TestMethod]
	public void SelectWidestItems_EqualLengths_KeepsTheEarlierItems()
	{
		StubCompletionData[] items = [.. Enumerable.Range(0, 5).Select(index => new StubCompletionData($"item{index}"))];

		ICompletionData[] selected = CompletionWindowSizing.SelectWidestItems(items, getDisplayInfo: null, maxCount: 2);

		CollectionAssert.AreEqual(new ICompletionData[] { items[0], items[1] }, selected);
	}

	[TestMethod]
	public void SelectWidestItems_Descending_KeepsTheLongestInTheirOriginalOrder()
	{
		StubCompletionData[] items = [.. Enumerable.Range(0, 10).Select(index => new StubCompletionData(new string('x', 10 - index)))];

		ICompletionData[] selected = CompletionWindowSizing.SelectWidestItems(items, getDisplayInfo: null, maxCount: 4);

		CollectionAssert.AreEqual(new ICompletionData[] { items[0], items[1], items[2], items[3] }, selected);
	}

	[TestMethod]
	public void SelectWidestItems_Ascending_KeepsTheLongestInTheirOriginalOrder()
	{
		StubCompletionData[] items = [.. Enumerable.Range(0, 10).Select(index => new StubCompletionData(new string('x', index + 1)))];

		ICompletionData[] selected = CompletionWindowSizing.SelectWidestItems(items, getDisplayInfo: null, maxCount: 4);

		CollectionAssert.AreEqual(new ICompletionData[] { items[6], items[7], items[8], items[9] }, selected);
	}

	[TestMethod]
	public void SelectWidestItems_DisplayInfo_RanksByTheLabelPlusTheDetail()
	{
		var shortLabelLongDetail = new StubCompletionData("aa");
		var longLabelNoDetail = new StubCompletionData("bbbbbb");

		ICompletionData[] selected = CompletionWindowSizing.SelectWidestItems(
			[longLabelNoDetail, shortLabelLongDetail],
			getDisplayInfo: item => (item.Text, ReferenceEquals(item, shortLabelLongDetail) ? new string('d', 20) : null),
			maxCount: 1
		);

		CollectionAssert.AreEqual(new ICompletionData[] { shortLabelLongDetail }, selected);
	}

	[TestMethod]
	public void SelectWidestItems_FilterTextShorterThanTheLabel_RanksByTheDisplayedLabel()
	{
		var filteredItem = new CompletionItemAdapter(new CompletionItem("a very long item name") { FilterText = "a" });
		var mediumItem = new StubCompletionData("medium length");

		ICompletionData[] selected = CompletionWindowSizing.SelectWidestItems([mediumItem, filteredItem], getDisplayInfo: null, maxCount: 1);

		// The list shows the label, so the item filters under a shorter text without losing its place.
		CollectionAssert.AreEqual(new ICompletionData[] { filteredItem }, selected);
	}

	[TestMethod]
	public void SelectWidestItems_TextBlockContent_RanksByTheRenderedText()
	{
		// A deprecated item renders a struck-through text block, so the ranking reads the text out of the block.
		var deprecatedItem = new CompletionItemAdapter(new CompletionItem("a very long item name") { Tags = [CompletionItemTag.Deprecated] });
		var mediumItem = new StubCompletionData("medium length");

		ICompletionData[] selected = CompletionWindowSizing.SelectWidestItems([mediumItem, deprecatedItem], getDisplayInfo: null, maxCount: 1);

		CollectionAssert.AreEqual(new ICompletionData[] { deprecatedItem }, selected);
	}

	[TestMethod]
	public void SelectWidestItems_TextBlockWhoseTextWasSetThroughInlines_FallsBackToTheFilterText()
	{
#if AVALONIAEDIT
		var contentBlock = new TextBlock();
		contentBlock.Inlines!.Add(new Run("a very long item name"));

		var richItem = new RichContentCompletionData(filterText: "a", content: contentBlock);
#else
		var richItem = new RichContentCompletionData(filterText: "a", content: new TextBlock { Inlines = { new Run("a very long item name") } });
#endif
		var mediumItem = new StubCompletionData("medium length");

		ICompletionData[] selected = CompletionWindowSizing.SelectWidestItems([richItem, mediumItem], getDisplayInfo: null, maxCount: 1);

		// A text block whose text lives in Inlines reports an empty Text, so the ranking uses the one-character filter text.
		CollectionAssert.AreEqual(new ICompletionData[] { mediumItem }, selected);
	}

	[TestMethod]
	public void SelectWidestItems_NonTextContent_FallsBackToTheFilterText()
	{
		var richItem = new RichContentCompletionData(filterText: "a", content: new Border());
		var mediumItem = new StubCompletionData("medium length");

		ICompletionData[] selected = CompletionWindowSizing.SelectWidestItems([richItem, mediumItem], getDisplayInfo: null, maxCount: 1);

		// An arbitrary element cannot be read as text, so the ranking uses the one-character filter text.
		CollectionAssert.AreEqual(new ICompletionData[] { mediumItem }, selected);
	}

	[TestMethod]
	public void SelectWidestItems_ThousandsOfItems_ReadsEachItemOnce()
	{
		ReadCountingCompletionData[] items = [.. Enumerable.Range(0, 5000).Select(index => new ReadCountingCompletionData($"item{index}"))];

		ICompletionData[] selected = CompletionWindowSizing.SelectWidestItems(items, getDisplayInfo: null);

		Assert.HasCount(CompletionWindowSizing.MaxMeasuredItemCount, selected);
		Assert.IsTrue(items.All(item => item.ContentReadCount == 1), "Ranking reads the displayed content of every item exactly once.");
	}

	[TestMethod]
	public void ClampWidth_BelowTheMinimum_ReturnsTheMinimum()
	{
		CompletionWindowOptions options = CompletionWindowOptions.Default with { MinWidth = 200.0, MaxWidth = 400.0 };
		Assert.AreEqual(200.0, CompletionWindowSizing.ClampWidth(120.0, options));
	}

	[TestMethod]
	public void ClampWidth_AboveTheMaximum_ReturnsTheMaximum()
	{
		CompletionWindowOptions options = CompletionWindowOptions.Default with { MinWidth = 200.0, MaxWidth = 400.0 };
		Assert.AreEqual(400.0, CompletionWindowSizing.ClampWidth(650.0, options));
	}

	[TestMethod]
	public void ClampWidth_WithinTheLimits_ReturnsTheMeasuredWidth()
	{
		CompletionWindowOptions options = CompletionWindowOptions.Default with { MinWidth = 200.0, MaxWidth = 400.0 };
		Assert.AreEqual(333.5, CompletionWindowSizing.ClampWidth(333.5, options));
	}

	private static (TextArea TextArea, HostWindow HostWindow) CreateHostedTextArea()
	{
		// The measured widths depend on the font, so the design font is pinned before the window is shown to
		// keep them deterministic across machines and DPI settings.
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(configureEditor: static editor => TestHost.PinDesignFontSize(editor));
		return (editor.TextArea, hostWindow);
	}

	/// <summary>
	/// Supplies a completion item whose displayed content is an arbitrary element, for ranking tests that exercise the rich-content fallback.
	/// </summary>
	private sealed class RichContentCompletionData(string filterText, object content) : ICompletionData
	{
#if AVALONIAEDIT
		public IImage? Image => null;
#else
		public ImageSource? Image => null;
#endif

		public string Text => filterText;

		public object Content => content;

#if AVALONIAEDIT
		public object? Description => null;
#else
		public object Description => null!;
#endif

		public double Priority => 0.0;

		public void Complete(TextArea textArea, ISegment completionSegment, EventArgs insertionRequestEventArgs) =>
			throw new NotSupportedException("Completion insertion is not exercised by these tests.");
	}

	/// <summary>Supplies a completion item that counts how often its displayed content and its image are read.</summary>
	private sealed class ReadCountingCompletionData(string text) : ICompletionData
	{
		public int ContentReadCount { get; private set; }

		public int ImageReadCount { get; private set; }

#if AVALONIAEDIT
		public IImage? Image
#else
		public ImageSource? Image
#endif
		{
			get
			{
				ImageReadCount++;
				return null;
			}
		}

		public string Text => text;

		public object Content
		{
			get
			{
				ContentReadCount++;
				return text;
			}
		}

#if AVALONIAEDIT
		public object? Description => null;
#else
		public object Description => null!;
#endif

		public double Priority => 0.0;

		public void Complete(TextArea textArea, ISegment completionSegment, EventArgs insertionRequestEventArgs) =>
			throw new NotSupportedException("Completion insertion is not exercised by these tests.");
	}
}
