using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.Themes;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

/// <summary>
/// Covers the scroll bars that the editor style gives an editor: thin, with no arrows, floating over the text,
/// and colored by keys.
/// </summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class EditorSurfaceScrollBarTests
{
	private static string Lines(int count) => string.Join("\n", Enumerable.Range(1, count).Select(line => $"line {line}"));

	private static IEnumerable<T> Descendants<T>(DependencyObject root)
		where T : DependencyObject
	{
		for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
		{
			DependencyObject child = VisualTreeHelper.GetChild(root, index);

			if (child is T match)
				yield return match;

			foreach (T nested in Descendants<T>(child))
				yield return nested;
		}
	}

	private static (ScrollViewer Viewer, ScrollBar Vertical) ScrollBarsOf(TextEditor editor)
	{
		editor.UpdateLayout();

		ScrollViewer viewer = Descendants<ScrollViewer>(editor).First();
		var vertical = (ScrollBar)viewer.Template.FindName("PART_VerticalScrollBar", viewer);

		return (viewer, vertical);
	}

	private static Color ThumbColorOf(ScrollBar bar)
	{
		Thumb thumb = Descendants<Thumb>(bar).First();
		var border = (Border)VisualTreeHelper.GetChild(thumb, 0);

		return ((SolidColorBrush)border.Background).Color;
	}

	[TestMethod]
	public void ApplyStyle_LetsTheScrollBarsFloatOverTheText_WithTheThicknessAndTheColorOfTheKeys()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(200));
		using HostWindow window = hostWindow;

		EditorSurface.ApplyStyle(editor);

		(ScrollViewer viewer, ScrollBar vertical) = ScrollBarsOf(editor);
		var presenter = (ScrollContentPresenter)viewer.Template.FindName("PART_ScrollContentPresenter", viewer);

		Assert.AreEqual(Visibility.Visible, vertical.Visibility);
		Assert.AreEqual(14.0, vertical.ActualWidth);

		Assert.AreEqual(
			expected: viewer.ActualWidth,
			actual: presenter.ActualWidth,
			delta: 0.5,
			message: "The bar floats over the text, so the content takes the whole width."
		);

		Assert.AreEqual(Color.FromArgb(a: 0x66, r: 0x64, g: 0x64, b: 0x64), ThumbColorOf(vertical));
	}

	[TestMethod]
	public void ApplyStyle_KeepsTheThumbOfEachBarWithinItsTrack_AcrossTheBar()
	{
		string text = string.Join("\n", Enumerable.Range(1, 200).Select(line => $"line {line} " + new string('x', 400)));

		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(text, static editor => editor.Width = 300.0);
		using HostWindow window = hostWindow;

		EditorSurface.ApplyStyle(editor);

		(ScrollViewer viewer, ScrollBar vertical) = ScrollBarsOf(editor);
		var horizontal = (ScrollBar)viewer.Template.FindName("PART_HorizontalScrollBar", viewer);

		editor.UpdateLayout();

		Assert.AreEqual(Visibility.Visible, horizontal.Visibility);

		Thumb verticalThumb = Descendants<Thumb>(vertical).First();
		Thumb horizontalThumb = Descendants<Thumb>(horizontal).First();

		Assert.AreEqual(vertical.ActualWidth, verticalThumb.ActualWidth, "The vertical thumb spans the bar, no more.");
		Assert.AreEqual(horizontal.ActualHeight, horizontalThumb.ActualHeight, "The horizontal thumb spans the bar, no more.");
		Assert.IsGreaterThanOrEqualTo(28.0, verticalThumb.ActualHeight, "The vertical thumb keeps its length.");
		Assert.IsGreaterThanOrEqualTo(28.0, horizontalThumb.ActualWidth, "The horizontal thumb keeps its length.");
	}

	[TestMethod]
	public void ApplyStyle_GivesTheScrollBarsNoArrows()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(200));
		using HostWindow window = hostWindow;

		EditorSurface.ApplyStyle(editor);

		(_, ScrollBar vertical) = ScrollBarsOf(editor);

		Assert.IsEmpty(
			Descendants<RepeatButton>(vertical)
				.Where(button => button.Command != ScrollBar.PageUpCommand && button.Command != ScrollBar.PageDownCommand)
		);
	}

	[TestMethod]
	public void ApplyStyle_ThenASwitchToDark_ColorsTheThumbWithTheDarkKey()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(200));
		using HostWindow window = hostWindow;

		EditorSurface.ApplyStyle(editor);

		(_, ScrollBar vertical) = ScrollBarsOf(editor);

		hostWindow.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = EditorResourceKeys.DarkThemeUri });
		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual(Color.FromArgb(a: 0x66, r: 0x79, g: 0x79, b: 0x79), ThumbColorOf(vertical));
	}

	[TestMethod]
	public void ApplyStyle_WithTheThicknessKeyOverridden_ChangesTheWidthOfTheBar()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(200));
		using HostWindow window = hostWindow;

		hostWindow.Resources[EditorResourceKeys.EditorSurfaceScrollBarThickness] = 20.0;

		EditorSurface.ApplyStyle(editor);

		(_, ScrollBar vertical) = ScrollBarsOf(editor);

		Assert.AreEqual(20.0, vertical.ActualWidth);
	}

	private static CornerRadius ThumbCornerRadiusOf(ScrollBar bar) => ((Border)VisualTreeHelper.GetChild(Descendants<Thumb>(bar).First(), 0)).CornerRadius;

	[TestMethod]
	public void ApplyStyle_RoundsTheThumbByTheDefaultOfTheKey_AndTakesAKeyOverriddenOnTheWindow()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(200));
		using HostWindow window = hostWindow;

		EditorSurface.ApplyStyle(editor);

		(_, ScrollBar vertical) = ScrollBarsOf(editor);

		Assert.AreEqual(new CornerRadius(3.0), ThumbCornerRadiusOf(vertical), "The default of the key is the radius the thumb always had.");

		hostWindow.Resources[EditorResourceKeys.EditorSurfaceScrollBarThumbCornerRadius] = new CornerRadius(7.0);
		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual(new CornerRadius(7.0), ThumbCornerRadiusOf(vertical));
	}

	[TestMethod]
	public void AScrollBarOutsideTheEditor_KeepsTheLookOfTheSystem()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(10));
		using HostWindow window = hostWindow;

		var outside = new ScrollViewer
		{
			Content = new Border { Height = 4000.0 },
			VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
		};

		var grid = new Grid();

		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition());

		hostWindow.Content = null;

		grid.Children.Add(editor);
		grid.Children.Add(outside);

		Grid.SetColumn(outside, 1);
		hostWindow.Content = grid;

		EditorSurface.ApplyStyle(editor);
		hostWindow.UpdateLayout();

		var presenter = (ScrollContentPresenter)outside.Template.FindName("PART_ScrollContentPresenter", outside);

		Assert.IsLessThan(outside.ActualWidth, presenter.ActualWidth, "The system scroll viewer keeps a column for its bar.");
	}
}
