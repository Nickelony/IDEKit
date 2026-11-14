#if AVALONIAEDIT
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.Diff;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.Diff;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIAEDIT

/// <summary>
/// Covers where the diff surfaces get their fills: the keys of the text view or the margin they draw on, the Dark variant, and the brush that a host assigns.
/// </summary>
[STATestClass]
#if !AVALONIAEDIT
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class DiffKeyTests
{
	private static Color ColorOf(Brush? brush) =>
#if AVALONIAEDIT
		((ISolidColorBrush)brush!).Color;
#else
		((SolidColorBrush)brush!).Color;
#endif

	private static void SwitchToDark(HostWindow hostWindow)
	{
#if AVALONIAEDIT
		hostWindow.RequestedThemeVariant = ThemeVariant.Dark;
		TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);
#else
		hostWindow.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = EditorResourceKeys.DarkThemeUri });
		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);
#endif
	}

	[TestMethod]
	public void HighlightRenderer_OnATextViewWithTheTheme_HasTheLightValuesOfItsKeys()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("one\ntwo\n");
		using HostWindow _ = hostWindow;

		var renderer = new DiffHighlightRenderer(editor.TextArea.TextView);

		Assert.AreEqual(Color.FromArgb(a: 0x30, r: 0x2E, g: 0xA0, b: 0x43), ColorOf(renderer.AddedLineBrush));
		Assert.AreEqual(Color.FromArgb(a: 0x70, r: 0x2E, g: 0xA0, b: 0x43), ColorOf(renderer.AddedWordBrush));
		Assert.AreEqual(Color.FromArgb(a: 0x30, r: 0xF8, g: 0x51, b: 0x49), ColorOf(renderer.RemovedLineBrush));
		Assert.AreEqual(Color.FromArgb(a: 0x70, r: 0xF8, g: 0x51, b: 0x49), ColorOf(renderer.RemovedWordBrush));
	}

	[TestMethod]
	public void HighlightRenderer_WithAKeyOverriddenOnTheWindow_TakesTheOverride()
	{
		Brush added = new SolidColorBrush(Color.FromRgb(1, 2, 3));
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("one\n");

		using HostWindow _ = hostWindow;

		hostWindow.Resources[EditorResourceKeys.DiffPanelAddedLineBrush] = added;

		var renderer = new DiffHighlightRenderer(editor.TextArea.TextView);

		Assert.AreSame(added, renderer.AddedLineBrush);
	}

	[TestMethod]
	public void HighlightRenderer_AfterASwitchToDark_FollowsTheKeysWithoutANewRenderer()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("one\n");
		using HostWindow _ = hostWindow;

		var renderer = new DiffHighlightRenderer(editor.TextArea.TextView);

		SwitchToDark(hostWindow);

		Assert.AreEqual(Color.FromArgb(a: 0x40, r: 0x2E, g: 0xA0, b: 0x43), ColorOf(renderer.AddedLineBrush));
		Assert.AreEqual(Color.FromArgb(a: 0x80, r: 0xF8, g: 0x51, b: 0x49), ColorOf(renderer.RemovedWordBrush));
	}

	[TestMethod]
	public void RegionRenderer_AfterASwitchToDark_FollowsTheConflictKeys()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("one\n");
		using HostWindow _ = hostWindow;

		var renderer = new MergeRegionRenderer(editor.TextArea.TextView);

		Assert.AreEqual(Color.FromArgb(a: 0x40, r: 0xD2, g: 0x99, b: 0x22), ColorOf(renderer.ConflictBrush));
		Assert.AreEqual(Color.FromArgb(a: 0x28, r: 0x1F, g: 0x6F, b: 0xEB), ColorOf(renderer.ResolvedBrush));

		SwitchToDark(hostWindow);

		Assert.AreEqual(Color.FromArgb(a: 0x50, r: 0xD2, g: 0x99, b: 0x22), ColorOf(renderer.ConflictBrush));
		Assert.AreEqual(Color.FromArgb(a: 0x38, r: 0x2F, g: 0x81, b: 0xF7), ColorOf(renderer.ResolvedBrush));
	}

	[TestMethod]
	public void HunkMargin_InTheEditor_FollowsTheIconKeyAndAssignedBrushReplacesIt()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("one\n");
		using HostWindow _ = hostWindow;

		var margin = new DiffHunkMargin(Geometry.Parse("M 0,0 L 5,5"), hunk => hunk.Original, _ => { });

		editor.TextArea.LeftMargins.Add(margin);

		Assert.AreEqual(Color.FromArgb(a: 0xE0, r: 0x80, g: 0x80, b: 0x80), ColorOf(margin.IconBrush));

		SwitchToDark(hostWindow);

		Assert.AreEqual(Color.FromArgb(a: 0xE0, r: 0xA0, g: 0xA0, b: 0xA0), ColorOf(margin.IconBrush));

		Brush host = new SolidColorBrush(Color.FromRgb(9, 9, 9));

		margin.IconBrush = host;

		Assert.AreSame(host, margin.IconBrush);
	}

	[TestMethod]
	public void ConflictMargin_InTheEditor_FollowsTheIconKey()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("one\n");
		using HostWindow _ = hostWindow;

		var margin = new MergeConflictMargin(Geometry.Parse("M 0,0 L 5,5"), _ => { });

		editor.TextArea.LeftMargins.Add(margin);

		Assert.AreEqual(Color.FromArgb(a: 0xE0, r: 0x80, g: 0x80, b: 0x80), ColorOf(margin.IconBrush));
	}
}
