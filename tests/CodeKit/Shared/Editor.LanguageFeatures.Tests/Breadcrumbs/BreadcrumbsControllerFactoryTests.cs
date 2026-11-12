using Nickelony.CodeKit.LanguageFeatures.Controllers.Breadcrumbs;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIAEDIT
using Avalonia.Controls;
using Avalonia.Media;
using AvaloniaEdit;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Breadcrumbs;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentSymbols;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows.Controls;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Breadcrumbs;
using Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentSymbols;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIAEDIT

/// <summary>
/// Verifies that the factory connects the caret of a real text area and the symbols of a document-symbol controller to a breadcrumb bar.
/// The ordering of the path is covered by the controller tests, which run without an editor.
/// </summary>
/// <remarks>
/// The editors are never shown in a window, so the class also runs in a headless leg.
/// </remarks>
[STATestClass]
public sealed class BreadcrumbsControllerFactoryTests
{
	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("breadcrumbs-factory.lua");

	// The function spans offsets 0 to 26 and the inner call offsets 15 to 22.
	private const string Text = "function f()\n  inner()\nend\nlocal x";

	private static readonly DocumentSymbolControllerOptions s_fastOptions = DocumentSymbolControllerOptions.Default with
	{
		SettleDelay = TimeSpan.FromMilliseconds(1.0),
	};

	private static DocumentSymbolController CreateSymbols(TextEditor editor, DocumentSymbol[] symbols)
	{
		DocumentSymbolController controller = DocumentSymbolControllerFactory.Create(
			textArea: editor.TextArea,
			DocumentUri,
			provider: new FixedSymbolProvider(symbols),
			options: s_fastOptions
		);

		DispatcherTestHelpers.PumpUntil(() => controller.Snapshot.Symbols.Count > 0);

		return controller;
	}

	private static DocumentSymbol Function(DocumentSymbol? inner = null)
	{
		return new(name: "f", kind: DocumentSymbolKind.Function, range: TextRange.FromBounds(0, 26), selectionRange: TextRange.FromBounds(9, 10))
		{
			Children = inner is null ? [] : [inner],
		};
	}

	[TestMethod]
	public void Create_ShowsThePathOfTheCaret_AndFollowsIt()
	{
		TextEditor editor = TestHost.CreateEditor(Text);

		DocumentSymbol inner = new("inner", DocumentSymbolKind.Function, TextRange.FromBounds(15, 22));
		DocumentSymbol function = Function(inner);

		editor.TextArea.Caret.Offset = 32;

		using DocumentSymbolController symbols = CreateSymbols(editor, [function]);
		var bar = new BreadcrumbBar();

		using BreadcrumbsController controller = BreadcrumbsControllerFactory.Create(editor.TextArea, symbols, bar);

		Assert.IsEmpty(bar.Path);

		editor.TextArea.Caret.Offset = 17;

		Assert.HasCount(2, bar.Path);
		Assert.AreSame(function, bar.Path[0].Symbol);
		Assert.AreSame(inner, bar.Path[1].Symbol);

		editor.TextArea.Caret.Offset = 32;

		Assert.IsEmpty(bar.Path);
	}

	[TestMethod]
	public void Create_CaretAlreadyInASymbol_ShowsItAtOnce()
	{
		TextEditor editor = TestHost.CreateEditor(Text);
		editor.TextArea.Caret.Offset = 3;

		using DocumentSymbolController symbols = CreateSymbols(editor, [Function()]);
		var bar = new BreadcrumbBar();

		using BreadcrumbsController controller = BreadcrumbsControllerFactory.Create(editor.TextArea, symbols, bar);

		Assert.AreEqual("f", Assert.ContainsSingle(bar.Path).Symbol.Name);
	}

	[TestMethod]
	public void Pick_MovesTheCaretToTheNameAndSelectsIt()
	{
		TextEditor editor = TestHost.CreateEditor(Text);
		DocumentSymbol function = Function();

		using DocumentSymbolController symbols = CreateSymbols(editor, [function]);
		using BreadcrumbsController controller = BreadcrumbsControllerFactory.Create(editor.TextArea, symbols, new BreadcrumbBar());

		editor.TextArea.Caret.Offset = 32;

		Assert.IsTrue(controller.Pick(function));
		Assert.AreEqual(9, editor.TextArea.Selection.SurroundingSegment.Offset);
		Assert.AreEqual(1, editor.TextArea.Selection.SurroundingSegment.Length);
	}

	[TestMethod]
	public void Bar_AChangeOfTheSeparatorTheFontOrTheForeground_BuildsTheSegmentsOnShowAgain()
	{
		DocumentSymbol inner = new("inner", DocumentSymbolKind.Function, TextRange.FromBounds(15, 22));
		DocumentSymbol function = Function(inner);

		var bar = new BreadcrumbBar();

		bar.ShowPath([new DocumentSymbolPathSegment(function, [function]), new DocumentSymbolPathSegment(inner, [inner])]);

		bar.Separator = "/";
		Assert.AreEqual("/", SeparatorsOf(bar).Single().Text);

		bar.FontSize = 31.0;
		Assert.AreEqual(31.0, SeparatorsOf(bar).Single().FontSize);

		Brush foreground = Brushes.Crimson;

		bar.Foreground = foreground;

		Assert.AreSame(foreground, SeparatorsOf(bar).Single().Foreground);
		Assert.AreEqual(2, SegmentsOf(bar).Count);
		Assert.IsTrue(SegmentsOf(bar).All(segment => ReferenceEquals(foreground, segment.Foreground)));
	}

	[TestMethod]
	public void Bar_NullSeparator_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new BreadcrumbBar().Separator = null!);

	private static IReadOnlyList<TextBlock> SeparatorsOf(BreadcrumbBar bar) => [.. ((Panel)bar.Content!).Children.OfType<TextBlock>()];

	private static IReadOnlyList<Button> SegmentsOf(BreadcrumbBar bar) => [.. ((Panel)bar.Content!).Children.OfType<Button>()];

	[TestMethod]
	public void Dispose_DisconnectsTheCaretFromTheBar()
	{
		TextEditor editor = TestHost.CreateEditor(Text);
		editor.TextArea.Caret.Offset = 32;

		using DocumentSymbolController symbols = CreateSymbols(editor, [Function()]);
		var bar = new BreadcrumbBar();

		BreadcrumbsController controller = BreadcrumbsControllerFactory.Create(editor.TextArea, symbols, bar);

		controller.Dispose();
		editor.TextArea.Caret.Offset = 3;

		Assert.IsEmpty(bar.Path);
	}

	[TestMethod]
	public void Bar_ShowPath_BuildsOneSegmentPerSymbolAndASeparatorBetween()
	{
		var bar = new BreadcrumbBar { Separator = "/" };
		DocumentSymbol function = Function();

		bar.ShowPath([new DocumentSymbolPathSegment(function, [function]), new DocumentSymbolPathSegment(function, [function])]);

		Assert.HasCount(2, bar.Path);

		bar.ShowPath([]);

		Assert.IsEmpty(bar.Path);
	}

	[TestMethod]
	public void SymbolPickedEventArgs_CarryTheSymbol_AndRejectNull()
	{
		DocumentSymbol function = Function();

		Assert.AreSame(function, new SymbolPickedEventArgs(function).Symbol);
		Assert.ThrowsExactly<ArgumentNullException>(() => new SymbolPickedEventArgs(null!));
	}

	[TestMethod]
	public void Create_NullArguments_Throw()
	{
		TextEditor editor = TestHost.CreateEditor(Text);

		using DocumentSymbolController symbols = CreateSymbols(editor, [Function()]);
		var bar = new BreadcrumbBar();

		Assert.ThrowsExactly<ArgumentNullException>(() => BreadcrumbsControllerFactory.Create(null!, symbols, bar));
		Assert.ThrowsExactly<ArgumentNullException>(() => BreadcrumbsControllerFactory.Create(editor.TextArea, null!, bar));
		Assert.ThrowsExactly<ArgumentNullException>(() => BreadcrumbsControllerFactory.Create(editor.TextArea, symbols, null!));
	}

	private sealed class FixedSymbolProvider(IReadOnlyList<DocumentSymbol> symbols) : IDocumentSymbolProvider
	{
		public Task<IReadOnlyList<DocumentSymbol>> GetDocumentSymbolsAsync(DocumentSymbolRequest request, CancellationToken cancellationToken = default) =>
			Task.FromResult(symbols);
	}
}
