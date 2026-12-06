using Nickelony.CodeKit.Editor.LineStatus;
#if AVALONIA
using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Bookmarks;
using Nickelony.CodeKit.Editor.Avalonia.Brackets;
using Nickelony.CodeKit.Editor.Avalonia.Diagnostics;
using Nickelony.CodeKit.Editor.Avalonia.Folding;
using Nickelony.CodeKit.Editor.Avalonia.Indentation;
using Nickelony.CodeKit.Editor.Avalonia.LineStatus;
using Nickelony.CodeKit.Editor.Avalonia.Overview;
using Brush = Avalonia.Media.IBrush;
using Pen = Avalonia.Media.IPen;
using SolidPen = Avalonia.Media.Pen;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Bookmarks;
using Nickelony.CodeKit.Editor.Wpf.Brackets;
using Nickelony.CodeKit.Editor.Wpf.Diagnostics;
using Nickelony.CodeKit.Editor.Wpf.Folding;
using Nickelony.CodeKit.Editor.Wpf.Indentation;
using Nickelony.CodeKit.Editor.Wpf.LineStatus;
using Nickelony.CodeKit.Editor.Wpf.Overview;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers where the drawn surfaces get their colors: the keys of the text view or of the element
/// they draw on, the Dark variant, a key overridden in the resources of the window, and the brush or pen
/// that a host assigns.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class DrawnSurfaceKeyTests
{
	private static Color ColorOf(Brush? brush) =>
#if AVALONIA
		((ISolidColorBrush)brush!).Color;
#else
		((SolidColorBrush)brush!).Color;
#endif

	private static Color ColorOf(Pen pen) => ColorOf(pen.Brush);

	private static Pen CreatePen(Brush brush, double thickness) =>
#if AVALONIA
		new SolidPen(brush, thickness);
#else
		new(brush, thickness);
#endif

	private static void SwitchToDark(HostWindow hostWindow)
	{
#if AVALONIA
		hostWindow.RequestedThemeVariant = ThemeVariant.Dark;
		TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);
#else
		hostWindow.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = EditorResourceKeys.DarkThemeUri });
		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);
#endif
	}

	// A ruler resolves its keys through itself, so it needs a place in the tree: the margins of the text area are the nearest one a test has.
	private static OverviewRuler HostRuler(TextEditor editor)
	{
		var ruler = new OverviewRuler(editor);

		editor.TextArea.LeftMargins.Add(ruler);

		return ruler;
	}

	[TestMethod]
	public void OverviewRuler_InTheTree_HasTheLightValuesOfItsKeys()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("one\ntwo\n");
		using HostWindow _ = hostWindow;

		OverviewRuler ruler = HostRuler(editor);

		Assert.AreEqual(Color.FromArgb(a: 0x20, r: 0x80, g: 0x80, b: 0x80), ColorOf(ruler.Background));
		Assert.AreEqual(Color.FromArgb(a: 0x38, r: 0x80, g: 0x80, b: 0x80), ColorOf(ruler.ViewportBrush));
		Assert.AreEqual(Color.FromRgb(0xDC, 0x4C, 0x3C), ColorOf(ruler.ErrorBrush));
		Assert.AreEqual(Color.FromRgb(0xE2, 0xA5, 0x2C), ColorOf(ruler.WarningBrush));
		Assert.AreEqual(Color.FromRgb(0x58, 0xAA, 0xFF), ColorOf(ruler.InformationBrush));
		Assert.AreEqual(Color.FromRgb(0xA6, 0xA6, 0xA6), ColorOf(ruler.HintBrush));
		Assert.AreEqual(Color.FromRgb(0xF5, 0x82, 0x20), ColorOf(ruler.FindMatchBrush));
		Assert.AreEqual(Color.FromRgb(0x96, 0x96, 0x96), ColorOf(ruler.CaretBrush));
	}

	[TestMethod]
	public void OverviewRuler_AfterASwitchToDark_FollowsTheKeysWithoutANewRuler()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("one\n");
		using HostWindow _ = hostWindow;

		OverviewRuler ruler = HostRuler(editor);

		SwitchToDark(hostWindow);

		Assert.AreEqual(Color.FromRgb(0xF1, 0x4C, 0x4C), ColorOf(ruler.ErrorBrush));
		Assert.AreEqual(Color.FromRgb(0xCC, 0xA7, 0x00), ColorOf(ruler.WarningBrush));
	}

	[TestMethod]
	public void OverviewRuler_ATrackWithAKey_FollowsTheKeyAcrossASwitchToDark_AndAFixedTrackDoesNot()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("one\ntwo\nthree\n");
		using HostWindow _ = hostWindow;

		OverviewRuler ruler = HostRuler(editor);

		ruler.AddTrack(new MarkedLines([1]), EditorResourceKeys.OverviewRulerErrorBrush);
		ruler.AddTrack(new MarkedLines([2]), new SolidColorBrush(Color.FromRgb(1, 2, 3)));

		Assert.AreEqual(Color.FromRgb(0xDC, 0x4C, 0x3C), ColorOf(TrackBrushes(ruler)[0]));

		SwitchToDark(hostWindow);

		IReadOnlyList<Brush> brushes = TrackBrushes(ruler);

		Assert.AreEqual(Color.FromRgb(0xF1, 0x4C, 0x4C), ColorOf(brushes[0]));
		Assert.AreEqual(Color.FromRgb(1, 2, 3), ColorOf(brushes[1]));
	}

	[TestMethod]
	public void OverviewRuler_ATrackWithAKeyNothingAnswers_UsesTheFallbackBrush()
	{
		Brush fallback = new SolidColorBrush(Color.FromRgb(7, 8, 9));

		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("one\ntwo\n");
		using HostWindow _ = hostWindow;

		OverviewRuler ruler = HostRuler(editor);

#if AVALONIA
		const string unknownKey = "OverviewRulerNoSuchTrackBrush";
#else
		var unknownKey = new ComponentResourceKey(typeof(OverviewRuler), "OverviewRulerNoSuchTrackBrush");
#endif

		ruler.AddTrack(new MarkedLines([1]), unknownKey, fallback);
		ruler.AddTrack(new MarkedLines([2]), unknownKey);

		IReadOnlyList<Brush> brushes = TrackBrushes(ruler);

		Assert.AreSame(fallback, brushes[0]);
		Assert.AreEqual(Color.FromRgb(0x96, 0x96, 0x96), ColorOf(brushes[1]), "Without a fallback the track is a neutral gray.");
	}

	[TestMethod]
	public void OverviewRuler_WithAKeyOverriddenOnTheWindow_TakesTheOverride_AndAnAssignedBrushOutranksIt()
	{
		Brush overridden = new SolidColorBrush(Color.FromRgb(1, 2, 3));
		Brush assigned = new SolidColorBrush(Color.FromRgb(4, 5, 6));

		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("one\n");
		using HostWindow _ = hostWindow;

		hostWindow.Resources[EditorResourceKeys.OverviewRulerErrorBrush] = overridden;

		OverviewRuler ruler = HostRuler(editor);

		Assert.AreSame(overridden, ruler.ErrorBrush);

		ruler.ErrorBrush = assigned;

		Assert.AreSame(assigned, ruler.ErrorBrush);

		ruler.ErrorBrush = null;

		Assert.AreSame(overridden, ruler.ErrorBrush);
	}

	private static IReadOnlyList<Brush> TrackBrushes(OverviewRuler ruler) => [.. ruler.BuildFrame(height: 400.0).Marks.Where(mark => mark.Lane == 0).Select(mark => mark.Brush)];

	private sealed class MarkedLines(IReadOnlyList<int> lineNumbers) : ILineStatusSource
	{
		public IReadOnlyList<int> GetMarkedLineNumbers() => lineNumbers;
	}

	[TestMethod]
	public void DiagnosticsRenderer_Pens_FollowTheKeysAndKeepTheThicknessOfTheGeometry()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("one\ntwo\n");
		using HostWindow _ = hostWindow;

		var renderer = new DiagnosticsRenderer(editor.TextArea.TextView);

		Assert.AreEqual(Color.FromArgb(a: 0xE0, r: 0xDC, g: 0x4C, b: 0x3C), ColorOf(renderer.ErrorPen));
		Assert.AreEqual(Color.FromArgb(a: 0xC0, r: 0x80, g: 0x80, b: 0x80), ColorOf(renderer.HintPen));
		Assert.AreEqual(1.0, renderer.ErrorPen.Thickness);
		Assert.AreEqual(1.0, renderer.WarningPen.Thickness);
		Assert.AreEqual(1.0, renderer.InformationPen.Thickness);
		Assert.AreEqual(1.5, renderer.HintPen.Thickness);

		SwitchToDark(hostWindow);

		Assert.AreEqual(Color.FromArgb(a: 0xE0, r: 0xF1, g: 0x4C, b: 0x4C), ColorOf(renderer.ErrorPen));
		Assert.AreEqual(Color.FromArgb(a: 0xE0, r: 0xCC, g: 0xA7, b: 0x00), ColorOf(renderer.WarningPen));
		Assert.AreEqual(1.0, renderer.ErrorPen.Thickness);
	}

	[TestMethod]
	public void DiagnosticsRenderer_AnAssignedPenOutranksTheKey_AndNullReturnsToIt()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("one\n");
		using HostWindow _ = hostWindow;

		var renderer = new DiagnosticsRenderer(editor.TextArea.TextView);

		Pen themed = renderer.ErrorPen;
		Pen assigned = CreatePen(new SolidColorBrush(Colors.Red), 3.0);

		renderer.ErrorPen = assigned;

		Assert.AreSame(assigned, renderer.ErrorPen);

		renderer.ErrorPen = null;

		Assert.AreSame(themed, renderer.ErrorPen);
	}

	[TestMethod]
	public void IndentationGuideRenderer_Pens_FollowTheKeysAndTheThicknessKeys()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("    one\n");
		using HostWindow _ = hostWindow;

		hostWindow.Resources[EditorResourceKeys.IndentationGuideRendererThicknessActive] = 2.0;

		var renderer = new IndentationGuideRenderer(editor.TextArea);

		Assert.AreEqual(Color.FromArgb(a: 0x70, r: 0x80, g: 0x80, b: 0x80), ColorOf(renderer.Pen));
		Assert.AreEqual(1.0, renderer.Pen.Thickness);
		Assert.AreEqual(Color.FromArgb(a: 0xC0, r: 0x80, g: 0x80, b: 0x80), ColorOf(renderer.ActivePen));
		Assert.AreEqual(2.0, renderer.ActivePen.Thickness);

		SwitchToDark(hostWindow);

		Assert.AreEqual(Color.FromArgb(a: 0x28, r: 0xFF, g: 0xFF, b: 0xFF), ColorOf(renderer.Pen));
		Assert.AreEqual(Color.FromArgb(a: 0x5C, r: 0xFF, g: 0xFF, b: 0xFF), ColorOf(renderer.ActivePen));

		renderer.Dispose();
	}

	[TestMethod]
	public void BracketPairColorizer_Brushes_FollowTheKeysOfEachDepth()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("(a)\n");
		using HostWindow _ = hostWindow;

		using var colorizer = new BracketPairColorizer(editor.TextArea);

		Assert.HasCount(3, colorizer.PairBrushes);
		Assert.AreEqual(Color.FromRgb(0x04, 0x31, 0xFA), ColorOf(colorizer.PairBrushes[0]));
		Assert.AreEqual(Color.FromRgb(0x31, 0x93, 0x31), ColorOf(colorizer.PairBrushes[1]));
		Assert.AreEqual(Color.FromRgb(0x7B, 0x38, 0x14), ColorOf(colorizer.PairBrushes[2]));
		Assert.AreEqual(Color.FromRgb(0xE5, 0x4B, 0x4B), ColorOf(colorizer.UnmatchedBrush));
		Assert.AreEqual(Color.FromArgb(a: 0x60, r: 0x80, g: 0x80, b: 0x80), ColorOf(colorizer.MatchBackground));

		SwitchToDark(hostWindow);

		Assert.AreEqual(Color.FromRgb(0xFF, 0xD7, 0x00), ColorOf(colorizer.PairBrushes[0]));
		Assert.AreEqual(Color.FromRgb(0xDA, 0x70, 0xD6), ColorOf(colorizer.PairBrushes[1]));
		Assert.AreEqual(Color.FromRgb(0x17, 0x9F, 0xFF), ColorOf(colorizer.PairBrushes[2]));
	}

	[TestMethod]
	public void BookmarkMargin_InTheEditor_FollowsItsKey_AndAnAssignedBrushOutranksIt()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("one\n");
		using HostWindow _ = hostWindow;

		var tracker = new BookmarkTracker(() => editor.Document);
		var margin = new BookmarkMargin(tracker, tracker);

		editor.TextArea.LeftMargins.Add(margin);

		Assert.AreEqual(Color.FromRgb(0xE6, 0xA2, 0x3C), ColorOf(margin.IconBrush));

		SwitchToDark(hostWindow);

		Assert.AreEqual(Color.FromRgb(0xF0, 0xB4, 0x50), ColorOf(margin.IconBrush));

		Brush host = new SolidColorBrush(Color.FromRgb(9, 9, 9));

		margin.IconBrush = host;

		Assert.AreSame(host, margin.IconBrush);
	}

	[TestMethod]
	public void ChangeMarkerMargin_InTheEditor_FollowsItsKey()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("one\n");
		using HostWindow _ = hostWindow;

		var margin = new ChangeMarkerMargin(new StubLineStatusSource(() => editor.Document, []));

		editor.TextArea.LeftMargins.Add(margin);

		Assert.AreEqual(Color.FromRgb(0x1E, 0x90, 0xFF), ColorOf(margin.MarkerBrush));

		SwitchToDark(hostWindow);

		Assert.AreEqual(Color.FromRgb(0x37, 0x94, 0xFF), ColorOf(margin.MarkerBrush));
	}

	[TestMethod]
	public void ALineStatusMarginWithoutAKeyOfItsOwn_TakesTheKeyOfTheBase()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("one\n");
		using HostWindow _ = hostWindow;

		var margin = new PlainIconMargin();

		editor.TextArea.LeftMargins.Add(margin);

		Assert.AreEqual(Color.FromRgb(0x80, 0x80, 0x80), ColorOf(margin.IconBrush));

		SwitchToDark(hostWindow);

		Assert.AreEqual(Color.FromRgb(0xA0, 0xA0, 0xA0), ColorOf(margin.IconBrush));
	}

	[TestMethod]
	public void FoldingChevronMargin_InTheEditor_FollowsItsKeysForTheBrushAndTheThickness()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("one\n");
		using HostWindow _ = hostWindow;

		hostWindow.Resources[EditorResourceKeys.FoldingChevronMarginThickness] = 3.0;

		var margin = new FoldingChevronMargin();

		editor.TextArea.LeftMargins.Add(margin);

		Assert.AreEqual(Color.FromArgb(a: 0xB4, r: 0x80, g: 0x80, b: 0x80), ColorOf(margin.ChevronPen));
		Assert.AreEqual(3.0, margin.ChevronPen.Thickness);

		SwitchToDark(hostWindow);

		Assert.AreEqual(Color.FromArgb(a: 0xB4, r: 0xA0, g: 0xA0, b: 0xA0), ColorOf(margin.ChevronPen));
		Assert.AreEqual(3.0, margin.ChevronPen.Thickness);

		Pen host = CreatePen(new SolidColorBrush(Colors.Red), 2.0);

		margin.ChevronPen = host;

		Assert.AreSame(host, margin.ChevronPen);
	}

	/// <summary>A margin of a host that passes no key, which takes the key of the base class.</summary>
	private sealed class PlainIconMargin : LineStatusIconMarginBase
	{
		protected override IReadOnlyList<int> GetMarkedLineNumbers() => [];
		protected override bool OnIconClicked(VisualLine visualLine, Point position) => false;
	}
}
