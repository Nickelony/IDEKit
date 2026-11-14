#if AVALONIAEDIT
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.Themes;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.Themes;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIAEDIT

/// <summary>
/// Covers the style of the editor surface: the colors of an editor come from keys, and a switch of the variant restyles the editor.
/// </summary>
[STATestClass]
#if !AVALONIAEDIT
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class EditorSurfaceTests
{
	private static Color ColorOf(Brush? brush) =>
#if AVALONIAEDIT
		((ISolidColorBrush)brush!).Color;
#else
		((SolidColorBrush)brush!).Color;
#endif

	[TestMethod]
	public void ApplyStyle_GivesTheEditorItsTextAreaAndItsTextViewTheLightValuesOfTheKeys()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("a");
		using HostWindow _ = hostWindow;

		EditorSurface.ApplyStyle(editor);

		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(editor.Background));
		Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(editor.Foreground));
		Assert.AreEqual(Color.FromRgb(0x6E, 0x76, 0x81), ColorOf(editor.LineNumbersForeground));
		Assert.AreEqual(Color.FromRgb(0xAD, 0xD6, 0xFF), ColorOf(editor.TextArea.SelectionBrush));
		Assert.AreEqual(Color.FromRgb(0xF2, 0xF2, 0xF2), ColorOf(editor.TextArea.TextView.CurrentLineBackground));
	}

	[TestMethod]
	public void ApplyStyle_WithAKeyOverriddenOnTheWindow_ChangesTheEditor()
	{
		Brush background = new SolidColorBrush(Color.FromRgb(0x12, 0x34, 0x56));
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("a");

		using HostWindow _ = hostWindow;

		hostWindow.Resources[EditorResourceKeys.EditorSurfaceBackground] = background;
		EditorSurface.ApplyStyle(editor);

		Assert.AreSame(background, editor.Background);
	}

	[TestMethod]
	public void ApplyStyle_ThenASwitchToDark_RestylesTheEditorWithoutAnotherCall()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("a");
		using HostWindow _ = hostWindow;

		EditorSurface.ApplyStyle(editor);

		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(editor.Background));

#if AVALONIAEDIT
		hostWindow.RequestedThemeVariant = ThemeVariant.Dark;
		TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);
#else
		hostWindow.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = EditorResourceKeys.DarkThemeUri });
		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);
#endif

		Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(editor.Background));
		Assert.AreEqual(Color.FromRgb(0xD4, 0xD4, 0xD4), ColorOf(editor.Foreground));
		Assert.AreEqual(Color.FromRgb(0x26, 0x4F, 0x78), ColorOf(editor.TextArea.SelectionBrush));
	}

	[TestMethod]
	public void ApplyStyle_Twice_StylesTheEditorOnce()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("a");
		using HostWindow _ = hostWindow;

		EditorSurface.ApplyStyle(editor);
		EditorSurface.ApplyStyle(editor);

		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(editor.Background));
	}

	[TestMethod]
	public void ApplyStyle_ClearsTheSelectionForegroundAndTheSelectionBorderOfTheEngine()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("a");
		using HostWindow _ = hostWindow;

		EditorSurface.ApplyStyle(editor);

		// The engine paints selected text in the highlight-text color and outlines the selection, which is white text on the pale Light fill.
#if AVALONIAEDIT
		Assert.IsNull(editor.TextArea.SelectionForeground);
#else
		// Under high contrast WPF loads Classic.xaml, which paints the selected text in the system highlight-text color on an opaque fill.
		Assert.AreEqual(SystemParameters.HighContrast, editor.TextArea.SelectionForeground is not null);
#endif // AVALONIAEDIT
		Assert.IsNull(editor.TextArea.SelectionBorder);
	}

	[TestMethod]
	public void ApplyStyle_GivesTheSelectionItsCornerRadius_AndAKeyOverridesIt()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("a");
		using HostWindow _ = hostWindow;

		EditorSurface.ApplyStyle(editor);

		Assert.AreEqual(3.0, editor.TextArea.SelectionCornerRadius);

		hostWindow.Resources[EditorResourceKeys.EditorSurfaceSelectionRadius] = 6.0;

		Assert.AreEqual(6.0, editor.TextArea.SelectionCornerRadius);
	}

	[TestMethod]
	public void ApplyStyle_GivesTheCurrentLineABorder_ThatFollowsTheVariant()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("a");
		using HostWindow _ = hostWindow;

		EditorSurface.ApplyStyle(editor);

		var light = editor.TextArea.TextView.CurrentLineBorder;

		Assert.IsNotNull(light);
		Assert.AreEqual(Color.FromRgb(0xEE, 0xEE, 0xEE), ColorOf(light.Brush));
		Assert.AreEqual(1.0, light.Thickness);

#if AVALONIAEDIT
		hostWindow.RequestedThemeVariant = ThemeVariant.Dark;
		TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);
#else
		hostWindow.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = EditorResourceKeys.DarkThemeUri });
		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);
#endif

		var dark = editor.TextArea.TextView.CurrentLineBorder;

		Assert.AreEqual(Color.FromRgb(0x28, 0x28, 0x28), ColorOf(dark.Brush));
	}

	[TestMethod]
	public void ApplyStyle_WithAPenAssignedToTheCurrentLine_KeepsThePenOfTheHost()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("a");
		using HostWindow _ = hostWindow;

		editor.TextArea.TextView.CurrentLineBorder = new Pen(new SolidColorBrush(Colors.Red), 2.0);

		EditorSurface.ApplyStyle(editor);

		Assert.AreEqual(Colors.Red, ColorOf(editor.TextArea.TextView.CurrentLineBorder.Brush));
	}

	[TestMethod]
	public void ApplyStyle_GivesTheLinesTheHeightRatioOfTheStyle_AndALocalValueOutranksIt()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("a");
		using HostWindow _ = hostWindow;

		Assert.AreEqual(0.0, EditorSurface.GetLineHeightRatio(editor));

		EditorSurface.ApplyStyle(editor);

		Assert.AreEqual(1.35, EditorSurface.GetLineHeightRatio(editor));

		EditorSurface.SetLineHeightRatio(editor, 0.0);

		Assert.AreEqual(0.0, EditorSurface.GetLineHeightRatio(editor));
	}

	[TestMethod]
	public void ApplyStyle_WithANullEditor_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => EditorSurface.ApplyStyle(null!));
}
