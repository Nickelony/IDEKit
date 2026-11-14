#if AVALONIAEDIT
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Editing;
using Avalonia.Styling;
using Nickelony.CodeKit.Editor.Avalonia.Gutter;
using Brush = Avalonia.Media.IBrush;
using EngineElement = Avalonia.Controls.Control;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.Editor.Wpf.Gutter;
using Nickelony.CodeKit.Editor.Wpf.Themes;
using EngineElement = System.Windows.UIElement;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIAEDIT

/// <summary>
/// Covers the gutter call: the margins it replaces, and the shape it keeps while the engine and the host change the list of margins.
/// </summary>
[STATestClass]
public sealed class EditorGutterTests
{
	private static TextEditor CreateEditor(bool showLineNumbers = true)
	{
		TextEditor editor = TestHost.CreateEditor("first\nsecond\nthird");

		editor.ShowLineNumbers = showLineNumbers;

		return editor;
	}

	private static Color ColorOf(Brush brush) =>
#if AVALONIAEDIT
		((ISolidColorBrush)brush).Color;
#else
		((SolidColorBrush)brush).Color;
#endif

	private static void Settle(TextEditor editor) => TestHost.PumpDispatcher(editor.Dispatcher, DispatcherPriority.Background);

	private static EngineElement[] Margins(TextEditor editor) => [.. editor.TextArea.LeftMargins];

	private static int IndexOfLineNumbers(TextEditor editor) => Array.FindIndex(Margins(editor), margin => margin is LineNumberMargin);

	private static EngineElement NewMargin() => new Border { Width = 5.0 };

#if AVALONIAEDIT
	private static Thickness MarginOf(EngineElement element) => element.Margin;
#else
	private static Thickness MarginOf(EngineElement element) => ((FrameworkElement)element).Margin;
#endif // AVALONIAEDIT

	[TestMethod]
	public void Apply_ReplacesTheLineNumberMarginAndTheDottedLine_AndPadsTheNumbers()
	{
		TextEditor editor = CreateEditor();

		EditorGutter.Apply(editor);

		EngineElement[] margins = Margins(editor);

		Assert.HasCount(1, margins.OfType<LineNumberMargin>().ToArray());
		Assert.IsInstanceOfType<ActiveLineNumberMargin>(margins[0]);
		Assert.IsFalse(margins.Any(margin => DottedLineMargin.IsDottedLineMargin(margin)));

		Assert.AreEqual(10.0, MarginOf(margins[0]).Left);
		Assert.AreEqual(6.0, MarginOf(margins[0]).Right);

		var spacer = (Border)margins[^1];

		Assert.AreEqual(8.0, spacer.Width);
		Assert.HasCount(2, margins);
	}

	[TestMethod]
	public void Apply_WithTheOptionsOfAHost_UsesThem()
	{
		TextEditor editor = CreateEditor();

		EditorGutter.Apply(editor, new EditorGutterOptions { LineNumberLeftPadding = 3.0, LineNumberRightPadding = 4.0, TextPadding = 12.0 });

		EngineElement[] margins = Margins(editor);

		Assert.AreEqual(3.0, MarginOf(margins[0]).Left);
		Assert.AreEqual(4.0, MarginOf(margins[0]).Right);
		Assert.AreEqual(12.0, ((Border)margins[^1]).Width);
	}

	[TestMethod]
	public void Apply_WithKeepSeparator_LeavesTheDottedLineOfTheEngine()
	{
		TextEditor editor = CreateEditor();

		EditorGutter.Apply(editor, new EditorGutterOptions { KeepSeparator = true });

		Assert.HasCount(1, Margins(editor).Where(margin => DottedLineMargin.IsDottedLineMargin(margin)).ToArray());
		Assert.IsInstanceOfType<Border>(Margins(editor)[^1]);
	}

	[TestMethod]
	public void Apply_WithATextPaddingOfZero_AddsNoSpacer()
	{
		TextEditor editor = CreateEditor();

		EditorGutter.Apply(editor, new EditorGutterOptions { TextPadding = 0.0 });

		Assert.IsEmpty(Margins(editor).OfType<Border>().ToArray());
	}

	[TestMethod]
	public void Apply_WithoutLineNumbers_AddsOnlyThePadding()
	{
		TextEditor editor = CreateEditor(showLineNumbers: false);

		EditorGutter.Apply(editor);

		Assert.HasCount(1, Margins(editor));
		Assert.IsInstanceOfType<Border>(Margins(editor)[0]);
	}

	[TestMethod]
	public void ShowLineNumbers_TurnedOnAfterApply_GivesTheNewMarginsTheSpacing()
	{
		TextEditor editor = CreateEditor(showLineNumbers: false);

		EditorGutter.Apply(editor);

		editor.ShowLineNumbers = true;
		Settle(editor);

		EngineElement[] margins = Margins(editor);

		Assert.HasCount(2, margins);
		Assert.IsInstanceOfType<ActiveLineNumberMargin>(margins[0]);
		Assert.IsInstanceOfType<Border>(margins[1]);
		Assert.AreEqual(10.0, MarginOf(margins[0]).Left);
	}

	[TestMethod]
	public void ShowLineNumbers_ToggledSeveralTimes_KeepsOneLineNumberMarginAndNoSeparator()
	{
		TextEditor editor = CreateEditor();

		EditorGutter.Apply(editor);

		for (int round = 0; round < 3; round++)
		{
			editor.ShowLineNumbers = false;
			Settle(editor);

			Assert.IsEmpty(Margins(editor).OfType<LineNumberMargin>().ToArray());
			Assert.HasCount(1, Margins(editor));

			editor.ShowLineNumbers = true;
			Settle(editor);

			EngineElement[] margins = Margins(editor);

			Assert.HasCount(1, margins.OfType<ActiveLineNumberMargin>().ToArray());
			Assert.HasCount(1, margins.OfType<LineNumberMargin>().ToArray());
			Assert.IsFalse(margins.Any(margin => DottedLineMargin.IsDottedLineMargin(margin)));
			Assert.IsInstanceOfType<Border>(margins[^1]);
		}
	}

	[TestMethod]
	public void ShowLineNumbers_TurnedOnAfterApply_DoesNotChangeTheListInsideItsOwnEvent()
	{
		TextEditor editor = CreateEditor(showLineNumbers: false);

		EditorGutter.Apply(editor);

		// The text area and the gutter both listen, so a change inside the event would be refused by the list.
		editor.ShowLineNumbers = true;

		Assert.IsInstanceOfType<LineNumberMargin>(Margins(editor)[0]);
		Assert.IsNotInstanceOfType<ActiveLineNumberMargin>(Margins(editor)[0]);

		Settle(editor);

		Assert.IsInstanceOfType<ActiveLineNumberMargin>(Margins(editor)[0]);
	}

	[TestMethod]
	public void AMarginThatJoinsLater_IsPlacedBeforeTheSpacer()
	{
		TextEditor editor = CreateEditor();

		EditorGutter.Apply(editor);

		EngineElement joined = NewMargin();

		editor.TextArea.LeftMargins.Add(joined);
		Settle(editor);

		EngineElement[] margins = Margins(editor);

		Assert.AreEqual(margins.Length - 2, Array.IndexOf(margins, joined));
		Assert.IsInstanceOfType<Border>(margins[^1]);
		Assert.AreNotSame(joined, margins[^1]);
	}

	[TestMethod]
	public void TheLineNumberMargin_KeepsTheIndexAtWhichTheEngineAndTheHostPlacedIt()
	{
		TextEditor editor = CreateEditor();

		// A host that keeps its markers at the front of the gutter.
		EngineElement changeMarker = NewMargin();
		EngineElement bookmarks = NewMargin();

		editor.TextArea.LeftMargins.Insert(0, changeMarker);
		editor.TextArea.LeftMargins.Insert(1, bookmarks);

		EditorGutter.Apply(editor);

		Assert.AreEqual(2, IndexOfLineNumbers(editor));
		Assert.AreSame(changeMarker, Margins(editor)[0]);
		Assert.AreSame(bookmarks, Margins(editor)[1]);

		editor.ShowLineNumbers = false;
		editor.ShowLineNumbers = true;

		// The engine puts the new margins at the front, and the host moves its markers back to indexes 0 and 1 as it does for each toggle.
		editor.TextArea.LeftMargins.Remove(changeMarker);
		editor.TextArea.LeftMargins.Insert(0, changeMarker);
		editor.TextArea.LeftMargins.Remove(bookmarks);
		editor.TextArea.LeftMargins.Insert(1, bookmarks);

		Settle(editor);

		Assert.AreSame(changeMarker, Margins(editor)[0]);
		Assert.AreSame(bookmarks, Margins(editor)[1]);
		Assert.IsInstanceOfType<ActiveLineNumberMargin>(Margins(editor)[2]);
		Assert.IsInstanceOfType<Border>(Margins(editor)[^1]);
		Assert.HasCount(4, Margins(editor));
	}

	[TestMethod]
	public void Apply_Twice_ReplacesTheEarlierApplication()
	{
		TextEditor editor = CreateEditor();

		EditorGutter.Apply(editor, new EditorGutterOptions { TextPadding = 20.0 });
		EditorGutter.Apply(editor, new EditorGutterOptions { TextPadding = 4.0 });

		Settle(editor);

		EngineElement[] margins = Margins(editor);

		Assert.HasCount(1, margins.OfType<ActiveLineNumberMargin>().ToArray());
		Assert.HasCount(1, margins.OfType<Border>().ToArray());
		Assert.AreEqual(4.0, ((Border)margins[^1]).Width);
	}

	[TestMethod]
	public void Dispose_PutsTheMarginsOfTheEngineBack_AndLaterTogglesAreLeftAlone()
	{
		TextEditor editor = CreateEditor();

		IDisposable gutter = EditorGutter.Apply(editor);

		gutter.Dispose();

		EngineElement[] margins = Margins(editor);

		Assert.HasCount(2, margins);
		Assert.IsInstanceOfType<LineNumberMargin>(margins[0]);
		Assert.IsNotInstanceOfType<ActiveLineNumberMargin>(margins[0]);
		Assert.IsTrue(DottedLineMargin.IsDottedLineMargin(margins[1]));

		editor.ShowLineNumbers = false;
		editor.ShowLineNumbers = true;

		Settle(editor);

		Assert.IsNotInstanceOfType<ActiveLineNumberMargin>(Margins(editor)[0]);
		Assert.HasCount(2, Margins(editor));
	}

	[TestMethod]
	public void Dispose_WithKeepSeparator_LeavesOneDottedLine()
	{
		TextEditor editor = CreateEditor();

		IDisposable gutter = EditorGutter.Apply(editor, new EditorGutterOptions { KeepSeparator = true });

		gutter.Dispose();

		Assert.HasCount(1, Margins(editor).Where(margin => DottedLineMargin.IsDottedLineMargin(margin)).ToArray());
	}

	[TestMethod]
	public void Dispose_Twice_IsHarmless()
	{
		TextEditor editor = CreateEditor();

		IDisposable gutter = EditorGutter.Apply(editor);

		gutter.Dispose();
		gutter.Dispose();

		Assert.HasCount(2, Margins(editor));
	}

	[TestMethod]
	public void Apply_AfterDispose_ShapesTheGutterAgain()
	{
		TextEditor editor = CreateEditor();

		EditorGutter.Apply(editor).Dispose();
		EditorGutter.Apply(editor);

		EngineElement[] margins = Margins(editor);

		Assert.HasCount(1, margins.OfType<ActiveLineNumberMargin>().ToArray());
		Assert.IsInstanceOfType<Border>(margins[^1]);
	}

	[TestMethod]
	public void Apply_WithANullEditor_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => EditorGutter.Apply(null!));

	[TestMethod]
	public void Options_WithANegativeOrNonFinitePadding_Throw()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new EditorGutterOptions { LineNumberLeftPadding = -1.0 });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new EditorGutterOptions { LineNumberRightPadding = double.NaN });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new EditorGutterOptions { TextPadding = double.PositiveInfinity });
	}

	[TestMethod]
	public void Options_Default_HoldsTheDocumentedSpacing()
	{
		Assert.AreEqual(10.0, EditorGutterOptions.Default.LineNumberLeftPadding);
		Assert.AreEqual(6.0, EditorGutterOptions.Default.LineNumberRightPadding);
		Assert.AreEqual(8.0, EditorGutterOptions.Default.TextPadding);
		Assert.IsFalse(EditorGutterOptions.Default.KeepSeparator);
	}

	// The line number margin takes its color from the editor, as the margin of the engine does, so a style that colors the numbers reaches the new margin.
	[TestMethod]
#if !AVALONIAEDIT
	[TestCategory(TestCategories.InteractiveWindow)]
#endif
	public void TheLineNumberMargin_TakesTheColorTheEditorHoldsForLineNumbers()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("first\nsecond\nthird", editor => editor.ShowLineNumbers = true);
		using HostWindow _ = hostWindow;

		Brush numbers = new SolidColorBrush(Color.FromRgb(0x12, 0x34, 0x56));
		editor.LineNumbersForeground = numbers;

		EditorGutter.Apply(editor);

		var margin = (ActiveLineNumberMargin)Margins(editor)[0];

		editor.TextArea.Caret.Line = 1;

		Assert.AreSame(numbers, margin.GetBrush(lineNumber: 2));
	}

	[TestMethod]
#if !AVALONIAEDIT
	[TestCategory(TestCategories.InteractiveWindow)]
#endif
	public void TheLineNumberOfTheCaretLine_TakesTheKeyOfTheCaretLine_AndFollowsTheVariant()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("first\nsecond\nthird", editor => editor.ShowLineNumbers = true);
		using HostWindow _ = hostWindow;

		EditorGutter.Apply(editor);
		Settle(editor);

		var margin = (ActiveLineNumberMargin)Margins(editor)[0];

		editor.TextArea.Caret.Line = 2;

		Assert.AreEqual(Color.FromRgb(0x17, 0x11, 0x84), ColorOf(margin.GetBrush(lineNumber: 2)));
		Assert.AreNotEqual(Color.FromRgb(0x17, 0x11, 0x84), ColorOf(margin.GetBrush(lineNumber: 1)));

#if AVALONIAEDIT
		hostWindow.RequestedThemeVariant = ThemeVariant.Dark;
		TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);
#else
		hostWindow.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = EditorResourceKeys.DarkThemeUri });
		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);
#endif

		Assert.AreEqual(Color.FromRgb(0xCC, 0xCC, 0xCC), ColorOf(margin.GetBrush(lineNumber: 2)));
	}

	[TestMethod]
#if !AVALONIAEDIT
	[TestCategory(TestCategories.InteractiveWindow)]
#endif
	public void TheLineNumberOfTheCaretLine_WithAThemeColor_TakesTheThemeColor()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("first\nsecond\nthird", editor => editor.ShowLineNumbers = true);
		using HostWindow _ = hostWindow;

		Brush active = new SolidColorBrush(Color.FromRgb(0xAB, 0xCD, 0xEF));
		hostWindow.Resources[EditorResourceKeys.EditorSurfaceLineNumbersForegroundActive] = active;

		EditorGutter.Apply(editor);
		Settle(editor);

		var margin = (ActiveLineNumberMargin)Margins(editor)[0];

		editor.TextArea.Caret.Line = 3;

		Assert.AreSame(active, margin.GetBrush(lineNumber: 3));
	}

#if !AVALONIAEDIT
	// A render of the hosted editor: the numbers start right of their left padding, and the number of the caret line is darker than the others.
	[TestMethod]
	[TestCategory(TestCategories.InteractiveWindow)]
	public void TheLineNumbers_AreDrawnRightOfTheirPadding_AndTheCaretLineInTheStrongerColor()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(
			"first\nsecond\nthird",

			editor =>
			{
				editor.ShowLineNumbers = true;
				editor.FontSize = 14.0;
				editor.Background = Brushes.White;
				editor.Foreground = Brushes.Black;
				editor.LineNumbersForeground = Brushes.LightGray;
			}
		);

		using HostWindow _ = hostWindow;

		EditorGutter.Apply(editor);
		Settle(editor);

		editor.TextArea.Caret.Line = 2;
		Settle(editor);

		BitmapSource bitmap = TestBitmapRendering.PumpAndRender(editor);
		double lineHeight = editor.TextArea.TextView.DefaultLineHeight;

		int gutterWidth = (int)editor.TextArea.TextView.TranslatePoint(new Point(0, 0), editor).X;

		(int leftmost, int darkest) = InkOfLine(bitmap, gutterWidth, top: 0, bottom: (int)lineHeight);
		(int unusedLeftmost, int darkestOfCaretLine) = InkOfLine(bitmap, gutterWidth, top: (int)lineHeight, bottom: (int)(2 * lineHeight));

		Assert.IsGreaterThanOrEqualTo(10, leftmost);
		Assert.IsLessThan(40, leftmost);
		Assert.IsLessThan(darkest - 60, darkestOfCaretLine);
	}

	// A line that is taller than its font gets the extra height above the text, so the numbers must move with it to stay on the baseline of the text.
	[TestMethod]
	[TestCategory(TestCategories.InteractiveWindow)]
	public void TheLineNumbers_ShareTheBaselineOfTheText_WhenTheLinesAreTallerThanTheirFont()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(
			"first\nsecond\nthird",

			editor =>
			{
				editor.ShowLineNumbers = true;
				editor.FontSize = 14.0;
				editor.FontFamily = new FontFamily("Consolas");
				editor.Background = Brushes.White;
				editor.Foreground = Brushes.Black;
				editor.LineNumbersForeground = Brushes.Black;
			}
		);

		using HostWindow _ = hostWindow;

		EditorSurface.SetLineHeightRatio(editor, 2.0);
		EditorGutter.Apply(editor);
		Settle(editor);

		BitmapSource bitmap = TestBitmapRendering.PumpAndRender(editor);
		double lineHeight = editor.TextArea.TextView.DefaultLineHeight;
		int gutterWidth = (int)editor.TextArea.TextView.TranslatePoint(new Point(0, 0), editor).X;

		int numberBottom = LowestInkRow(bitmap, left: 0, right: gutterWidth, top: 0, bottom: (int)lineHeight);
		int textBottom = LowestInkRow(bitmap, left: gutterWidth, right: gutterWidth + 60, top: 0, bottom: (int)lineHeight);

		Assert.AreEqual(textBottom, numberBottom, 1.0);
		Assert.IsGreaterThan(lineHeight / 2.0, numberBottom);
	}

	private static int LowestInkRow(BitmapSource bitmap, int left, int right, int top, int bottom)
	{
		byte[] pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];

		bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);

		int lowest = -1;

		for (int y = top; y < bottom; y++)
		{
			for (int x = left; x < right; x++)
			{
				int offset = ((y * bitmap.PixelWidth) + x) * 4;

				if ((pixels[offset] + pixels[offset + 1] + pixels[offset + 2]) / 3 < 160)
					lowest = y;
			}
		}

		return lowest;
	}

	// The leftmost column with ink in the gutter, and the lowest brightness of the ink, within the rows of one line.
	private static (int Leftmost, int Darkest) InkOfLine(BitmapSource bitmap, int width, int top, int bottom)
	{
		byte[] pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];

		bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);

		int leftmost = int.MaxValue;
		int darkest = 255;

		for (int y = top; y < bottom; y++)
		{
			for (int x = 0; x < width; x++)
			{
				int offset = ((y * bitmap.PixelWidth) + x) * 4;
				int brightness = (pixels[offset] + pixels[offset + 1] + pixels[offset + 2]) / 3;

				if (brightness > 250)
					continue;

				leftmost = Math.Min(leftmost, x);
				darkest = Math.Min(darkest, brightness);
			}
		}

		return (leftmost, darkest);
	}
#endif // !AVALONIAEDIT
}
