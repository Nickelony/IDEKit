#if AVALONIA
using Avalonia.Media;
using Avalonia.Headless;
using AvaloniaEdit;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentHighlights;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentHighlights;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>Verifies that assigning a brush of the highlight renderer redraws its layer without a call of the host.</summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class DocumentHighlightRendererTests
{
	[TestMethod]
	public void AssigningABrush_RedrawsTheBackgroundLayer()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("local count = 1");

		using (hostWindow)
		{
			TextView textView = editor.TextArea.TextView;

			var renderer = new DocumentHighlightRenderer(textView);
			var probe = new DrawProbe();

			textView.BackgroundRenderers.Add(renderer);
			textView.BackgroundRenderers.Add(probe);

			Flush();

			int drawsBefore = probe.DrawCount;

			renderer.TextBrush = Brushes.Red;
			Flush();
			Assert.IsGreaterThan(drawsBefore, probe.DrawCount);

			drawsBefore = probe.DrawCount;

			renderer.ReadBrush = Brushes.Green;
			Flush();
			Assert.IsGreaterThan(drawsBefore, probe.DrawCount);

			drawsBefore = probe.DrawCount;

			renderer.WriteBrush = Brushes.Blue;
			Flush();
			Assert.IsGreaterThan(drawsBefore, probe.DrawCount);
		}
	}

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
