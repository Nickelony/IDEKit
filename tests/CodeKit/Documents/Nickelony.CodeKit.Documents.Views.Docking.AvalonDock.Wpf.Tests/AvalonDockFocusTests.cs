using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AvalonDock.Controls;
using Nickelony.CodeKit.Documents.Views.Layout;
using Nickelony.Testing;

namespace Nickelony.CodeKit.Documents.Views.Docking.AvalonDock.Wpf.Tests;

[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class AvalonDockFocusTests
{
	[TestMethod]
	public async Task AFloatingWindowThatHadTheFocusAndClosed_GivesItToTheContentOfTheActiveTab()
	{
		await using var scene = new AvalonDockTestHost();

		_ = scene.Open("a");

		EditorTab b = scene.Open("b");

		AvalonDockTestHost.Settle();

		LayoutFloatingWindowControl control = FloatWithFocus(scene, b);

		control.Close();

		AvalonDockTestHost.Settle();
		AvalonDockTestHost.Settle();

		Assert.AreEqual("[a]", scene.ShowGroups());
		Assert.AreSame(BoxOf(scene, "a", "First"), Keyboard.FocusedElement);
	}

	[TestMethod]
	public async Task AFloatingWindowThatHadTheFocusAndDockedBack_GivesItToTheContentOfTheTabThatDocked()
	{
		await using var scene = new AvalonDockTestHost();

		_ = scene.Open("a");

		EditorTab b = scene.Open("b");

		AvalonDockTestHost.Settle();

		_ = FloatWithFocus(scene, b);

		scene.DocumentOf("b").DockAsDocument();

		AvalonDockTestHost.Settle();
		AvalonDockTestHost.Settle();

		Assert.AreEqual("[a b]", scene.ShowGroups());
		Assert.AreSame(BoxOf(scene, "b", "First"), Keyboard.FocusedElement);
	}

	[TestMethod]
	public async Task TheElementThatTheHostNamesForTheActiveTab_TakesTheFocusInsteadOfTheContent()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b");

		AvalonDockTestHost.Settle();

		scene.FocusTargets[a] = BoxOf(scene, "a", "Second");

		LayoutFloatingWindowControl control = FloatWithFocus(scene, b);

		control.Close();

		AvalonDockTestHost.Settle();
		AvalonDockTestHost.Settle();

		Assert.AreSame(BoxOf(scene, "a", "Second"), Keyboard.FocusedElement);
	}

	[TestMethod]
	public async Task AFloatingWindowThatClosed_LeavesTheFocusInsideTheEditorAreaWhereItStands()
	{
		await using var scene = new AvalonDockTestHost();

		_ = scene.Open("a");

		EditorTab b = scene.Open("b");

		AvalonDockTestHost.Settle();

		_ = scene.Layout.Float(b);
		AvalonDockTestHost.Settle();

		scene.Window.Activate();

		TextBox second = BoxOf(scene, "a", "Second");

		if (!second.Focus() || !second.IsKeyboardFocused)
			Assert.Inconclusive("The session gives the host window no keyboard focus.");

		scene.Layout.Remove(b);

		AvalonDockTestHost.Settle();
		AvalonDockTestHost.Settle();

		Assert.IsEmpty(scene.Manager.FloatingWindows);
		Assert.AreSame(second, Keyboard.FocusedElement);
	}

	[TestMethod]
	public async Task AFloatingWindowThatHadNoFocusAndClosed_LeavesTheFocusOfTheHostWindowWhereItStands()
	{
		await using var scene = new AvalonDockTestHost();

		_ = scene.Open("a");

		EditorTab b = scene.Open("b");

		AvalonDockTestHost.Settle();

		_ = scene.Layout.Float(b);
		AvalonDockTestHost.Settle();

		LayoutFloatingWindowControl control = Assert.ContainsSingle(scene.Manager.FloatingWindows);
		TextBox outside = scene.AddOutsideBox();

		scene.Window.Activate();

		if (!outside.Focus() || !outside.IsKeyboardFocused || control.IsActive)
			Assert.Inconclusive("The session gives the host window no keyboard focus, or the floating window keeps the activation.");

		control.Close();

		AvalonDockTestHost.Settle();
		AvalonDockTestHost.Settle();

		Assert.IsEmpty(scene.Manager.FloatingWindows);
		Assert.AreSame(outside, Keyboard.FocusedElement);
	}

	// Floats a tab and gives the keyboard focus to its content, as the user does by clicking in the new window.
	private static LayoutFloatingWindowControl FloatWithFocus(AvalonDockTestHost scene, EditorTab tab)
	{
		_ = scene.Layout.Float(tab);
		AvalonDockTestHost.Settle();

		LayoutFloatingWindowControl control = Assert.ContainsSingle(scene.Manager.FloatingWindows);

		_ = control.Activate();

		TextBox box = BoxOf(scene, (string)tab.Tag!, "First");

		if (!box.Focus() || !box.IsKeyboardFocused || !control.IsActive)
			Assert.Inconclusive("The session gives the floating window no keyboard focus.");

		return control;
	}

	private static TextBox BoxOf(AvalonDockTestHost scene, string name, string boxName) =>
		((Panel)scene.DocumentOf(name).Content).Children.OfType<TextBox>().Single(box => box.Name == boxName);
}
