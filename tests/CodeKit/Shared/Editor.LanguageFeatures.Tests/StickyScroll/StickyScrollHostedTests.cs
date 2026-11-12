using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Controllers.StickyScroll;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIAEDIT
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.StickyScroll;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Wpf.StickyScroll;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIAEDIT

/// <summary>
/// Verifies that the factory keeps the caret line out of the pinned rows and follows the font and the brushes of the editor. The editor is shown
/// in a window, because the text view takes a scroll offset and a line height only after a layout pass.
/// </summary>
[STATestClass]
public sealed class StickyScrollHostedTests
{
	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("sticky-caret.lua");

	private static readonly DocumentSymbolControllerOptions s_fastOptions = DocumentSymbolControllerOptions.Default with
	{
		SettleDelay = TimeSpan.FromMilliseconds(1.0),
	};

	// A function that spans every line, so one header is pinned whenever the view starts below the first line.
	private static string BuildText() => "function f()\n" + string.Concat(Enumerable.Range(0, 60).Select(i => $"  line{i}\n")) + "end\n";

	private static void ScrollTextView(TextEditor editor, double offset)
	{
#if AVALONIAEDIT
		((IScrollable)editor.TextArea.TextView).Offset = new Vector(0.0, offset);
#else
		((IScrollInfo)editor.TextArea.TextView).SetVerticalOffset(offset);
#endif
	}

	private static void MoveCaretToLine(TextEditor editor, int lineIndex) => editor.TextArea.Caret.Line = lineIndex + 1;

	private static IReadOnlyList<Border> RowsOf(StickyScrollStrip strip) => [.. ((Panel)strip.Child!).Children.OfType<Border>()];

	private sealed class Scenario : IDisposable
	{
		private readonly HostWindow _hostWindow;
		private readonly DocumentSymbolController _symbols;

		internal Scenario(bool createsController = true)
		{
			string text = BuildText();

			(Editor, _hostWindow) = TestHost.ShowHostedEditor(text);

			var symbol = new DocumentSymbol("f", DocumentSymbolKind.Function, TextRange.FromBounds(0, text.Length - 1));

			_symbols = DocumentSymbolControllerFactory.Create(textArea: Editor.TextArea, DocumentUri, provider: new FixedSymbolProvider(symbol), options: s_fastOptions);

			DispatcherTestHelpers.PumpUntil(() => _symbols.Snapshot.Symbols.Count > 0);

			Strip = new StickyScrollStrip();
			TextView = Editor.TextArea.TextView;
			LineHeight = TextView.DefaultLineHeight;

			Controller = createsController ? StickyScrollControllerFactory.Create(Editor.TextArea, _symbols, Strip) : null;
		}

		internal TextEditor Editor { get; }

		internal StickyScrollStrip Strip { get; }

		internal TextView TextView { get; }

		internal StickyScrollController? Controller { get; }

		internal double LineHeight { get; }

		/// <summary>Scrolls the view to start at a line and waits until the strip pins the header of the function.</summary>
		internal void ScrollToLine(int lineIndex)
		{
			ScrollTextView(Editor, lineIndex * LineHeight);
			DispatcherTestHelpers.PumpUntil(() => Strip.Headers.Count == 1 && Math.Abs(TextView.ScrollOffset.Y - (lineIndex * LineHeight)) < 0.5);
		}

		internal double CaretTop => TextView.GetVisualTopByDocumentLine(Editor.TextArea.Caret.Line);

		public void Dispose()
		{
			Controller?.Dispose();
			_symbols.Dispose();
			_hostWindow.Dispose();
		}
	}

	[TestMethod]
	public void CaretMovedUnderTheRows_ScrollsTheViewUpUntilTheCaretLineIsBelowThem()
	{
		using var scenario = new Scenario();

		scenario.ScrollToLine(20);

		// The pinned row covers line 20, the first line of the view.
		MoveCaretToLine(scenario.Editor, 20);

		DispatcherTestHelpers.PumpUntil(() => scenario.TextView.ScrollOffset.Y < (20 * scenario.LineHeight) - 0.5);
		DispatcherTestHelpers.PumpUntilIdle();

		double belowTheRows = scenario.TextView.ScrollOffset.Y + (scenario.Strip.Headers.Count * scenario.Strip.RowHeight);

		Assert.IsGreaterThanOrEqualTo(belowTheRows - 0.5, scenario.CaretTop);
	}

	[TestMethod]
	public void CaretMovedUpOneLineAtATime_NeverStaysUnderTheRows()
	{
		using var scenario = new Scenario();

		scenario.ScrollToLine(20);

		for (int line = 22; line >= 17; line--)
		{
			MoveCaretToLine(scenario.Editor, line);

			DispatcherTestHelpers.PumpUntilIdle();
			DispatcherTestHelpers.PumpUntilIdle();

			double belowTheRows = scenario.TextView.ScrollOffset.Y + (scenario.Strip.Headers.Count * scenario.Strip.RowHeight);

			Assert.IsGreaterThanOrEqualTo(belowTheRows - 0.5, scenario.CaretTop, $"The caret on line {line} sits under the rows.");
		}
	}

	[TestMethod]
	public void CaretBelowTheRows_LeavesTheViewWhereItIs()
	{
		using var scenario = new Scenario();

		scenario.ScrollToLine(20);

		double offset = scenario.TextView.ScrollOffset.Y;

		MoveCaretToLine(scenario.Editor, 24);

		DispatcherTestHelpers.PumpUntilIdle();
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual(offset, scenario.TextView.ScrollOffset.Y, 0.5);
	}

	[TestMethod]
	public void CaretAboveTheView_LeavesTheViewWhereItIs()
	{
		using var scenario = new Scenario();

		scenario.ScrollToLine(20);

		double offset = scenario.TextView.ScrollOffset.Y;

		// The user scrolled away from the caret, so the view does not follow it.
		MoveCaretToLine(scenario.Editor, 3);

		DispatcherTestHelpers.PumpUntilIdle();
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual(offset, scenario.TextView.ScrollOffset.Y, 0.5);
	}

	[TestMethod]
	public void AZoom_ResizesTheRowsToTheNewLineHeight()
	{
		using var scenario = new Scenario();

		scenario.ScrollToLine(20);

		scenario.Editor.FontSize *= 2.0;

		DispatcherTestHelpers.PumpUntil(() => scenario.TextView.DefaultLineHeight > scenario.LineHeight + 1.0 && scenario.Strip.RowHeight > scenario.LineHeight + 1.0);

		Border row = RowsOf(scenario.Strip).Single();

		Assert.AreEqual(scenario.TextView.DefaultLineHeight, row.Height, 0.001);
		Assert.AreEqual(scenario.Editor.FontSize, ((TextBlock)row.Child!).FontSize);
	}

	[TestMethod]
	public void AThemeChange_RecolorsTheRows()
	{
		using var scenario = new Scenario();

		scenario.ScrollToLine(20);

		Brush background = Brushes.Navy;
		Brush foreground = Brushes.Gold;

		scenario.Editor.Background = background;
		scenario.Editor.Foreground = foreground;

		DispatcherTestHelpers.PumpUntilIdle();

		Border row = RowsOf(scenario.Strip).Single();

		Assert.AreSame(background, row.Background);
		Assert.AreSame(foreground, ((TextBlock)row.Child!).Foreground);
	}

	[TestMethod]
	public void Dispose_StopsRestylingTheRows()
	{
		using var scenario = new Scenario();

		scenario.ScrollToLine(20);
		scenario.Controller!.Dispose();

		scenario.Editor.Background = Brushes.Navy;
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreNotSame(Brushes.Navy, RowsOf(scenario.Strip).Single().Background);
	}

	[TestMethod]
	public void Dispose_StopsRevealingTheCaret()
	{
		using var scenario = new Scenario();

		scenario.ScrollToLine(20);
		scenario.Controller!.Dispose();

		double offset = scenario.TextView.ScrollOffset.Y;

		MoveCaretToLine(scenario.Editor, 20);

		DispatcherTestHelpers.PumpUntilIdle();
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual(offset, scenario.TextView.ScrollOffset.Y, 0.5);
	}

	private sealed class FixedSymbolProvider(DocumentSymbol symbol) : IDocumentSymbolProvider
	{
		public Task<IReadOnlyList<DocumentSymbol>> GetDocumentSymbolsAsync(DocumentSymbolRequest request, CancellationToken cancellationToken = default) =>
			Task.FromResult<IReadOnlyList<DocumentSymbol>>([symbol]);
	}
}
