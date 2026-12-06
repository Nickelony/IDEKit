using Nickelony.CodeKit.Editor.FindReplace;
#if AVALONIA
using Avalonia.Headless;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.FindReplace;
using Nickelony.CodeKit.Editor.Avalonia.Indentation;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.FindReplace;
using Nickelony.CodeKit.Editor.Wpf.Indentation;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers that assigning a brush or a pen of the guide renderer and of the match renderer redraws the background layer,
/// so a host calls nothing after the assignment.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class RendererBrushRedrawTests
{
	[TestMethod]
	public void IndentationGuideRenderer_AssigningAPen_RedrawsTheBackgroundLayer()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("a\r\n    b");

		using (hostWindow)
		{
			TextView textView = editor.TextArea.TextView;

			using var renderer = new IndentationGuideRenderer(textView);

			var probe = new DrawProbe();

			textView.BackgroundRenderers.Add(probe);
			Flush();

			int drawsBefore = probe.DrawCount;

			renderer.Pen = CreatePen(Colors.Red);
			Flush();
			Assert.IsGreaterThan(drawsBefore, probe.DrawCount);

			drawsBefore = probe.DrawCount;

			renderer.ActivePen = CreatePen(Colors.Green);
			Flush();
			Assert.IsGreaterThan(drawsBefore, probe.DrawCount);
		}
	}

	[TestMethod]
	public void FindMatchRenderer_AssigningABrush_RedrawsTheBackgroundLayer()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("one two one");

		using (hostWindow)
		{
			TextView textView = editor.TextArea.TextView;

			var renderer = new FindMatchRenderer(textView, new FindController { Text = editor.Text, Query = new FindQuery("one") });
			var probe = new DrawProbe();

			textView.BackgroundRenderers.Add(renderer);
			textView.BackgroundRenderers.Add(probe);
			Flush();

			int drawsBefore = probe.DrawCount;

			renderer.MatchBrush = Brushes.Red;
			Flush();
			Assert.IsGreaterThan(drawsBefore, probe.DrawCount);

			drawsBefore = probe.DrawCount;

			renderer.CurrentMatchBrush = Brushes.Green;
			Flush();
			Assert.IsGreaterThan(drawsBefore, probe.DrawCount);
		}
	}

	private static Pen CreatePen(Color color) => new(new SolidColorBrush(color), 1.0);

	private static void Flush()
	{
		DispatcherTestHelpers.PumpUntilIdle();
#if AVALONIA
		AvaloniaHeadlessPlatform.ForceRenderTimerTick();
		DispatcherTestHelpers.PumpUntilIdle();
#endif // AVALONIA
	}

	private sealed class DrawProbe : IBackgroundRenderer
	{
		public int DrawCount { get; private set; }

		public KnownLayer Layer => KnownLayer.Background;

		public void Draw(TextView textView, DrawingContext drawingContext) => DrawCount++;
	}
}
