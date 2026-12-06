#if AVALONIA
using Avalonia;
using Avalonia.Media;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Editing;
using Nickelony.CodeKit.Editor.Avalonia.Indentation;
using Pen = Avalonia.Media.IPen;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Editing;
using Nickelony.CodeKit.Editor.Wpf.Indentation;
using Pen = System.Windows.Media.Pen;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// The shared <see cref="IndentationGuideRenderer"/> scenarios that run identically across the editor bindings.
/// </summary>
/// <remarks>
/// A binding supplies the draw-capture and frozen-pen hooks below, because one engine records a <c>DrawingGroup</c>
/// of a <c>DrawingVisual</c> and the other records into a <c>DrawingGroup</c> directly.
/// </remarks>
public abstract class IndentationGuideRendererTestsBase
{
	/// <summary>
	/// Runs the renderer's draw pass into a captured drawing, so the recorded guides can be inspected.
	/// </summary>
	/// <param name="renderer">The renderer to run.</param>
	/// <param name="textView">The text view to draw against.</param>
	/// <returns>The captured drawing, or <see langword="null"/> when nothing was drawn.</returns>
	protected abstract DrawingGroup? Render(IndentationGuideRenderer renderer, TextView textView);

	/// <summary>Creates a frozen pen of the given color.</summary>
	/// <param name="color">The pen color.</param>
	/// <returns>The created pen.</returns>
	protected abstract Pen CreatePen(Color color);

	[TestMethod]
	public void Draw_UnindentedLine_DrawsNothing()
	{
		var editor = new TextEditor { Document = new TextDocument("x"), FontSize = 12.0 };

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		Assert.IsNotEmpty(editor.TextArea.TextView.VisualLines);

		var renderer = new IndentationGuideRenderer(editor.TextArea.TextView);

		Assert.IsEmpty(ReadGuides(Render(renderer, editor.TextArea.TextView)));
	}

	[TestMethod]
	public void Draw_LineIndentedByOneLevel_DrawsOneGuideAtTheLeftEdge()
	{
		var editor = new TextEditor { Document = new TextDocument("    x"), FontSize = 12.0 };
		editor.Options.IndentationSize = 4;

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		Assert.IsNotEmpty(editor.TextArea.TextView.VisualLines);

		var renderer = new IndentationGuideRenderer(editor.TextArea.TextView);

		Guide[] guides = ReadGuides(Render(renderer, editor.TextArea.TextView));

		Assert.HasCount(1, guides);
		Assert.AreEqual(0.0, guides[0].X, 1.0);
		Assert.IsGreaterThan(0.0, guides[0].Bottom - guides[0].Top);
	}

	[TestMethod]
	public void Draw_LineIndentedByTwoLevels_DrawsAGuidePerLevel()
	{
		var editor = new TextEditor { Document = new TextDocument("        x"), FontSize = 12.0 };
		editor.Options.IndentationSize = 4;

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		Assert.IsNotEmpty(editor.TextArea.TextView.VisualLines);

		var renderer = new IndentationGuideRenderer(editor.TextArea.TextView);

		Guide[] guides = ReadGuides(Render(renderer, editor.TextArea.TextView));

		Assert.HasCount(2, guides);

		// The second level sits one indentation step right of the first.
		Assert.AreEqual(4 * editor.TextArea.TextView.WideSpaceWidth, guides[1].X - guides[0].X, 1.0);
	}

	[TestMethod]
	public void Draw_LineIndentedWithTabs_CountsEachTabToTheNextIndentationStop()
	{
		var editor = new TextEditor { Document = new TextDocument("\t\tx"), FontSize = 12.0 };
		editor.Options.IndentationSize = 4;

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		Assert.IsNotEmpty(editor.TextArea.TextView.VisualLines);

		var renderer = new IndentationGuideRenderer(editor.TextArea.TextView);
		Guide[] guides = ReadGuides(Render(renderer, editor.TextArea.TextView));

		// Each tab reaches the next stop, so the second tab adds a guide one indentation step right of the first.
		Assert.HasCount(2, guides);
		Assert.AreEqual(4 * editor.TextArea.TextView.WideSpaceWidth, guides[1].X - guides[0].X, 1.0);
	}

	[TestMethod]
	public void Draw_UsesTheIndentationSizeOfTheView()
	{
		const string text = "    x";

		var fourColumnEditor = new TextEditor { Document = new TextDocument(text), FontSize = 12.0 };
		fourColumnEditor.Options.IndentationSize = 4;

		using HostWindow fourColumnWindow = TestHost.ShowInHostWindow(fourColumnEditor);

		var twoColumnEditor = new TextEditor { Document = new TextDocument(text), FontSize = 12.0 };
		twoColumnEditor.Options.IndentationSize = 2;

		using HostWindow twoColumnWindow = TestHost.ShowInHostWindow(twoColumnEditor);

		var renderer = new IndentationGuideRenderer(fourColumnEditor.TextArea.TextView);

		Assert.HasCount(1, ReadGuides(Render(renderer, fourColumnEditor.TextArea.TextView)));
		Assert.HasCount(2, ReadGuides(Render(renderer, twoColumnEditor.TextArea.TextView)));
	}

	[TestMethod]
	public void Draw_WhitespaceOnlyLineBetweenIndentedLines_KeepsTheGuidesOfTheBlock()
	{
		var editor = new TextEditor { Document = new TextDocument("    a\r\n\r\n    b"), FontSize = 12.0 };
		editor.Options.IndentationSize = 4;

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		Assert.HasCount(3, editor.TextArea.TextView.VisualLines);

		var renderer = new IndentationGuideRenderer(editor.TextArea.TextView);

		Guide[] guides = ReadGuides(Render(renderer, editor.TextArea.TextView));

		Assert.HasCount(3, guides);
		Assert.AreEqual(3, guides.Select(static guide => guide.Top).Distinct().Count());
	}

	[TestMethod]
	public void Draw_WhitespaceOnlyLineAtTheTopOfTheDocument_DrawsNoGuideForIt()
	{
		var editor = new TextEditor { Document = new TextDocument("\r\n    x"), FontSize = 12.0 };
		editor.Options.IndentationSize = 4;

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		Assert.HasCount(2, editor.TextArea.TextView.VisualLines);

		var renderer = new IndentationGuideRenderer(editor.TextArea.TextView);

		Guide[] guides = ReadGuides(Render(renderer, editor.TextArea.TextView));

		Assert.HasCount(1, guides);
		double secondLineTop = editor.TextArea.TextView.VisualLines[1].VisualTop - editor.TextArea.TextView.ScrollOffset.Y;

		Assert.AreEqual(secondLineTop, guides[0].Top, 1.0);
	}

	[TestMethod]
	public void Draw_BlankLineBetweenLinesOfDifferentDepth_TakesOneBodyGuideMore()
	{
		var editor = new TextEditor { Document = new TextDocument("    a\r\n\r\n        b"), FontSize = 12.0 };
		editor.Options.IndentationSize = 4;

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		Assert.HasCount(3, editor.TextArea.TextView.VisualLines);

		var renderer = new IndentationGuideRenderer(editor.TextArea.TextView);

		Guide[] guides = ReadGuides(Render(renderer, editor.TextArea.TextView));
		double blankTop = editor.TextArea.TextView.VisualLines[1].VisualTop - editor.TextArea.TextView.ScrollOffset.Y;

		// The first line draws one guide, the blank line the guide of the shallower block and the guide of its body, and the last line two.
		Assert.HasCount(5, guides);
		Assert.AreEqual(2, guides.Count(guide => Math.Abs(guide.Top - blankTop) < 1.0));
	}

	[TestMethod]
	public void Draw_BlankLineBetweenAFlushLineAndAnIndentedLine_TakesOneGuide()
	{
		var editor = new TextEditor { Document = new TextDocument("a\r\n\r\n    b"), FontSize = 12.0 };
		editor.Options.IndentationSize = 4;

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		Assert.HasCount(3, editor.TextArea.TextView.VisualLines);

		var renderer = new IndentationGuideRenderer(editor.TextArea.TextView);

		Guide[] guides = ReadGuides(Render(renderer, editor.TextArea.TextView));
		double blankTop = editor.TextArea.TextView.VisualLines[1].VisualTop - editor.TextArea.TextView.ScrollOffset.Y;

		Assert.HasCount(2, guides);
		Assert.AreEqual(1, guides.Count(guide => Math.Abs(guide.Top - blankTop) < 1.0));
	}

	[TestMethod]
	public void Draw_ScrolledView_PlacesEachGuideOnItsLine()
	{
		var editor = new TextEditor { Document = new TextDocument(string.Join("\r\n", Enumerable.Repeat("    x", 300))), FontSize = 12.0 };
		editor.Options.IndentationSize = 4;

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		editor.ScrollToLine(150);
		editor.UpdateLayout();

		TextView textView = editor.TextArea.TextView;

		// The premise: the view is scrolled, so the document-relative top of the first visible line is not its viewport top.
		Assert.IsGreaterThan(0.0, textView.ScrollOffset.Y);

		Guide[] guides = ReadGuides(Render(new IndentationGuideRenderer(textView), textView));

		Assert.IsNotEmpty(guides);
		Assert.AreEqual(textView.VisualLines[0].VisualTop - textView.ScrollOffset.Y, guides.Min(guide => guide.Top), 1.0);

		double[] lineTops = [.. textView.VisualLines.Select(visualLine => visualLine.VisualTop - textView.ScrollOffset.Y)];

		Assert.IsTrue(guides.All(guide => lineTops.Any(top => Math.Abs(guide.Top - top) < 1.0)), "Every guide starts on the top of a visible line.");
	}

	[TestMethod]
	public void Draw_UsesTheAssignedPen()
	{
		var editor = new TextEditor { Document = new TextDocument("    x"), FontSize = 12.0 };
		editor.Options.IndentationSize = 4;

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		Pen pen = CreatePen(Colors.Red);
		var renderer = new IndentationGuideRenderer(editor.TextArea.TextView) { Pen = pen };

		DrawingGroup? drawing = Render(renderer, editor.TextArea.TextView);

		Assert.IsNotNull(drawing);
		Assert.HasCount(1, drawing.Children);
		Assert.AreSame(pen, ((GeometryDrawing)drawing.Children[0]).Pen);
	}

	/// <summary>Hosts an editor over a text with nested blocks and a renderer that follows its caret.</summary>
	private (TextEditor Editor, HostWindow Window, IndentationGuideRenderer Renderer, Pen Pen, Pen ActivePen) CreateScopedRenderer()
	{
		var editor = new TextEditor { Document = new TextDocument("a\r\n    b\r\n        c\r\n        d\r\n    e\r\nf"), FontSize = 12.0 };
		editor.Options.IndentationSize = 4;

		HostWindow window = TestHost.ShowInHostWindow(editor);

		Assert.IsNotEmpty(editor.TextArea.TextView.VisualLines);

		Pen pen = CreatePen(Colors.Gray);
		Pen activePen = CreatePen(Colors.Red);

		return (editor, window, new IndentationGuideRenderer(editor.TextArea) { Pen = pen, ActivePen = activePen }, pen, activePen);
	}

	[TestMethod]
	public void Draw_CaretInABlock_MarksTheInnermostGuideOnTheLinesOfTheBlock()
	{
		(TextEditor editor, HostWindow window, IndentationGuideRenderer renderer, Pen pen, Pen activePen) = CreateScopedRenderer();

		using (window)
		using (renderer)
		{
			// The third line holds "c", which sits two levels deep, so its scope is the guide of the second level over lines 3 and 4.
			editor.CaretOffset = editor.Document.GetLineByNumber(3).Offset + 8;

			Guide[] guides = ReadLaidOutGuides(editor, renderer);

			Assert.HasCount(2, guides.Where(guide => guide.Pen == activePen));
			Assert.IsTrue(guides.Where(guide => guide.Pen == activePen).All(guide => guide.X > 1.0));
			Assert.HasCount(4, guides.Where(guide => guide.Pen == pen));
		}
	}

	[TestMethod]
	public void Draw_CaretOnALineThatOpensABlock_MarksTheGuideOfTheBlockBelow()
	{
		(TextEditor editor, HostWindow window, IndentationGuideRenderer renderer, Pen pen, Pen activePen) = CreateScopedRenderer();

		using (window)
		using (renderer)
		{
			editor.CaretOffset = 0;

			Guide[] guides = ReadLaidOutGuides(editor, renderer);

			// The first level runs over lines 2 to 5, and the deeper guides of lines 3 and 4 keep the plain pen.
			Assert.HasCount(4, guides.Where(guide => guide.Pen == activePen));
			Assert.IsTrue(guides.Where(guide => guide.Pen == activePen).All(guide => guide.X < 1.0));
			Assert.HasCount(2, guides.Where(guide => guide.Pen == pen));
		}
	}

	[TestMethod]
	public void Draw_CaretOnALineInNoBlock_MarksNothing()
	{
		(TextEditor editor, HostWindow window, IndentationGuideRenderer renderer, Pen pen, Pen activePen) = CreateScopedRenderer();

		using (window)
		using (renderer)
		{
			editor.CaretOffset = editor.Document.TextLength;

			Guide[] guides = ReadLaidOutGuides(editor, renderer);

			Assert.IsEmpty(guides.Where(guide => guide.Pen == activePen));
			Assert.HasCount(6, guides.Where(guide => guide.Pen == pen));
		}
	}

	[TestMethod]
	public void Draw_MovingTheCaretToAnotherBlock_MovesTheMark()
	{
		(TextEditor editor, HostWindow window, IndentationGuideRenderer renderer, Pen _, Pen activePen) = CreateScopedRenderer();

		using (window)
		using (renderer)
		{
			editor.CaretOffset = editor.Document.GetLineByNumber(3).Offset + 8;

			Assert.HasCount(2, ReadLaidOutGuides(editor, renderer).Where(guide => guide.Pen == activePen));

			editor.CaretOffset = editor.Document.GetLineByNumber(5).Offset + 4;

			// Line 5 sits one level deep, so its scope is the first-level guide over lines 2 to 5.
			Guide[] guides = ReadLaidOutGuides(editor, renderer);

			Assert.HasCount(4, guides.Where(guide => guide.Pen == activePen));
			Assert.IsTrue(guides.Where(guide => guide.Pen == activePen).All(guide => guide.X < 1.0));
		}
	}

	[TestMethod]
	public void Draw_AnEditThatEndsTheBlockEarlier_ShortensTheMarkWithoutAMoveOfTheCaret()
	{
		(TextEditor editor, HostWindow window, IndentationGuideRenderer renderer, Pen _, Pen activePen) = CreateScopedRenderer();

		using (window)
		using (renderer)
		{
			editor.CaretOffset = editor.Document.GetLineByNumber(3).Offset + 8;

			Assert.HasCount(2, ReadLaidOutGuides(editor, renderer).Where(guide => guide.Pen == activePen));

			// Line 4 loses a level, so the second-level guide of the caret's scope ends with line 3.
			editor.Document.Remove(editor.Document.GetLineByNumber(4).Offset, 4);

			Assert.HasCount(1, ReadLaidOutGuides(editor, renderer).Where(guide => guide.Pen == activePen));
		}
	}

	[TestMethod]
	[TestCategory(TestCategories.Performance)]
	public void Draw_TheCaretFarAboveTheView_DrawsFromTheScopeItAlreadyRead()
	{
		string text =
			"class C\r\n{\r\n" + string.Join("\r\n", Enumerable.Range(0, 30_000).Select(static index => $"    int field{index} = 1;")) + "\r\n}";

		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(text, static editor => editor.Options.IndentationSize = 4);

		using (window)
		{
			var renderer = new IndentationGuideRenderer(editor.TextArea);
			TextView textView = editor.TextArea.TextView;

			editor.TextArea.Caret.Line = 3;
			editor.ScrollToLine(25_000);

			TestHost.PumpDispatcher(window.Dispatcher, DispatcherPriority.Background);
			TestHost.PumpDispatcher(window.Dispatcher, DispatcherPriority.Background);

			textView.EnsureVisualLines();

			Assert.IsGreaterThan(20_000, textView.VisualLines[0].FirstDocumentLine.LineNumber);

			// The first draw reads the lines between the caret and the view, and the draws after it read none of them.
			Render(renderer, textView);

			var watch = System.Diagnostics.Stopwatch.StartNew();

			for (int run = 0; run < 20; run++)
				Render(renderer, textView);

			double averageMilliseconds = watch.Elapsed.TotalMilliseconds / 20.0;

			Assert.IsLessThan(5.0, averageMilliseconds, "a draw with the caret far from the view reads the lines between them again");
		}
	}

	[TestMethod]
	public void Draw_ABlockLongerThanOneReadBudget_MarksBothEndsAfterTheViewVisitedEach()
	{
		// The block spans 30,000 lines, so each side of the caret is shorter than the budget of one side and the two sides together are longer.
		string text =
			"class C\r\n{\r\n" + string.Join("\r\n", Enumerable.Range(0, 30_000).Select(static index => $"    int field{index} = 1;")) + "\r\n}";

		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(text, static editor => editor.Options.IndentationSize = 4);

		using (window)
		{
			Pen activePen = CreatePen(Colors.Red);
			var renderer = new IndentationGuideRenderer(editor.TextArea) { Pen = CreatePen(Colors.Gray), ActivePen = activePen };

			using (renderer)
			{
				TextView textView = editor.TextArea.TextView;

				editor.TextArea.Caret.Line = 15_002;

				editor.ScrollToLine(29_990);
				TestHost.PumpDispatcher(window.Dispatcher, DispatcherPriority.Background);
				textView.EnsureVisualLines();

				Assert.IsNotEmpty(ReadGuides(Render(renderer, textView)).Where(guide => guide.Pen == activePen), "The far end below is marked.");

				editor.ScrollToLine(5);
				TestHost.PumpDispatcher(window.Dispatcher, DispatcherPriority.Background);
				textView.EnsureVisualLines();

				Assert.IsNotEmpty(ReadGuides(Render(renderer, textView)).Where(guide => guide.Pen == activePen), "The far end above is marked.");
			}
		}
	}

	[TestMethod]
	public void MovingTheCaretToAnotherLine_InvalidatesTheGuideLayerWithoutBuildingTheVisualLinesAgain()
	{
		(TextEditor editor, HostWindow window, IndentationGuideRenderer renderer, Pen _, Pen _) = CreateScopedRenderer();

		using (window)
		using (renderer)
		{
			TextView textView = editor.TextArea.TextView;
			var counter = new LineTransformerCounter();

			textView.LineTransformers.Add(counter);
			textView.EnsureVisualLines();

			int built = counter.Count;

			Assert.IsGreaterThan(0, built);

			// A transformer runs for every visual line that the view builds, so a view that redrew all of its lines would run it again.
			editor.CaretOffset = editor.Document.GetLineByNumber(3).Offset + 8;
			textView.EnsureVisualLines();

			Assert.AreEqual(built, counter.Count);
		}
	}

	private sealed class LineTransformerCounter : IVisualLineTransformer
	{
		public int Count { get; private set; }
		public void Transform(ITextRunConstructionContext context, IList<VisualLineElement> elements) => Count++;
	}

	[TestMethod]
	public void Draw_WithoutATextArea_MarksNothing()
	{
		var editor = new TextEditor { Document = new TextDocument("a\r\n    b\r\n    c"), FontSize = 12.0 };
		editor.Options.IndentationSize = 4;

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		Pen pen = CreatePen(Colors.Gray);
		Pen activePen = CreatePen(Colors.Red);

		var renderer = new IndentationGuideRenderer(editor.TextArea.TextView) { Pen = pen, ActivePen = activePen };

		editor.CaretOffset = editor.Document.GetLineByNumber(2).Offset + 4;

		Guide[] guides = ReadLaidOutGuides(editor, renderer);

		Assert.HasCount(2, guides);
		Assert.IsTrue(guides.All(guide => guide.Pen == pen));
	}

	[TestMethod]
	public void Dispose_StopsFollowingTheCaret_AndDoesNotFailTwice()
	{
		(TextEditor editor, HostWindow window, IndentationGuideRenderer renderer, Pen _, Pen _) = CreateScopedRenderer();

		using (window)
		{
			renderer.Dispose();
			renderer.Dispose();

			editor.CaretOffset = editor.Document.GetLineByNumber(3).Offset;
		}

		new IndentationGuideRenderer(new TextView()).Dispose();
	}

	[TestMethod]
	public void TheRenderer_AttachesItselfInTheConstructorAndDetachesInDispose_OfEitherConstructor()
	{
		var textView = new TextView();
		var forView = new IndentationGuideRenderer(textView);

		Assert.AreEqual(1, textView.BackgroundRenderers.Count(item => ReferenceEquals(item, forView)));

		forView.Dispose();
		forView.Dispose();

		Assert.IsFalse(textView.BackgroundRenderers.Contains(forView));

		(TextEditor editor, HostWindow window, IndentationGuideRenderer scoped, Pen _, Pen _) = CreateScopedRenderer();

		using (window)
		{
			Assert.AreEqual(1, editor.TextArea.TextView.BackgroundRenderers.Count(item => ReferenceEquals(item, scoped)));

			scoped.Dispose();

			Assert.IsFalse(editor.TextArea.TextView.BackgroundRenderers.Contains(scoped));
		}
	}

	[TestMethod]
	public void Constructor_NullTextArea_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new IndentationGuideRenderer((TextArea)null!));

	[TestMethod]
	public void Constructor_NullTextView_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new IndentationGuideRenderer((TextView)null!));

	[TestMethod]
	public void Draw_WithoutAVisualLineState_DrawsNothing()
	{
		var textView = new TextView();
		Assert.IsEmpty(ReadGuides(Render(new IndentationGuideRenderer(textView), textView)));
	}

	/// <summary>
	/// Draws the guides after the view laid its lines out again, which a caret that changes line invalidates.
	/// </summary>
	private Guide[] ReadLaidOutGuides(TextEditor editor, IndentationGuideRenderer renderer)
	{
		editor.TextArea.TextView.EnsureVisualLines();
		return ReadGuides(Render(renderer, editor.TextArea.TextView));
	}

	private static Guide[] ReadGuides(DrawingGroup? drawing)
	{
		if (drawing is null)
			return [];

		return
		[
			.. drawing
				.Children.OfType<GeometryDrawing>()
				.Select(static guide =>
				{
					Rect bounds = guide.Geometry!.Bounds;
					return new Guide(X: bounds.X, Top: bounds.Top, Bottom: bounds.Bottom, Pen: guide.Pen);
				}),
		];
	}

	private readonly record struct Guide(double X, double Top, double Bottom, Pen? Pen);
}
