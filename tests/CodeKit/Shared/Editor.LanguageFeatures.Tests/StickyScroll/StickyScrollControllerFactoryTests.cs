using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Controllers.StickyScroll;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIAEDIT
using Avalonia.Controls;
using Avalonia.Media;
using AvaloniaEdit;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.StickyScroll;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows.Controls;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Wpf.StickyScroll;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIAEDIT

/// <summary>
/// Verifies that the factory installs the strip in a real text view and connects it to the controller. The choice of the headers is covered
/// by the planner and controller tests, which run without an editor.
/// </summary>
/// <remarks>
/// The editors are never shown in a window, so the class also runs in a headless leg.
/// </remarks>
[STATestClass]
public sealed class StickyScrollControllerFactoryTests
{
	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("sticky-factory.lua");

	private static readonly DocumentSymbolControllerOptions s_fastOptions = DocumentSymbolControllerOptions.Default with
	{
		SettleDelay = TimeSpan.FromMilliseconds(1.0),
	};

	private static string BuildText() => "function f()\n" + string.Concat(Enumerable.Range(0, 30).Select(i => $"  line{i}\n")) + "end\n";

	private static DocumentSymbolController CreateSymbols(TextEditor editor, string text)
	{
		var symbol = new DocumentSymbol("f", DocumentSymbolKind.Function, TextRange.FromBounds(0, text.Length - 1));
		DocumentSymbolController controller = DocumentSymbolControllerFactory.Create(textArea: editor.TextArea, DocumentUri, provider: new FixedSymbolProvider(symbol), options: s_fastOptions);

		DispatcherTestHelpers.PumpUntil(() => controller.Snapshot.Symbols.Count > 0);

		return controller;
	}

	[TestMethod]
	public void Create_AddsTheStripToTheTextView_AndDisposeRemovesIt()
	{
		string text = BuildText();
		TextEditor editor = TestHost.CreateEditor(text);

		using DocumentSymbolController symbols = CreateSymbols(editor, text);
		var strip = new StickyScrollStrip();

		StickyScrollController controller = StickyScrollControllerFactory.Create(editor.TextArea, symbols, strip);

		Assert.Contains(strip, editor.TextArea.TextView.Layers.Cast<object>());

		controller.Dispose();

		Assert.DoesNotContain(strip, editor.TextArea.TextView.Layers.Cast<object>());
	}

	[TestMethod]
	public void Strip_ShowHeaders_KeepsTheHeadersOnShow()
	{
		var strip = new StickyScrollStrip();
		var symbol = new DocumentSymbol("f", DocumentSymbolKind.Function, TextRange.FromBounds(0, 5));

		StickyScrollHeader[] headers = [new(symbol, 0, "function f()"), new(symbol, 1, "\tinner")];

		strip.ShowHeaders(headers);

		CollectionAssert.AreEqual(headers, strip.Headers.ToArray());

		strip.ShowHeaders([]);

		Assert.IsEmpty(strip.Headers);
	}

	[TestMethod]
	public void Strip_WithAFractionalRowHeight_IsAsHighAsItsRowsOfTheTextTheyCover()
	{
		// A text line of the view is rarely a whole number of pixels high, and a row that a layout pass rounds up to the next pixel makes the strip cover
		// more than the lines the headers stand for, so the line below the last row, which the click on a header reveals, is cut.
		const double LineHeight = 19.0154;

		var strip = new StickyScrollStrip { RowHeight = LineHeight };
		var symbol = new DocumentSymbol("f", DocumentSymbolKind.Function, TextRange.FromBounds(0, 5));

		strip.ShowHeaders([new(symbol, 0, "function f()"), new(symbol, 1, "\tinner"), new(symbol, 2, "\t\tdeeper")]);

		using HostWindow hostWindow = TestHost.ShowInHostWindow(strip);

		Assert.AreEqual(3 * LineHeight, strip.DesiredSize.Height, 0.001);
	}

	[TestMethod]
	public void Strip_AChangeOfAValueTheRowsDrawWith_RebuildsTheRowsOnShow()
	{
		var strip = new StickyScrollStrip();
		var symbol = new DocumentSymbol("f", DocumentSymbolKind.Function, TextRange.FromBounds(0, 5));

		strip.ShowHeaders([new(symbol, 0, "function f()"), new(symbol, 1, "\tinner")]);

		strip.RowHeight = 31.5;
		Assert.IsTrue(RowsOf(strip).All(row => row.Height == 31.5));

		strip.EditorFontSize = 21.0;
		Assert.IsTrue(RowsOf(strip).All(row => ((TextBlock)row.Child!).FontSize == 21.0));

		strip.TabSize = 2;
		Assert.AreEqual("  inner", ((TextBlock)RowsOf(strip)[1].Child!).Text);

		Brush foreground = Brushes.Crimson;
		Brush background = Brushes.Navy;

		strip.EditorForeground = foreground;
		strip.EditorBackground = background;

		Assert.IsTrue(RowsOf(strip).All(row => ReferenceEquals(background, row.Background) && ReferenceEquals(foreground, ((TextBlock)row.Child!).Foreground)));

		// A value that the host assigned wins over the editor's.
		strip.Foreground = Brushes.Gold;
		strip.Background = Brushes.Teal;

		Assert.IsTrue(RowsOf(strip).All(row => ReferenceEquals(Brushes.Teal, row.Background) && ReferenceEquals(Brushes.Gold, ((TextBlock)row.Child!).Foreground)));
	}

	private static IReadOnlyList<Border> RowsOf(StickyScrollStrip strip) => [.. ((Panel)strip.Child!).Children.OfType<Border>()];

	[TestMethod]
	public void HeaderClickedEventArgs_CarryTheHeader_AndRejectNull()
	{
		var header = new StickyScrollHeader(new DocumentSymbol("f", DocumentSymbolKind.Function, TextRange.FromBounds(0, 5)), 0, "function f()");

		Assert.AreSame(header, new HeaderClickedEventArgs(header).Header);
		Assert.ThrowsExactly<ArgumentNullException>(() => new HeaderClickedEventArgs(null!));
	}

	[TestMethod]
	public void Create_NullArguments_Throw()
	{
		string text = BuildText();
		TextEditor editor = TestHost.CreateEditor(text);

		using DocumentSymbolController symbols = CreateSymbols(editor, text);
		var strip = new StickyScrollStrip();

		Assert.ThrowsExactly<ArgumentNullException>(() => StickyScrollControllerFactory.Create(null!, symbols, strip));
		Assert.ThrowsExactly<ArgumentNullException>(() => StickyScrollControllerFactory.Create(editor.TextArea, null!, strip));
		Assert.ThrowsExactly<ArgumentNullException>(() => StickyScrollControllerFactory.Create(editor.TextArea, symbols, null!));
	}

	private sealed class FixedSymbolProvider(DocumentSymbol symbol) : IDocumentSymbolProvider
	{
		public Task<IReadOnlyList<DocumentSymbol>> GetDocumentSymbolsAsync(DocumentSymbolRequest request, CancellationToken cancellationToken = default) =>
			Task.FromResult<IReadOnlyList<DocumentSymbol>>([symbol]);
	}
}
