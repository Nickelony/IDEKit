using Nickelony.CodeKit.Editor;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Breadcrumbs;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using Avalonia.Controls;
using Avalonia.Media;
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Breadcrumbs;
using Brush = Avalonia.Media.IBrush;
using ShapePath = Avalonia.Controls.Shapes.Path;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows.Controls;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Breadcrumbs;
using ShapePath = System.Windows.Shapes.Path;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies that the factory connects the caret of a real text area and the symbols of a document-symbol controller
/// to a breadcrumb bar. The ordering of the path is covered by the controller tests, which run without an editor.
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
		DebounceDelay = TimeSpan.FromMilliseconds(1.0),
	};

	private static DocumentSymbolController CreateSymbols(TextEditor editor, DocumentSymbol[] symbols)
	{
		DocumentSymbolController controller = DocumentSymbolControllerFactory.Create(
			editor: editor.GetCodeEditor(),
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

		using BreadcrumbsController controller = BreadcrumbsControllerFactory.Create(editor.GetCodeEditor(), symbols, bar);

		Assert.IsEmpty(bar.Segments);

		editor.TextArea.Caret.Offset = 17;

		Assert.HasCount(2, bar.Segments);
		Assert.AreSame(function, bar.Segments[0].Symbol);
		Assert.AreSame(inner, bar.Segments[1].Symbol);

		editor.TextArea.Caret.Offset = 32;

		Assert.IsEmpty(bar.Segments);
	}

	[TestMethod]
	public void Create_OffTheEditorThread_ThrowsInvalidOperationExceptionAndConnectsNothing()
	{
		TextEditor editor = TestHost.CreateEditor(Text);

		using DocumentSymbolController symbols = CreateSymbols(editor, [Function()]);
		var bar = new BreadcrumbBar();

		CodeEditor codeEditor = editor.GetCodeEditor();

		Exception? failure = TestThreads.CaptureFailure(() => _ = BreadcrumbsControllerFactory.Create(codeEditor, symbols, bar));

		Assert.IsInstanceOfType<InvalidOperationException>(failure);

		// The check comes before the wiring, so a caret move afterwards reaches no bar.
		editor.TextArea.Caret.Offset = 3;

		Assert.IsEmpty(bar.Segments);
	}

	[TestMethod]
	public void Create_CaretAlreadyInASymbol_ShowsItAtOnce()
	{
		TextEditor editor = TestHost.CreateEditor(Text);
		editor.TextArea.Caret.Offset = 3;

		using DocumentSymbolController symbols = CreateSymbols(editor, [Function()]);
		var bar = new BreadcrumbBar();

		using BreadcrumbsController controller = BreadcrumbsControllerFactory.Create(editor.GetCodeEditor(), symbols, bar);

		Assert.AreEqual("f", Assert.ContainsSingle(bar.Segments).Symbol.Name);
	}

	[TestMethod]
	public void Pick_MovesTheCaretToTheNameAndSelectsIt()
	{
		TextEditor editor = TestHost.CreateEditor(Text);
		DocumentSymbol function = Function();

		using DocumentSymbolController symbols = CreateSymbols(editor, [function]);
		using BreadcrumbsController controller = BreadcrumbsControllerFactory.Create(editor.GetCodeEditor(), symbols, new BreadcrumbBar());

		editor.TextArea.Caret.Offset = 32;

		Assert.IsTrue(controller.Pick(function));
		Assert.AreEqual(9, editor.TextArea.Selection.SurroundingSegment.Offset);
		Assert.AreEqual(1, editor.TextArea.Selection.SurroundingSegment.Length);
	}

	[TestMethod]
	public void Bar_TwoSegments_AreSeparatedByOneChevron()
	{
		DocumentSymbol inner = new("inner", DocumentSymbolKind.Function, TextRange.FromBounds(15, 22));
		DocumentSymbol function = Function(inner);

		var bar = new BreadcrumbBar();

		bar.SetSegments([new DocumentSymbolPathSegment(function, [function]), new DocumentSymbolPathSegment(inner, [inner])]);

		Assert.HasCount(1, SeparatorsOf(bar));
		Assert.HasCount(2, SegmentsOf(bar));
	}

	private static IReadOnlyList<ShapePath> SeparatorsOf(BreadcrumbBar bar) => [.. bar.SegmentsPanel.Children.OfType<ShapePath>()];

	private static IReadOnlyList<Button> SegmentsOf(BreadcrumbBar bar) => [.. bar.SegmentsPanel.Children.OfType<Button>()];

	[TestMethod]
	public void Dispose_DisconnectsTheCaretFromTheBar()
	{
		TextEditor editor = TestHost.CreateEditor(Text);
		editor.TextArea.Caret.Offset = 32;

		using DocumentSymbolController symbols = CreateSymbols(editor, [Function()]);
		var bar = new BreadcrumbBar();

		BreadcrumbsController controller = BreadcrumbsControllerFactory.Create(editor.GetCodeEditor(), symbols, bar);

		controller.Dispose();
		editor.TextArea.Caret.Offset = 3;

		Assert.IsEmpty(bar.Segments);
	}

	[TestMethod]
	public void Bar_SetSegments_BuildsOneSegmentPerSymbolAndASeparatorBetween()
	{
		var bar = new BreadcrumbBar();
		DocumentSymbol function = Function();

		bar.SetSegments([new DocumentSymbolPathSegment(function, [function]), new DocumentSymbolPathSegment(function, [function])]);

		Assert.HasCount(2, bar.Segments);

		bar.SetSegments([]);

		Assert.IsEmpty(bar.Segments);
	}

	[TestMethod]
	public void SymbolActivatedEventArgs_CarryTheSymbol_AndRejectNull()
	{
		DocumentSymbol function = Function();

		Assert.AreSame(function, new SymbolActivatedEventArgs(function).Symbol);
		Assert.ThrowsExactly<ArgumentNullException>(() => new SymbolActivatedEventArgs(null!));
	}

	[TestMethod]
	public void Create_NullArguments_Throw()
	{
		TextEditor editor = TestHost.CreateEditor(Text);

		using DocumentSymbolController symbols = CreateSymbols(editor, [Function()]);
		var bar = new BreadcrumbBar();

		Assert.ThrowsExactly<ArgumentNullException>(() => BreadcrumbsControllerFactory.Create(null!, symbols, bar));
		Assert.ThrowsExactly<ArgumentNullException>(() => BreadcrumbsControllerFactory.Create(editor.GetCodeEditor(), null!, bar));
		Assert.ThrowsExactly<ArgumentNullException>(() => BreadcrumbsControllerFactory.Create(editor.GetCodeEditor(), symbols, null!));
	}

	private sealed class FixedSymbolProvider(IReadOnlyList<DocumentSymbol> symbols) : IDocumentSymbolProvider
	{
		public Task<IReadOnlyList<DocumentSymbol>?> GetDocumentSymbolsAsync(
			DocumentSymbolRequest request,
			CancellationToken cancellationToken = default
		)
		{
			return Task.FromResult<IReadOnlyList<DocumentSymbol>?>(symbols);
		}
	}
}
