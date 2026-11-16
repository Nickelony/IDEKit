using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
#if AVALONIA
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionPresenterTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionPresenterTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

public sealed partial class CompletionPopupSizingTests
{
	[TestMethod]
	public void Apply_LongerItemText_SetsAWiderPopup()
	{
		(TextArea textArea, HostWindow hostWindow) = CreateHostedTextArea();

		using (hostWindow)
		{
			CompletionPopupOptions options = CompletionPopupOptions.Default with { MinWidth = 1.0 };

			double shortWidth = ApplyAndGetWidth(textArea, options, [new StubCompletionData("a")]);
			double longWidth = ApplyAndGetWidth(textArea, options, [new StubCompletionData("a very long item name")]);

			Assert.IsGreaterThan(shortWidth, longWidth);
		}
	}

	[TestMethod]
	public void Apply_LargerFontOfThePopup_SetsAWiderPopup()
	{
		(TextArea textArea, HostWindow hostWindow) = CreateHostedTextArea();

		using (hostWindow)
		{
			CompletionPopupOptions options = CompletionPopupOptions.Default with { MinWidth = 1.0 };
			ICompletionData[] items = [new StubCompletionData("a very long item name")];

			double defaultFontWidth = ApplyAndGetWidth(textArea, options, items);
			double largerFontWidth = ApplyAndGetWidth(textArea, options, items, configurePopup: window => SetFontSize(window, 30.0));

			// The width follows the font that the window shows its items in, not the font of the editor.
			Assert.IsGreaterThan(defaultFontWidth, largerFontWidth);
		}
	}

	[TestMethod]
	public void Apply_HostItemTemplate_SizesThePopupForTheTemplate()
	{
		(TextArea textArea, HostWindow hostWindow) = CreateHostedTextArea();

		using (hostWindow)
		{
			CompletionPopupOptions options = CompletionPopupOptions.Default with { MinWidth = 1.0 };

			ICompletionData[] items = [new StubCompletionData("a")];

			double width = ApplyAndGetWidth(textArea, options, items, configurePopup: window => SetFixedWidthItemTemplate(window, 500.0));

			// The item template alone is 500 wide whatever the label, and the chrome of the window comes on top of it.
			Assert.IsGreaterThanOrEqualTo(500.0, width);
			Assert.IsLessThan(540.0, width);
		}
	}

	[TestMethod]
	public void Apply_ItemWiderThanTheMaximumWidth_UsesTheMaximumWidth()
	{
		(TextArea textArea, HostWindow hostWindow) = CreateHostedTextArea();

		using (hostWindow)
		{
			CompletionPopupOptions options = CompletionPopupOptions.Default with { MinWidth = 1.0, MaxWidth = 150.0 };

			double width = ApplyAndGetWidth(textArea, options, [new StubCompletionData(new string('m', 60))]);

			Assert.AreEqual(150.0, width);
		}
	}

	[TestMethod]
	public void Apply_ItemsNarrowerThanTheMinimumWidth_UsesTheMinimumWidth()
	{
		(TextArea textArea, HostWindow hostWindow) = CreateHostedTextArea();

		using (hostWindow)
		{
			double width = ApplyAndGetWidth(textArea, CompletionPopupOptions.Default, [new StubCompletionData("a")]);
			Assert.AreEqual(CompletionPopupOptions.Default.MinWidth, width);
		}
	}

	[TestMethod]
	public void Apply_WidestItemBeyondTheFirstPage_SizesThePopup()
	{
		(TextArea textArea, HostWindow hostWindow) = CreateHostedTextArea();

		using (hostWindow)
		{
			CompletionPopupOptions options = CompletionPopupOptions.Default with { MinWidth = 1.0 };

			StubCompletionData[] shortItems = [.. Enumerable.Range(0, 300).Select(index => new StubCompletionData($"item{index}"))];
			ICompletionData[] withLongItem = [.. shortItems];

			withLongItem[250] = new StubCompletionData("an item far below the first page with a very long name");

			double shortWidth = ApplyAndGetWidth(textArea, options, shortItems);
			double longWidth = ApplyAndGetWidth(textArea, options, withLongItem);

			// A virtualized list realizes only the first rows, so the measurement has to reach the long item by its own means.
			Assert.IsGreaterThan(shortWidth + 40.0, longWidth);
		}
	}

	[TestMethod]
	public void Apply_ThousandsOfItems_LaysOutNoMoreThanTheMeasuredItemLimit()
	{
		(TextArea textArea, HostWindow hostWindow) = CreateHostedTextArea();

		using (hostWindow)
		{
			ReadCountingCompletionData[] items = [.. Enumerable.Range(0, 5000).Select(index => new ReadCountingCompletionData($"item{index}"))];

			ApplyAndGetWidth(textArea, CompletionPopupOptions.Default, items);

			int laidOut = items.Count(item => item.ImageReadCount > 0);

			// The item template reads the image of every item that it lays out.
			Assert.IsGreaterThan(0, laidOut);
			Assert.IsLessThanOrEqualTo(CompletionPopupSizing.MaxMeasuredItemCount, laidOut);
		}
	}

	[TestMethod]
	[TestCategory(TestCategories.Performance)]
	public void Apply_ThousandsOfItems_CostsAboutAsMuchAsTheMeasuredItemLimit()
	{
		(TextArea textArea, HostWindow hostWindow) = CreateHostedTextArea();

		using (hostWindow)
		{
			CompletionPopupOptions options = CompletionPopupOptions.Default;

			ICompletionData[] limitItems =
			[
				.. Enumerable.Range(0, CompletionPopupSizing.MaxMeasuredItemCount).Select(index => new StubCompletionData($"item{index}")),
			];

			ICompletionData[] manyItems = [.. Enumerable.Range(0, 5000).Select(index => new StubCompletionData($"item{index}"))];

			TestMeasurements.AssertScalingBound(
				smallerWorkload: () => ApplyAndGetWidth(textArea, options, limitItems),
				largerWorkload: () => ApplyAndGetWidth(textArea, options, manyItems),
				failureMessageFormat: "Sizing 5000 items took {0}, against {1} for the measured item limit; the cost must not grow with the item count."
			);
		}
	}

	private static double ApplyAndGetWidth(
		TextArea textArea,
		CompletionPopupOptions options,
		ICompletionData[] items,
		Action<CompletionPopup>? configurePopup = null
	)
	{
		var window = new CompletionPopup(textArea);

		try
		{
			configurePopup?.Invoke(window);

			new CompletionPopupSizeApplier(textArea, getDisplayInfo: null, options).Apply(window, items);

			return GetFrameElement(window).Width;
		}
		finally
		{
			window.Close();
		}
	}
}
