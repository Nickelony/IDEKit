using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AvalonDock.Controls;
using Nickelony.Testing;
using Nickelony.Toolkit.EditorGroups;

namespace Nickelony.Toolkit.Docking.AvalonDock.Wpf.Tests;

[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class AvalonDockTabIconTests
{
	[TestMethod]
	public async Task TheIconThatTheHostAnswers_ShowsBeforeTheTitleAt16Pixels()
	{
		await using var scene = new AvalonDockTestHost();

		ImageSource icon = NewIcon();
		EditorTab a = scene.Open("a");

		scene.Icons[a] = icon;

		_ = scene.Open("b");

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		Assert.AreSame(icon, scene.DocumentOf("a").IconSource);

		Image image = IconOf(scene, "a");

		Assert.AreSame(icon, image.Source);
		Assert.IsTrue(image.IsVisible);
		Assert.AreEqual(16.0, image.ActualWidth);
		Assert.AreEqual(16.0, image.ActualHeight);
		Assert.IsTrue(image.UseLayoutRounding, "The icon lands on whole device pixels.");

		var title = FindVisual<TextBlock>(HeaderOf(scene, "a")).First(static block => block.Text == "a");

		Assert.IsLessThan(title.TranslatePoint(new Point(0, 0), HeaderOf(scene, "a")).X, image.TranslatePoint(new Point(0, 0), HeaderOf(scene, "a")).X);
	}

	[TestMethod]
	public async Task ATabWithoutAnIcon_ShowsNone()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");

		_ = scene.Open("b");

		scene.Icons[a] = NewIcon();

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		Image image = IconOf(scene, "b");

		Assert.IsNull(scene.DocumentOf("b").IconSource);
		Assert.IsFalse(image.IsVisible);
		Assert.AreEqual(0.0, image.ActualWidth);
	}

	[TestMethod]
	public async Task AStateChangeOfATab_UpdatesItsIconOnRefresh()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");

		_ = scene.Open("b");

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		Assert.IsFalse(IconOf(scene, "a").IsVisible);

		ImageSource first = NewIcon();

		scene.Icons[a] = first;
		scene.Presenter.Refresh();
		scene.Window.UpdateLayout();

		Assert.AreSame(first, IconOf(scene, "a").Source);
		Assert.IsTrue(IconOf(scene, "a").IsVisible);

		ImageSource second = NewIcon();

		scene.Icons[a] = second;
		scene.Presenter.Refresh();

		Assert.AreSame(second, IconOf(scene, "a").Source);

		_ = scene.Icons.Remove(a);
		scene.Presenter.Refresh();
		scene.Window.UpdateLayout();

		Assert.IsNull(scene.DocumentOf("a").IconSource);
		Assert.IsFalse(IconOf(scene, "a").IsVisible);
	}

	private static ImageSource NewIcon()
	{
		BitmapSource bitmap = BitmapSource.Create(16, 16, 96, 96, PixelFormats.Bgra32, null, new byte[16 * 16 * 4], 16 * 4);

		bitmap.Freeze();

		return bitmap;
	}

	private static LayoutDocumentTabItem HeaderOf(AvalonDockTestHost scene, string name) =>
		FindVisual<LayoutDocumentTabItem>(scene.Manager).First(candidate => candidate.Model == scene.DocumentOf(name));

	private static Image IconOf(AvalonDockTestHost scene, string name) => FindVisual<Image>(HeaderOf(scene, name)).Single(static image => AutomationProperties.GetAutomationId(image) == "Icon");

	private static IEnumerable<T> FindVisual<T>(DependencyObject root)
		where T : DependencyObject
	{
		int count = VisualTreeHelper.GetChildrenCount(root);

		for (int i = 0; i < count; i++)
		{
			DependencyObject child = VisualTreeHelper.GetChild(root, i);

			if (child is T match)
				yield return match;

			foreach (T nested in FindVisual<T>(child))
				yield return nested;
		}
	}
}
