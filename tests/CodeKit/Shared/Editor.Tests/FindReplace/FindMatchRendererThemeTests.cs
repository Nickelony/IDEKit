using Nickelony.CodeKit.Editor.FindReplace;
#if AVALONIAEDIT
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.FindReplace;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.FindReplace;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIAEDIT

/// <summary>Covers where the match renderer gets its fills: the keys of the text view it draws on, and the brush a host assigns.</summary>
[STATestClass]
#if !AVALONIAEDIT
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class FindMatchRendererThemeTests
{
	private static Color ColorOf(Brush? brush) =>
#if AVALONIAEDIT
		((ISolidColorBrush)brush!).Color;
#else
		((SolidColorBrush)brush!).Color;
#endif

	[TestMethod]
	public void MatchBrush_OnATextViewWithTheTheme_IsTheLightValueOfItsKey()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("foo");
		using HostWindow _ = hostWindow;

		var renderer = new FindMatchRenderer(new FindController(), editor.TextArea.TextView);

		Assert.AreEqual(Color.FromArgb(a: 96, r: 226, g: 165, b: 44), ColorOf(renderer.MatchBrush));
		Assert.AreEqual(Color.FromArgb(a: 176, r: 245, g: 130, b: 32), ColorOf(renderer.CurrentMatchBrush));
	}

	[TestMethod]
	public void MatchBrush_WithAKeyOverriddenOnTheWindow_IsTheOverride()
	{
		Brush match = new SolidColorBrush(Color.FromRgb(1, 2, 3));
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("foo");

		using HostWindow _ = hostWindow;

		hostWindow.Resources[EditorResourceKeys.FindMatchRendererMatchBrush] = match;

		var renderer = new FindMatchRenderer(new FindController(), editor.TextArea.TextView);

		Assert.AreSame(match, renderer.MatchBrush);
	}

	[TestMethod]
	public void MatchBrush_AssignedByTheHost_OutranksTheKeyUntilItIsCleared()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("foo");
		using HostWindow _ = hostWindow;

		var renderer = new FindMatchRenderer(new FindController(), editor.TextArea.TextView);
		Brush host = new SolidColorBrush(Color.FromRgb(9, 9, 9));

		renderer.MatchBrush = host;

		Assert.AreSame(host, renderer.MatchBrush);

		renderer.MatchBrush = null;

		Assert.AreEqual(Color.FromArgb(a: 96, r: 226, g: 165, b: 44), ColorOf(renderer.MatchBrush));
	}

	[TestMethod]
	public void MatchBrush_AfterASwitchToDark_FollowsTheKeyWithoutANewRenderer()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("foo");
		using HostWindow _ = hostWindow;

		var renderer = new FindMatchRenderer(new FindController(), editor.TextArea.TextView);

#if AVALONIAEDIT
		hostWindow.RequestedThemeVariant = ThemeVariant.Dark;
		TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);
#else
		hostWindow.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = EditorResourceKeys.DarkThemeUri });
		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);
#endif

		Assert.AreEqual(Color.FromArgb(a: 0x66, r: 0xEA, g: 0x5C, b: 0x00), ColorOf(renderer.MatchBrush));
		Assert.AreEqual(Color.FromArgb(a: 0xB3, r: 0xEA, g: 0x5C, b: 0x00), ColorOf(renderer.CurrentMatchBrush));
	}
}
