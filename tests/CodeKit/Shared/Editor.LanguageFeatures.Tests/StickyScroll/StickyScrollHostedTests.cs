using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Controllers.StickyScroll;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.Editor.Avalonia;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.StickyScroll;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.Editor.Wpf;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.LanguageFeatures.Wpf.StickyScroll;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies that the factory keeps the caret line out of the pinned rows and follows the font of the editor,
/// and that the colors of the strip follow the theme variant. The editor is shown in a window, because the text view
/// takes a scroll offset and a line height only after a layout pass.
/// </summary>
[STATestClass]
public sealed class StickyScrollHostedTests
{
	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("sticky-caret.lua");

	private static readonly DocumentSymbolControllerOptions s_fastOptions = DocumentSymbolControllerOptions.Default with
	{
		DebounceDelay = TimeSpan.FromMilliseconds(1.0),
	};

	// A function that spans every line, so one header is pinned whenever the view starts below the first line.
	private static string BuildText() => "function f()\n" + string.Concat(Enumerable.Range(0, 60).Select(i => $"  line{i}\n")) + "end\n";

	private static void ScrollTextView(TextEditor editor, double offset)
	{
#if AVALONIA
		((IScrollable)editor.TextArea.TextView).Offset = new Vector(0.0, offset);
#else
		((IScrollInfo)editor.TextArea.TextView).SetVerticalOffset(offset);
#endif
	}

	private static void MoveCaretToLine(TextEditor editor, int lineIndex) => editor.TextArea.Caret.Line = lineIndex + 1;

	private static Color ColorOf(Brush? brush) =>
#if AVALONIA
		((ISolidColorBrush)brush!).Color;
#else
		((SolidColorBrush)brush!).Color;
#endif

	private static IReadOnlyList<Border> RowsOf(StickyScrollStrip strip) => [.. strip.Rows.Children.OfType<Border>()];

	private sealed class StickyScrollTestHost : IDisposable
	{
		private readonly DocumentSymbolController _symbols;

		internal StickyScrollTestHost(bool createsController = true)
		{
			string text = BuildText();

			(Editor, HostWindow) = TestHost.ShowHostedEditor(text);

			var symbol = new DocumentSymbol("f", DocumentSymbolKind.Function, TextRange.FromBounds(0, text.Length - 1));

			_symbols = DocumentSymbolControllerFactory.Create(
				editor: Editor.GetCodeEditor(),
				DocumentUri,
				provider: new FixedSymbolProvider(symbol),
				options: s_fastOptions
			);

			DispatcherTestHelpers.PumpUntil(() => _symbols.Snapshot.Symbols.Count > 0);

			Strip = new StickyScrollStrip();
			TextView = Editor.TextArea.TextView;
			LineHeight = TextView.DefaultLineHeight;

			Controller = createsController ? StickyScrollControllerFactory.Create(Editor.TextArea, _symbols, Strip) : null;
		}

		internal TextEditor Editor { get; }

		internal HostWindow HostWindow { get; }

		internal StickyScrollStrip Strip { get; }

		internal TextView TextView { get; }

		internal StickyScrollController? Controller { get; }

		internal double LineHeight { get; }

		/// <summary>
		/// Scrolls the view to start at a line and waits until the strip pins the header of the function.
		/// </summary>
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
			HostWindow.Dispose();
		}
	}

	[TestMethod]
	public void CaretMovedUnderTheRows_ScrollsTheViewUpUntilTheCaretLineIsBelowThem()
	{
		using var host = new StickyScrollTestHost();

		host.ScrollToLine(20);

		// The pinned row covers line 20, the first line of the view.
		MoveCaretToLine(host.Editor, 20);

		DispatcherTestHelpers.PumpUntil(() => host.TextView.ScrollOffset.Y < (20 * host.LineHeight) - 0.5);
		DispatcherTestHelpers.PumpUntilIdle();

		double belowTheRows = host.TextView.ScrollOffset.Y + (host.Strip.Headers.Count * host.Strip.RowHeight);

		Assert.IsGreaterThanOrEqualTo(belowTheRows - 0.5, host.CaretTop);
	}

	[TestMethod]
	public void CaretMovedUpOneLineAtATime_NeverStaysUnderTheRows()
	{
		using var host = new StickyScrollTestHost();

		host.ScrollToLine(20);

		for (int line = 22; line >= 17; line--)
		{
			MoveCaretToLine(host.Editor, line);

			DispatcherTestHelpers.PumpUntilIdle();
			DispatcherTestHelpers.PumpUntilIdle();

			double belowTheRows = host.TextView.ScrollOffset.Y + (host.Strip.Headers.Count * host.Strip.RowHeight);

			Assert.IsGreaterThanOrEqualTo(belowTheRows - 0.5, host.CaretTop, $"The caret on line {line} sits under the rows.");
		}
	}

	[TestMethod]
	public void CaretBelowTheRows_LeavesTheViewWhereItIs()
	{
		using var host = new StickyScrollTestHost();

		host.ScrollToLine(20);

		double offset = host.TextView.ScrollOffset.Y;

		MoveCaretToLine(host.Editor, 24);

		DispatcherTestHelpers.PumpUntilIdle();
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual(offset, host.TextView.ScrollOffset.Y, 0.5);
	}

	[TestMethod]
	public void CaretAboveTheView_LeavesTheViewWhereItIs()
	{
		using var host = new StickyScrollTestHost();

		host.ScrollToLine(20);

		double offset = host.TextView.ScrollOffset.Y;

		// The user scrolled away from the caret, so the view does not follow it.
		MoveCaretToLine(host.Editor, 3);

		DispatcherTestHelpers.PumpUntilIdle();
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual(offset, host.TextView.ScrollOffset.Y, 0.5);
	}

	[TestMethod]
	public void AZoom_ResizesTheRowsToTheNewLineHeight()
	{
		using var host = new StickyScrollTestHost();

		host.ScrollToLine(20);

		host.Editor.FontSize *= 2.0;

		DispatcherTestHelpers.PumpUntil(() =>
			host.TextView.DefaultLineHeight > host.LineHeight + 1.0 && host.Strip.RowHeight > host.LineHeight + 1.0
		);

		Border row = RowsOf(host.Strip).Single();

		Assert.AreEqual(host.TextView.DefaultLineHeight, row.Height, 0.001);
		Assert.AreEqual(host.Editor.FontSize, ((TextBlock)row.Child!).FontSize);
	}

	[TestMethod]
	public void ASwitchToDark_RecolorsTheStripAndItsRowsWithoutBuildingTheRowsAgain()
	{
		using var host = new StickyScrollTestHost();

		host.ScrollToLine(20);
		host.Strip.UpdateLayout();

		Border row = RowsOf(host.Strip).Single();

		Assert.AreEqual(1, host.Strip.TemplateApplyCount);
		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(host.Strip.Background));
		Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(((TextBlock)row.Child!).Foreground));

#if AVALONIA
		host.HostWindow.RequestedThemeVariant = ThemeVariant.Dark;
		TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);
#else
		host.HostWindow.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = LanguageFeaturesResourceKeys.DarkThemeUri });
		TestHost.PumpDispatcher(host.HostWindow.Dispatcher, DispatcherPriority.Background);
#endif

		Assert.AreSame(row, RowsOf(host.Strip).Single());
		Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(host.Strip.Background));
		Assert.AreEqual(Color.FromRgb(0xD4, 0xD4, 0xD4), ColorOf(host.Strip.Foreground));
		Assert.AreEqual(Color.FromRgb(0xD4, 0xD4, 0xD4), ColorOf(((TextBlock)row.Child!).Foreground));
	}

#if AVALONIA
	[TestMethod]
	public void Create_GivesTheStripItsTemplateThroughTheLogicalParentOfTheTextView()
	{
		using var host = new StickyScrollTestHost();

		host.ScrollToLine(20);
		host.Strip.UpdateLayout();

		Assert.IsNotNull(host.Strip.Template, "A layer of a text view outside the logical tree would draw no look.");
		Assert.AreSame(host.TextView, host.Strip.GetLogicalParent());
	}

	[TestMethod]
	public void Dispose_ReleasesTheLogicalParentOfTheStrip()
	{
		using var host = new StickyScrollTestHost();

		host.Controller!.Dispose();

		Assert.IsNull(host.Strip.GetLogicalParent());
	}
#endif // AVALONIA

	[TestMethod]
	public void Dispose_StopsFollowingTheFontOfTheEditor()
	{
		using var host = new StickyScrollTestHost();

		host.ScrollToLine(20);
		host.Controller!.Dispose();

		double size = ((TextBlock)RowsOf(host.Strip).Single().Child!).FontSize;

		host.Editor.FontSize *= 2.0;
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual(size, ((TextBlock)RowsOf(host.Strip).Single().Child!).FontSize);
	}

	[TestMethod]
	public void Dispose_StopsRevealingTheCaret()
	{
		using var host = new StickyScrollTestHost();

		host.ScrollToLine(20);
		host.Controller!.Dispose();

		double offset = host.TextView.ScrollOffset.Y;

		MoveCaretToLine(host.Editor, 20);

		DispatcherTestHelpers.PumpUntilIdle();
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual(offset, host.TextView.ScrollOffset.Y, 0.5);
	}

	[TestMethod]
	public void DocumentReplacedWhileScrolled_ClearsTheRowsWithoutThrowingFromTheScrollEvent()
	{
		using var host = new StickyScrollTestHost();

		host.ScrollToLine(20);

		// The host reuses the editor for another file, and the view raises its scroll event while it has no visual lines for the new document.
		host.Editor.Document = new TextDocument(BuildText());

		DispatcherTestHelpers.PumpUntilIdle();
		DispatcherTestHelpers.PumpUntilIdle();

		// The symbols controller asks nothing for a replaced document, so the rows are gone.
		Assert.IsEmpty(host.Strip.Headers);
	}

	private sealed class FixedSymbolProvider(DocumentSymbol symbol) : IDocumentSymbolProvider
	{
		public Task<IReadOnlyList<DocumentSymbol>?> GetDocumentSymbolsAsync(
			DocumentSymbolRequest request,
			CancellationToken cancellationToken = default
		)
		{
			return Task.FromResult<IReadOnlyList<DocumentSymbol>?>([symbol]);
		}
	}
}
