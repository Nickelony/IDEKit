#if AVALONIAEDIT
using Avalonia;
using Avalonia.Controls.Primitives;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionWindowTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionWindowTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIAEDIT

/// <summary>Covers the completion seam members that both bindings declare: the activation policy, the window width, and the width measurement.</summary>
[STATestClass]
#if !AVALONIAEDIT
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class CompletionSeamTests
{
	[TestMethod]
	public void EnsureNonActivatable_CalledTwiceBeforeShow_LeavesTheWindowOpenAndClosable()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("sample");

		using (hostWindow)
		{
			var completionWindow = new CompletionWindow(editor.TextArea);

			// Calling twice must stay harmless: the WPF hook installs once, and the Avalonia popup needs no hook.
			CompletionSeam.EnsureNonActivatable(completionWindow);
			CompletionSeam.EnsureNonActivatable(completionWindow);

			completionWindow.Show();

			try
			{
				Assert.IsTrue(IsShown(completionWindow));
			}
			finally
			{
				completionWindow.Close();
			}
		}
	}

	[TestMethod]
	public void CreateWindow_AppliesTheThemeAndTheHeightCapToTheElementThatDrawsTheFrame()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("sample");

		using (hostWindow)
		{
			CompletionWindowTheme theme = CompletionWindowTheme.Default with { BorderThickness = 3.0 };

			CompletionWindow completionWindow = CompletionSeam.CreateWindow(editor.TextArea, theme, maxHeight: 123.0);

			var frame = GetFrameElement(completionWindow);

			Assert.AreEqual(123.0, frame.MaxHeight);
			Assert.AreEqual(new Thickness(3.0), frame.BorderThickness);
			Assert.AreSame(theme.Background, frame.Background);
		}
	}

	[TestMethod]
	public void SetContentWidth_SizesTheElementThatDrawsTheContent()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("sample");

		using (hostWindow)
		{
			var completionWindow = new CompletionWindow(editor.TextArea);

			CompletionSeam.SetContentWidth(completionWindow, 222.0);

			Assert.AreEqual(222.0, GetFrameElement(completionWindow).Width);
		}
	}

	[TestMethod]
	public void MeasureRequiredWidth_LongerItem_MeasuresWider()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(configureEditor: static editor => TestHost.PinDesignFontSize(editor));

		using (hostWindow)
		{
			TextArea textArea = editor.TextArea;
			var window = new CompletionWindow(textArea);

			double shortWidth = MeasureWidth(window, textArea, [new StubCompletionData("ab")]);
			double longWidth = MeasureWidth(window, textArea, [new StubCompletionData("abababab")]);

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
			var window = new CompletionWindow(textArea);
			StubCompletionData[] items = [new("ab"), new("abababab")];

			double first = MeasureWidth(window, textArea, items);
			double second = MeasureWidth(window, textArea, items);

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
			var window = new CompletionWindow(textArea);
			StubCompletionData[] items = [.. Enumerable.Range(0, 30).Select(_ => new StubCompletionData("item"))];

			double tall = MeasureWidth(window, textArea, items, maxHeight: 1000.0);
			double capped = MeasureWidth(window, textArea, items, maxHeight: 100.0);

			Assert.IsGreaterThanOrEqualTo(tall, capped);
		}
	}
#if AVALONIAEDIT

	[TestMethod]
	public void MeasureRequiredWidth_Avalonia_LeavesTheOverlayLayerAsItFoundIt()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor();

		using (hostWindow)
		{
			TextArea textArea = editor.TextArea;
			var window = new CompletionWindow(textArea);

			OverlayLayer overlayLayer = OverlayLayer.GetOverlayLayer(textArea) ?? throw new InvalidOperationException("The editor has no overlay layer.");
			int childCount = overlayLayer.Children.Count;

			MeasureWidth(window, textArea, [new StubCompletionData("item")]);

			Assert.HasCount(childCount, overlayLayer.Children);
		}
	}

	[TestMethod]
	public void MeasureRequiredWidth_Avalonia_TextAreaOutsideAVisualTree_ReportsZero()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor();

		using (hostWindow)
		{
			var window = new CompletionWindow(editor.TextArea);
			TextArea detachedTextArea = TestHost.CreateEditor("detached").TextArea;

			// A list lays out its items only while it is attached, and a detached text area has no overlay layer to host the probe.
			double width = MeasureWidth(window, detachedTextArea, [new StubCompletionData("item")]);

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
			var window = new CompletionWindow(textArea);
			StubCompletionData[] items = [.. Enumerable.Range(0, 30).Select(_ => new StubCompletionData("item"))];

			double tall = MeasureWidth(window, textArea, items, maxHeight: 1000.0);
			double capped = MeasureWidth(window, textArea, items, maxHeight: 100.0);

			// The tall list needs no scroll bar and the capped list does, so the difference is the room the scroll bar takes.
			Assert.AreEqual(SystemParameters.VerticalScrollBarWidth, capped - tall, 0.5);
		}
	}
#endif // AVALONIAEDIT

	private static double MeasureWidth(CompletionWindow window, TextArea textArea, IReadOnlyList<ICompletionData> items, double maxHeight = 300.0) =>
		CompletionSeam.MeasureRequiredWidth(window, textArea, items, maxHeight);
}
