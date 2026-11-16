using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.Themes;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

/// <summary>
/// Covers the scroll bars that the editor style gives an editor: thin, with no arrows, and colored by keys.
/// </summary>
[AvaloniaTestClass]
public sealed class EditorSurfaceScrollBarTests
{
	private static string Lines(int count) =>
		string.Join("\n", Enumerable.Range(1, count).Select(line => $"line {line} with enough text to be long"));

	private static ScrollBar VerticalBarOf(TextEditor editor)
	{
		editor.UpdateLayout();
		return editor.GetVisualDescendants().OfType<ScrollBar>().First(bar => bar.Orientation == Orientation.Vertical);
	}

	private static Color ThumbColorOf(ScrollBar bar)
	{
		Thumb thumb = bar.GetVisualDescendants().OfType<Thumb>().First();
		return ((ISolidColorBrush)thumb.GetVisualDescendants().OfType<Border>().First().Background!).Color;
	}

	[TestMethod]
	public void ApplyStyle_GivesTheScrollBarsTheThicknessAndTheThumbColorOfTheKeys_AndNoArrows()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(300));
		using HostWindow window = hostWindow;

		EditorSurface.ApplyStyle(editor);

		ScrollBar vertical = VerticalBarOf(editor);

		Assert.AreEqual(14.0, vertical.Bounds.Width);
		Assert.AreEqual(Color.FromArgb(a: 0x66, r: 0x64, g: 0x64, b: 0x64), ThumbColorOf(vertical));

		foreach (string part in new[] { "PART_LineUpButton", "PART_LineDownButton" })
			Assert.IsFalse(vertical.GetVisualDescendants().OfType<RepeatButton>().Single(button => button.Name == part).IsVisible, part);
	}

	[TestMethod]
	public void ApplyStyle_ThenASwitchToDark_ColorsTheThumbWithTheDarkKey()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(300));
		using HostWindow window = hostWindow;

		EditorSurface.ApplyStyle(editor);

		ScrollBar vertical = VerticalBarOf(editor);

		hostWindow.RequestedThemeVariant = ThemeVariant.Dark;
		TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);

		Assert.AreEqual(Color.FromArgb(a: 0x66, r: 0x79, g: 0x79, b: 0x79), ThumbColorOf(vertical));
	}

	[TestMethod]
	public void ApplyStyle_ColorsTheThumbWithTheHoverKeyWhileThePointerIsOverIt_AndThePressedKeyWhileItIsPressed()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(300));
		using HostWindow window = hostWindow;

		EditorSurface.ApplyStyle(editor);

		ScrollBar vertical = VerticalBarOf(editor);
		Thumb thumb = vertical.GetVisualDescendants().OfType<Thumb>().First();

		((IPseudoClasses)thumb.Classes).Set(":pointerover", true);

		Assert.AreEqual(Color.FromArgb(a: 0xB3, r: 0x64, g: 0x64, b: 0x64), ThumbColorOf(vertical));

		((IPseudoClasses)thumb.Classes).Set(":pressed", true);

		Assert.AreEqual(Color.FromArgb(a: 0x99, r: 0x00, g: 0x00, b: 0x00), ThumbColorOf(vertical));
	}

	[TestMethod]
	public void ApplyStyle_WithAThumbKeyOverriddenOnTheWindow_ColorsTheThumbWithTheOverride()
	{
		Brush thumb = new SolidColorBrush(Color.FromRgb(1, 2, 3));
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(300));

		using HostWindow window = hostWindow;

		EditorSurface.ApplyStyle(editor);

		ScrollBar vertical = VerticalBarOf(editor);

		hostWindow.Resources[EditorResourceKeys.EditorSurfaceScrollBarThumbBackground] = thumb;
		TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);

		Assert.AreEqual(Color.FromRgb(1, 2, 3), ThumbColorOf(vertical));
	}

	[TestMethod]
	public void ApplyStyle_WithTheThicknessKeyOverriddenOnTheWindow_ChangesTheWidthOfTheBar()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(300));
		using HostWindow window = hostWindow;

		EditorSurface.ApplyStyle(editor);
		VerticalBarOf(editor);

		hostWindow.Resources[EditorResourceKeys.EditorSurfaceScrollBarThickness] = 20.0;
		TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);

		Assert.AreEqual(20.0, VerticalBarOf(editor).Bounds.Width);
	}

	[TestMethod]
	public void AScrollBarOutsideTheEditor_KeepsTheLookOfTheTheme()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(10));
		using HostWindow window = hostWindow;

		var outside = new ScrollViewer
		{
			Content = new Border { Height = 4000.0 },
			VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
		};

		var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };

		hostWindow.Resources[EditorResourceKeys.EditorSurfaceScrollBarThickness] = 20.0;
		hostWindow.Content = null;

		grid.Children.Add(editor);
		grid.Children.Add(outside);

		Grid.SetColumn(outside, 1);
		hostWindow.Content = grid;

		EditorSurface.ApplyStyle(editor);
		hostWindow.UpdateLayout();

		ScrollBar bar = outside.GetVisualDescendants().OfType<ScrollBar>().First(candidate => candidate.Orientation == Orientation.Vertical);

		Assert.AreNotEqual(20.0, bar.Bounds.Width, "The size of the editor theme stays inside the editor.");
		Assert.IsTrue(bar.GetVisualDescendants().OfType<RepeatButton>().First(button => button.Name == "PART_LineUpButton").IsVisible);
		Assert.AreNotEqual(Color.FromArgb(a: 0x66, r: 0x64, g: 0x64, b: 0x64), ThumbColorOf(bar));
	}
}
