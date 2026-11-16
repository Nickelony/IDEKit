#if AVALONIA
using Avalonia;
using Avalonia.Controls.Primitives;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionPresenterTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionPresenterTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the completion seam members that the bindings declare: the activation policy, the popup width,
/// and the width measurement.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class CompletionSeamTests
{
	[TestMethod]
	public void CreatePopup_AppliesTheKeyedLookAndTheHeightCapToTheElementThatDrawsTheFrame()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("sample");

		using (hostWindow)
		{
			CompletionPopup completionPopup = CompletionSeam.CreatePopup(editor.TextArea, maxHeight: 123.0);

			var frame = GetFrameElement(completionPopup);

			Assert.AreEqual(123.0, frame.MaxHeight);
#if AVALONIA
			Assert.IsTrue(frame.Classes.Contains(LanguageFeaturesResourceKeys.CompletionPresenterPopupStyleClass));
#else
			Assert.IsNotNull(frame.Style);
			Assert.AreEqual(new Thickness(1.0), frame.BorderThickness);
#endif
		}
	}

	[TestMethod]
	public void SetContentWidth_SizesTheElementThatDrawsTheContent()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("sample");

		using (hostWindow)
		{
			var completionPopup = new CompletionPopup(editor.TextArea);

			CompletionSeam.SetContentWidth(completionPopup, 222.0);

			Assert.AreEqual(222.0, GetFrameElement(completionPopup).Width);
		}
	}

	[TestMethod]
	public void MeasureRequiredWidth_LongerItem_MeasuresWider()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(configureEditor: static editor => TestHost.PinDesignFontSize(editor));

		using (hostWindow)
		{
			TextArea textArea = editor.TextArea;
			var popup = new CompletionPopup(textArea);

			double shortWidth = MeasureWidth(popup, textArea, [new StubCompletionData("ab")]);
			double longWidth = MeasureWidth(popup, textArea, [new StubCompletionData("abababab")]);

			Assert.IsGreaterThan(0.0, shortWidth);
			Assert.IsGreaterThan(shortWidth, longWidth);
		}
	}

	[TestMethod]
	public void MeasureRequiredWidth_RepeatedWithTheSameItems_ReturnsTheSameWidth()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(configureEditor: static editor => TestHost.PinDesignFontSize(editor));

		using (hostWindow)
		{
			TextArea textArea = editor.TextArea;
			var popup = new CompletionPopup(textArea);
			StubCompletionData[] items = [new("ab"), new("abababab")];

			double first = MeasureWidth(popup, textArea, items);
			double second = MeasureWidth(popup, textArea, items);

			// The measurement keeps nothing of an earlier call, so the probe's state cannot leak into the next width.
			Assert.AreEqual(first, second);
		}
	}

	[TestMethod]
	public void MeasureRequiredWidth_HeightCapThatMakesTheListScroll_NeverMeasuresNarrower()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(configureEditor: static editor => TestHost.PinDesignFontSize(editor));

		using (hostWindow)
		{
			TextArea textArea = editor.TextArea;
			var popup = new CompletionPopup(textArea);
			StubCompletionData[] items = [.. Enumerable.Range(0, 30).Select(_ => new StubCompletionData("item"))];

			double tall = MeasureWidth(popup, textArea, items, maxHeight: 1000.0);
			double capped = MeasureWidth(popup, textArea, items, maxHeight: 100.0);

			Assert.IsGreaterThanOrEqualTo(tall, capped);
		}
	}
#if AVALONIA

	[TestMethod]
	public void MeasureRequiredWidth_Avalonia_LeavesTheOverlayLayerAsItFoundIt()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor();

		using (hostWindow)
		{
			TextArea textArea = editor.TextArea;
			var popup = new CompletionPopup(textArea);

			OverlayLayer overlayLayer =
				OverlayLayer.GetOverlayLayer(textArea) ?? throw new InvalidOperationException("The editor has no overlay layer.");

			int childCount = overlayLayer.Children.Count;

			MeasureWidth(popup, textArea, [new StubCompletionData("item")]);

			Assert.HasCount(childCount, overlayLayer.Children);
		}
	}

	[TestMethod]
	public void MeasureRequiredWidth_Avalonia_TextAreaOutsideAVisualTree_ReportsZero()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor();

		using (hostWindow)
		{
			var popup = new CompletionPopup(editor.TextArea);
			TextArea detachedTextArea = TestHost.CreateEditor("detached").TextArea;

			// A list lays out its items only while it is attached, and a detached text area has no overlay layer to host the probe.
			double width = MeasureWidth(popup, detachedTextArea, [new StubCompletionData("item")]);

			Assert.AreEqual(0.0, width);
		}
	}
#else

	[TestMethod]
	public void MeasureRequiredWidth_Wpf_ListThatScrolls_ReservesTheRoomOfTheScrollBar()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(configureEditor: static editor => TestHost.PinDesignFontSize(editor));

		using (hostWindow)
		{
			TextArea textArea = editor.TextArea;
			var popup = new CompletionPopup(textArea);
			StubCompletionData[] items = [.. Enumerable.Range(0, 30).Select(_ => new StubCompletionData("item"))];

			double tall = MeasureWidth(popup, textArea, items, maxHeight: 1000.0);
			double capped = MeasureWidth(popup, textArea, items, maxHeight: 100.0);

			// The tall list needs no scroll bar and the capped list does, so the difference is the room the scroll bar takes.
			Assert.AreEqual(SystemParameters.VerticalScrollBarWidth, capped - tall, 0.5);
		}
	}
#endif // AVALONIA

	private static double MeasureWidth(CompletionPopup popup, TextArea textArea, IReadOnlyList<ICompletionData> items, double maxHeight = 300.0) =>
		CompletionSeam.MeasureRequiredWidth(popup, textArea, items, maxHeight);
}
