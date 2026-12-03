using Nickelony.CodeKit.Editor.CharacterMarks;
using Nickelony.CodeKit.Editor.Scanning;
#if AVALONIA
using Avalonia;
using Avalonia.Media;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Folding;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.CharacterMarks;
using Brush = Avalonia.Media.IBrush;
using Pen = Avalonia.Media.IPen;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Folding;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.CharacterMarks;
using Brush = System.Windows.Media.Brush;
using Pen = System.Windows.Media.Pen;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// The shared <see cref="CharacterMarkRenderer"/> scenarios that run identically across the editor bindings.
/// </summary>
/// <remarks>
/// A binding supplies the draw-capture hook, because one engine records into a <c>DrawingVisual</c>
/// and the other into a <c>DrawingGroup</c>.
/// </remarks>
public abstract class CharacterMarkRendererTestsBase
{
	// A zero-width space, a right-to-left override and a no-break space between plain letters.
	private const string MarkedText = "a\u200Bb\u202Ec\u00A0d";

	private static readonly CommentSyntax s_cStyle = new("//", new BlockCommentSyntax("/*", "*/"), StringLiteralStyles.DoubleQuoted);

	/// <summary>
	/// Runs the renderer's draw pass into a captured drawing, so the recorded boxes can be inspected.
	/// </summary>
	/// <param name="renderer">The renderer to run.</param>
	/// <param name="textView">The text view to draw against.</param>
	/// <returns>The captured drawing, or <see langword="null"/> when nothing was drawn.</returns>
	protected abstract DrawingGroup? Render(CharacterMarkRenderer renderer, TextView textView);

	private static (TextEditor Editor, HostWindow Window, CharacterMarkRenderer Renderer) CreateHosted(string text)
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(text);

		Assert.IsNotEmpty(editor.TextArea.TextView.VisualLines);

		var renderer = new CharacterMarkRenderer(editor.TextArea);

		// Joining the generators of the view discards its lines, so the pass that follows lays them out with the marks.
		editor.TextArea.TextView.EnsureVisualLines();

		return (editor, window, renderer);
	}

	private static Point CenterOf(Box box) => new(x: box.Bounds.X + (box.Bounds.Width / 2.0), y: box.Bounds.Y + (box.Bounds.Height / 2.0));

	// A change of the options or the document discards the lines of the view, which the layout pass of a running window lays out again.
	private Box[] DrawBoxes(CharacterMarkRenderer renderer, TextView textView)
	{
		textView.EnsureVisualLines();
		return ReadBoxes(Render(renderer, textView));
	}

	private static Box[] ReadBoxes(DrawingGroup? drawing)
	{
		if (drawing is null)
			return [];

		return
		[
			.. drawing
				.Children.OfType<GeometryDrawing>()
				.Select(static drawn => new Box(drawn.Geometry!.Bounds, drawn.Brush, drawn.Pen))
				.OrderBy(static box => box.Bounds.Y)
				.ThenBy(static box => box.Bounds.X),
		];
	}

	private static Color ColorOf(Brush? brush) =>
#if AVALONIA
		((ISolidColorBrush)brush!).Color;
#else
		((SolidColorBrush)brush!).Color;
#endif

	private static VisualLineElement ElementAt(TextEditor editor, int offset)
	{
		editor.TextArea.TextView.EnsureVisualLines();

		VisualLine visualLine = editor.TextArea.TextView.GetVisualLine(1) ?? throw new InvalidOperationException("Visual line 1 is not available.");

		return visualLine.Elements.First(element =>
			element.RelativeTextOffset <= offset && offset < element.RelativeTextOffset + element.DocumentLength
		);
	}

	private static bool HasMarkElement(TextView textView, int lineNumber)
	{
		VisualLine visualLine =
			textView.GetVisualLine(lineNumber) ?? throw new InvalidOperationException($"Visual line {lineNumber} is not available.");

		return visualLine.Elements.Any(static element => element is FormattedTextElement);
	}

	[TestMethod]
	public void ANewRenderer_JoinsTheTextViewAndLeavesTheDocumentAlone()
	{
		(TextEditor editor, HostWindow window, CharacterMarkRenderer renderer) = CreateHosted(MarkedText);

		using (window)
		using (renderer)
		{
			Assert.Contains(renderer, editor.TextArea.TextView.ElementGenerators);
			Assert.Contains(renderer, editor.TextArea.TextView.BackgroundRenderers);
			Assert.AreEqual(MarkedText, editor.Text);
			Assert.AreEqual(KnownLayer.Background, renderer.Layer);
		}
	}

	[TestMethod]
	public void Dispose_LeavesTheTextView()
	{
		(TextEditor editor, HostWindow window, CharacterMarkRenderer renderer) = CreateHosted(MarkedText);

		using (window)
		{
			renderer.Dispose();
			renderer.Dispose();

			Assert.DoesNotContain(renderer, editor.TextArea.TextView.ElementGenerators);
			Assert.DoesNotContain(renderer, editor.TextArea.TextView.BackgroundRenderers);
			Assert.IsEmpty(DrawBoxes(renderer, editor.TextArea.TextView));
		}
	}

	[TestMethod]
	public void Constructor_NullTextArea_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new CharacterMarkRenderer(null!));

	[TestMethod]
	public void Options_Null_Throws()
	{
		(TextEditor _, HostWindow window, CharacterMarkRenderer renderer) = CreateHosted(MarkedText);

		using (window)
		using (renderer)
			Assert.ThrowsExactly<ArgumentNullException>(() => renderer.Options = null!);
	}

	[TestMethod]
	public void MaxTextCharacters_Negative_Throws()
	{
		(TextEditor _, HostWindow window, CharacterMarkRenderer renderer) = CreateHosted(MarkedText);

		using (window)
		using (renderer)
			Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => renderer.MaxTextCharacters = -1);
	}

	[TestMethod]
	public void MarkedCharacters_AreReplacedByAnElementThatHoldsTheCharacter()
	{
		(TextEditor editor, HostWindow window, CharacterMarkRenderer renderer) = CreateHosted(MarkedText);

		using (window)
		using (renderer)
		{
			foreach (int offset in new[] { 1, 3, 5 })
			{
				VisualLineElement element = ElementAt(editor, offset);

				Assert.IsInstanceOfType<FormattedTextElement>(element);
				Assert.AreEqual(1, element.DocumentLength);
				Assert.AreEqual(1, element.VisualLength);
			}

			Assert.IsNotInstanceOfType<FormattedTextElement>(ElementAt(editor, 0));
			Assert.AreEqual(MarkedText, editor.Text);
		}
	}

	[TestMethod]
	public void MarkedCharacters_KeepEveryCaretStopOfTheLine()
	{
		(TextEditor editor, HostWindow window, CharacterMarkRenderer renderer) = CreateHosted(MarkedText);

		using (window)
		using (renderer)
		{
			editor.TextArea.TextView.EnsureVisualLines();

			VisualLine visualLine = editor.TextArea.TextView.GetVisualLine(1)!;

			Assert.AreEqual(MarkedText.Length, visualLine.VisualLength);

			int stops = 0;
			int column = 0;

			while (
				(
					column = visualLine.GetNextCaretPosition(
						visualColumn: column,
						direction: LogicalDirection.Forward,
						mode: CaretPositioningMode.Normal,
						allowVirtualSpace: false
					)
				) >= 0
			)
			{
				stops++;
			}

			Assert.AreEqual(MarkedText.Length, stops);
		}
	}

	[TestMethod]
	public void Draw_EachMarkInTheVisibleLines_DrawsABoxAroundItsLabel()
	{
		(TextEditor editor, HostWindow window, CharacterMarkRenderer renderer) = CreateHosted(MarkedText);

		using (window)
		using (renderer)
		{
			Box[] boxes = DrawBoxes(renderer, editor.TextArea.TextView);

			Assert.HasCount(3, boxes);
			Assert.IsTrue(boxes.All(static box => box.Bounds.Width > 2.0 && box.Bounds.Height > 2.0));
			Assert.IsTrue(boxes.All(static box => box.Fill is not null && box.Pen is not null));

			// The boxes stand in text order, and none lies over another.
			Assert.IsLessThan(boxes[1].Bounds.X, boxes[0].Bounds.Right);
			Assert.IsLessThan(boxes[2].Bounds.X, boxes[1].Bounds.Right);
		}
	}

	[TestMethod]
	public void Draw_TextWithoutAMark_DrawsNothing()
	{
		(TextEditor editor, HostWindow window, CharacterMarkRenderer renderer) = CreateHosted("plain text");

		using (window)
		using (renderer)
			Assert.IsEmpty(DrawBoxes(renderer, editor.TextArea.TextView));
	}

	[TestMethod]
	public void Draw_OnlyTheKindsThatTheOptionsEnable()
	{
		(TextEditor editor, HostWindow window, CharacterMarkRenderer renderer) = CreateHosted(MarkedText);

		using (window)
		using (renderer)
		{
			renderer.Options = CharacterMarkOptions.Default with { MarkInvisibleCharacters = false, MarkNoBreakSpaces = false };

			Assert.HasCount(1, DrawBoxes(renderer, editor.TextArea.TextView));
			Assert.IsNotInstanceOfType<FormattedTextElement>(ElementAt(editor, 1));
			Assert.IsInstanceOfType<FormattedTextElement>(ElementAt(editor, 3));
			Assert.IsNotInstanceOfType<FormattedTextElement>(ElementAt(editor, 5));

			renderer.Options = CharacterMarkOptions.Default;

			Assert.HasCount(3, DrawBoxes(renderer, editor.TextArea.TextView));
		}
	}

	[TestMethod]
	public void Draw_CommentsAndStringsLeftOut_DrawNoBoxInThem()
	{
		const string text = "a\u200B // c\u200B\r\n\"s\u200B\" /* b\u200B */ \u200B";

		(TextEditor editor, HostWindow window, CharacterMarkRenderer renderer) = CreateHosted(text);

		using (window)
		using (renderer)
		{
			renderer.Comments = s_cStyle;

			Assert.HasCount(5, DrawBoxes(renderer, editor.TextArea.TextView));

			renderer.Options = CharacterMarkOptions.Default with { MarkInComments = false };

			Assert.HasCount(3, DrawBoxes(renderer, editor.TextArea.TextView));

			renderer.Options = CharacterMarkOptions.Default with { MarkInComments = false, MarkInStrings = false };

			Assert.HasCount(2, DrawBoxes(renderer, editor.TextArea.TextView));
		}
	}

	[TestMethod]
	public void Draw_AfterAnEdit_FollowsTheNewText()
	{
		(TextEditor editor, HostWindow window, CharacterMarkRenderer renderer) = CreateHosted("ab");

		using (window)
		using (renderer)
		{
			Assert.IsEmpty(DrawBoxes(renderer, editor.TextArea.TextView));

			editor.Document.Insert(1, "\u200B");
			editor.TextArea.TextView.EnsureVisualLines();

			Assert.HasCount(1, DrawBoxes(renderer, editor.TextArea.TextView));

			editor.Document.Remove(1, 1);
			editor.TextArea.TextView.EnsureVisualLines();

			Assert.IsEmpty(DrawBoxes(renderer, editor.TextArea.TextView));
		}
	}

	[TestMethod]
	public void Draw_AMarkInsideACollapsedFold_DrawsNoBox_AndTheOneAfterItStaysBoxed()
	{
		const string text = "start {\n\ta\u200Bb;\n}\nend\u200B\n";

		(TextEditor editor, HostWindow window, CharacterMarkRenderer renderer) = CreateHosted(text);

		using (window)
		using (renderer)
		{
			TextView textView = editor.TextArea.TextView;

			Assert.HasCount(2, DrawBoxes(renderer, textView));

			var manager = FoldingManager.Install(editor.TextArea);

			FoldingSection section = manager.CreateFolding(
				text.IndexOf('{', StringComparison.Ordinal) + 1,
				text.IndexOf('}', StringComparison.Ordinal)
			);

			section.IsFolded = true;

			Assert.HasCount(1, DrawBoxes(renderer, textView));

			section.IsFolded = false;

			Assert.HasCount(2, DrawBoxes(renderer, textView));
		}
	}

	[TestMethod]
	public void Draw_AnEditThatOpensACommentAboveAMark_LeavesNoElementOnTheLinesItDidNotTouch_AndAnEditThatClosesItBringsTheMarkBack()
	{
		const string text = "a\nb\nc​d\n*/\n";

		(TextEditor editor, HostWindow window, CharacterMarkRenderer renderer) = CreateHosted(text);

		using (window)
		using (renderer)
		{
			TextView textView = editor.TextArea.TextView;

			renderer.Comments = s_cStyle;
			renderer.Options = CharacterMarkOptions.Default with { MarkInComments = false };

			Assert.HasCount(1, DrawBoxes(renderer, textView));
			Assert.IsTrue(HasMarkElement(textView, lineNumber: 3));

			// The comment opens at the end of line 1, so line 3 sits inside it and its mark is left out.
			editor.Document.Insert(1, "/*");

			Assert.IsEmpty(DrawBoxes(renderer, textView));
			Assert.IsFalse(HasMarkElement(textView, lineNumber: 3));

			editor.Document.Remove(1, 2);

			Assert.HasCount(1, DrawBoxes(renderer, textView));
			Assert.IsTrue(HasMarkElement(textView, lineNumber: 3));
		}
	}

	[TestMethod]
	public void Draw_ADocumentLongerThanTheBound_ShowsNoMarks()
	{
		(TextEditor editor, HostWindow window, CharacterMarkRenderer renderer) = CreateHosted(MarkedText);

		using (window)
		using (renderer)
		{
			renderer.MaxTextCharacters = MarkedText.Length - 1;

			Assert.IsEmpty(DrawBoxes(renderer, editor.TextArea.TextView));
			Assert.IsNotInstanceOfType<FormattedTextElement>(ElementAt(editor, 1));

			renderer.MaxTextCharacters = MarkedText.Length;

			Assert.HasCount(3, DrawBoxes(renderer, editor.TextArea.TextView));
		}
	}

	[TestMethod]
	public void HandleTextChanged_AnEditOfADocumentLongerThanTheBound_KeepsTheLinesItDidNotTouch()
	{
		(TextEditor editor, HostWindow window, CharacterMarkRenderer renderer) = CreateHosted("x\u200B\ny\nz\n");

		using (window)
		using (renderer)
		{
			TextView textView = editor.TextArea.TextView;

			renderer.MaxTextCharacters = 40;
			textView.EnsureVisualLines();

			editor.Document.Insert(editor.Document.GetLineByNumber(3).EndOffset, new string('q', 50));
			textView.EnsureVisualLines();

			for (int keystroke = 0; keystroke < 3; keystroke++)
			{
				VisualLine untouched = textView.GetVisualLine(2)!;

				editor.Document.Insert(editor.Document.GetLineByNumber(3).EndOffset, "w");

				Assert.IsFalse(
					untouched.IsDisposed,
					"A document over the bound has no marks to rescan, so an edit redraws only the lines it touched."
				);

				textView.EnsureVisualLines();
			}
		}
	}

	[TestMethod]
	public void Draw_UsesTheColorsOfItsKeys_AndFollowsAnOverrideOnTheWindow()
	{
		(TextEditor editor, HostWindow window, CharacterMarkRenderer renderer) = CreateHosted("a\u200Bb");

		using (window)
		using (renderer)
		{
			Box light = DrawBoxes(renderer, editor.TextArea.TextView).Single();

			Assert.AreEqual(Color.FromArgb(a: 0x26, r: 0xBD, g: 0x9B, b: 0x03), ColorOf(light.Fill));
			Assert.AreEqual(Color.FromRgb(0xBD, 0x9B, 0x03), ColorOf(light.Pen!.Brush));

			window.Resources[EditorResourceKeys.CharacterMarkRendererBackground] = new SolidColorBrush(Color.FromRgb(1, 2, 3));
			window.Resources[EditorResourceKeys.CharacterMarkRendererBorderBrush] = new SolidColorBrush(Color.FromRgb(4, 5, 6));

#if AVALONIA
			TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);
#else
			TestHost.PumpDispatcher(window.Dispatcher, DispatcherPriority.Background);
#endif

			Box overridden = DrawBoxes(renderer, editor.TextArea.TextView).Single();

			Assert.AreEqual(Color.FromRgb(1, 2, 3), ColorOf(overridden.Fill));
			Assert.AreEqual(Color.FromRgb(4, 5, 6), ColorOf(overridden.Pen!.Brush));
		}
	}

	[TestMethod]
	public void Tooltip_PointerOverAMark_ShowsItsCodePointAndName()
	{
		(TextEditor editor, HostWindow window, CharacterMarkRenderer renderer) = CreateHosted(MarkedText);

		using (window)
		using (renderer)
		{
			TextView textView = editor.TextArea.TextView;

			using var presenter = new CharacterMarkTooltipPresenter(
				textView,
				() => CharacterMarkOperations.Scan(MarkedText, CharacterMarkOptions.Default)
			);

			Box[] boxes = DrawBoxes(renderer, textView);

			presenter.Update(CenterOf(boxes[1]));

			Assert.AreEqual("U+202E RIGHT-TO-LEFT OVERRIDE", presenter.ShownDescription);

			presenter.Update(CenterOf(boxes[2]));

			Assert.AreEqual("U+00A0 NO-BREAK SPACE", presenter.ShownDescription);

			presenter.Update(new Point(x: 0.5, y: boxes[0].Bounds.Y + 2.0));

			Assert.IsNull(presenter.ShownDescription);
		}
	}

	[TestMethod]
	public void Tooltip_PointerLeavesTheMark_ClosesIt()
	{
		(TextEditor editor, HostWindow window, CharacterMarkRenderer renderer) = CreateHosted(MarkedText);

		using (window)
		using (renderer)
		{
			TextView textView = editor.TextArea.TextView;

			using var presenter = new CharacterMarkTooltipPresenter(
				textView,
				() => CharacterMarkOperations.Scan(MarkedText, CharacterMarkOptions.Default)
			);

			Box box = DrawBoxes(renderer, textView)[0];

			presenter.Update(CenterOf(box));

			Assert.AreEqual("U+200B ZERO WIDTH SPACE", presenter.ShownDescription);

			presenter.Update(new Point(x: box.Bounds.Right + 400.0, y: box.Bounds.Y + 2.0));

			Assert.IsNull(presenter.ShownDescription);
		}
	}

	[TestMethod]
	public void Tooltip_TheLayoutOfTheLinesChanging_ClosesIt()
	{
		(TextEditor editor, HostWindow window, CharacterMarkRenderer renderer) = CreateHosted(MarkedText);

		using (window)
		using (renderer)
		{
			TextView textView = editor.TextArea.TextView;

			using var presenter = new CharacterMarkTooltipPresenter(
				textView,
				() => CharacterMarkOperations.Scan(MarkedText, CharacterMarkOptions.Default)
			);

			presenter.Update(CenterOf(DrawBoxes(renderer, textView)[0]));

			Assert.IsNotNull(presenter.ShownDescription);

			textView.Redraw();
			textView.EnsureVisualLines();

			Assert.IsNull(presenter.ShownDescription);
		}
	}

	private readonly record struct Box(Rect Bounds, Brush? Fill, Pen? Pen);
}
