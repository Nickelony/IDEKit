using System.Reflection;
using Nickelony.CodeKit.Editor.FindReplace;
#if AVALONIA
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Brush = Avalonia.Media.IBrush;
using Path = Avalonia.Controls.Shapes.Path;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nickelony.CodeKit.Editor.Avalonia.FindReplace;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.Windows.Shapes.Path;
using Nickelony.CodeKit.Editor.Wpf.FindReplace;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the icons and the states of the buttons of the find bar: each button draws the geometry of its key as a stroke, a switch that is on
/// draws the checked border, and the chevron of the replace row follows the row.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class FindBarIconTests
{
	private static Color ColorOf(Brush? brush) =>
#if AVALONIA
		((ISolidColorBrush)brush!).Color;
#else
		((SolidColorBrush)brush!).Color;
#endif

	[DataRow(FindBar.MatchCasePartName, nameof(EditorResourceKeys.FindBarMatchCaseIconGeometry))]
	[DataRow(FindBar.MatchWholeWordPartName, nameof(EditorResourceKeys.FindBarMatchWholeWordIconGeometry))]
	[DataRow(FindBar.UseRegexPartName, nameof(EditorResourceKeys.FindBarUseRegexIconGeometry))]
	[DataRow(FindBar.PreserveCasePartName, nameof(EditorResourceKeys.FindBarPreserveCaseIconGeometry))]
	[DataRow(FindBar.NextPartName, nameof(EditorResourceKeys.FindBarNextIconGeometry))]
	[DataRow(FindBar.NextMenuPartName, nameof(EditorResourceKeys.FindBarDropDownIconGeometry))]
	[DataRow(FindBar.ClearFindPartName, nameof(EditorResourceKeys.FindBarCloseIconGeometry))]
	[DataRow(FindBar.FindHistoryPartName, nameof(EditorResourceKeys.FindBarDropDownIconGeometry))]
	[DataRow(FindBar.ReplaceHistoryPartName, nameof(EditorResourceKeys.FindBarDropDownIconGeometry))]
	[DataRow(FindBar.ClosePartName, nameof(EditorResourceKeys.FindBarCloseIconGeometry))]
	[DataRow(FindBar.ReplacePartName, nameof(EditorResourceKeys.FindBarReplaceIconGeometry))]
	[DataRow(FindBar.ReplaceAllPartName, nameof(EditorResourceKeys.FindBarReplaceAllIconGeometry))]
	[DataRow(FindBar.ReplaceTogglePartName, nameof(EditorResourceKeys.FindBarReplaceCollapsedIconGeometry))]
	[TestMethod]
	public void Realize_EveryButton_DrawsTheGeometryOfItsKeyAsAStroke(string partName, string keyName)
	{
		var bar = new FindBar(TestHost.CreateEditor("foo"));

		using (HostWindow window = Show(bar))
		{
			Path icon = IconOf(PartOf(bar, partName));

			Assert.AreSame(GeometryOf(bar, keyName), icon.Data);
			Assert.IsNotNull(icon.Stroke, "The icon is a stroke in the foreground of its button.");
			Assert.IsNull(icon.Fill);
		}
	}

	[TestMethod]
	public void Open_WithShowReplace_ShowsTheExpandedChevron()
	{
		var bar = new FindBar(TestHost.CreateEditor("foo"));

		using (HostWindow window = Show(bar))
		{
			Path chevron = IconOf(PartOf(bar, FindBar.ReplaceTogglePartName));

			Assert.AreSame(GeometryOf(bar, nameof(EditorResourceKeys.FindBarReplaceCollapsedIconGeometry)), chevron.Data);

			bar.Open(showReplace: true);
			Settle(window);

			Assert.AreSame(GeometryOf(bar, nameof(EditorResourceKeys.FindBarReplaceExpandedIconGeometry)), chevron.Data);
		}
	}

	[TestMethod]
	public void MatchCase_WhileOn_DrawsTheCheckedBorderAndTheCheckedBackground()
	{
		var bar = new FindBar(TestHost.CreateEditor("foo"));

		using (HostWindow window = Show(bar))
		{
			ToggleButton toggle = (ToggleButton)PartOf(bar, FindBar.MatchCasePartName);
			Border chrome = ChromeOf(toggle);

			Assert.AreEqual(0, ColorOf(chrome.BorderBrush).A, "A switch that is off has no border.");

			toggle.IsChecked = true;
			Settle(window);

			Assert.AreEqual(ColorOf(BrushOf(bar, nameof(EditorResourceKeys.FindBarToggleBorderBrushChecked))), ColorOf(chrome.BorderBrush));
			Assert.AreEqual(ColorOf(BrushOf(bar, nameof(EditorResourceKeys.FindBarToggleBackgroundChecked))), ColorOf(chrome.Background));
		}
	}

	[TestMethod]
	public void ReplaceToggle_WhileOn_TakesTheCheckedLookOfASwitch()
	{
		var bar = new FindBar(TestHost.CreateEditor("foo"));

		using (HostWindow window = Show(bar))
		{
			Border chrome = ChromeOf((ToggleButton)PartOf(bar, FindBar.ReplaceTogglePartName));

			Assert.AreEqual(0, ColorOf(chrome.BorderBrush).A, "The chevron of a hidden replace row has no border.");

			bar.Open(showReplace: true);
			Settle(window);

			Assert.AreEqual(ColorOf(BrushOf(bar, nameof(EditorResourceKeys.FindBarToggleBorderBrushChecked))), ColorOf(chrome.BorderBrush));
		}
	}

	[TestMethod]
	public void FlatButtons_AtRest_HaveNoBorder()
	{
		var bar = new FindBar(TestHost.CreateEditor("foo"));

		using (HostWindow window = Show(bar))
		{
			bar.Open(showReplace: true);
			Settle(window);

			string[] names =
			[
				FindBar.NextPartName,
				FindBar.ClosePartName,
				FindBar.ReplacePartName,
				FindBar.NextMenuPartName,
				FindBar.ClearFindPartName,
				FindBar.FindHistoryPartName,
				FindBar.ReplaceHistoryPartName,
			];

			foreach (string name in names)
				Assert.AreEqual(0, ColorOf(ChromeOf((Button)PartOf(bar, name)).BorderBrush).A, name);
		}
	}

	private static HostWindow Show(FindBar bar)
	{
		HostWindow window = TestHost.ShowInHostWindow(bar);

		bar.Open(showReplace: false);
		Settle(window);

		return window;
	}

	private static void Settle(HostWindow window)
	{
		for (int round = 0; round < 6; round++)
			TestHost.PumpDispatcher(window.Dispatcher, DispatcherPriority.Background);
	}

	private static Control PartOf(FindBar bar, string name) =>
#if AVALONIA
		bar.GetVisualDescendants().OfType<Control>().Single(element => element.Name == name);
#else
		TestHost.FindVisualDescendants<Control>(bar).Single(element => element.Name == name);
#endif

	private static Path IconOf(Control part) => (Path)((ContentControl)part).Content!;

	private static Border ChromeOf(Control button)
	{
#if AVALONIA
		return button.GetVisualDescendants().OfType<Border>().First(border => border.Name == "Chrome");
#else
		_ = button.ApplyTemplate();
		return (Border)button.Template.FindName("Chrome", button);
#endif
	}

	private static object GeometryOf(FindBar bar, string keyName) => ResourceOf(bar, keyName);

	private static Brush BrushOf(FindBar bar, string keyName) => (Brush)ResourceOf(bar, keyName);

	private static object ResourceOf(FindBar bar, string keyName)
	{
		object key = typeof(EditorResourceKeys).GetProperty(keyName, BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;

#if AVALONIA
		return bar.TryFindResource(key, bar.ActualThemeVariant, out object? value) ? value! : throw new InvalidOperationException($"The key {keyName} resolves to nothing.");
#else
		return bar.FindResource(key);
#endif
	}
}
