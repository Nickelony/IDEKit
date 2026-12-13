#if AVALONIA
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Folding;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Folding;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Folding;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Folding;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// The shared <see cref="FoldingChevronMargin"/> scenarios that run identically across the editor bindings.
/// </summary>
/// <remarks>
/// A binding supplies the engine-specific operations through the hooks below: running the margin's
/// draw pass into a throwaway drawing, counting the chevrons that drawing holds, and pressing the margin
/// at a row. The property registrations stay in each binding's own suite, because the engines expose their metadata
/// in different shapes.
/// </remarks>
public abstract class FoldingChevronMarginTestsBase
{
	private const string Text = "alpha\nbeta\ngamma\ndelta";

	/// <summary>Creates the margin that the pointer scenarios press and move over.</summary>
	/// <returns>A margin that reads the pointer the way the binding's scenarios script it.</returns>
	protected virtual FoldingChevronMargin CreateMargin() => new();

	/// <summary>Runs the margin's draw pass into a throwaway drawing.</summary>
	/// <param name="margin">The margin whose draw pass runs.</param>
	/// <returns>The recorded drawing, or <see langword="null"/> when the margin drew nothing.</returns>
	protected abstract DrawingGroup? Draw(FoldingChevronMargin margin);

	/// <summary>Counts the chevrons a recorded drawing holds, one per drawn chevron.</summary>
	/// <param name="drawing">The drawing to inspect.</param>
	/// <returns>The number of chevrons.</returns>
	protected abstract int CountChevrons(DrawingGroup drawing);

	/// <summary>Presses the margin with the left button at a row of its own coordinate space.</summary>
	/// <param name="margin">The margin to press.</param>
	/// <param name="rowTop">The top of the pressed row in the margin's coordinate space.</param>
	/// <returns><see langword="true"/> when the margin handled the press; otherwise, <see langword="false"/>.</returns>
	protected abstract bool Press(FoldingChevronMargin margin, double rowTop);

	/// <summary>
	/// Moves the pointer over the text area of an editor, over its gutter or over its text, and lets the text area see
	/// the move.
	/// </summary>
	/// <param name="editor">The editor whose text area receives the move.</param>
	/// <param name="overGutter">
	/// <see langword="true"/> to move over the gutter; otherwise, <see langword="false"/> to move over the text.
	/// </param>
	protected abstract void MovePointerOver(TextEditor editor, bool overGutter);

	/// <summary>Raises the event that the text area of an editor gets when the pointer leaves it.</summary>
	/// <param name="editor">The editor whose text area the pointer leaves.</param>
	protected abstract void LeaveTextArea(TextEditor editor);

	private static readonly TimeSpan s_fullFade = TimeSpan.FromSeconds(1.0);

	/// <summary>
	/// Rests the pointer on the margin and lets the fade finish, so the chevrons of the expanded folds show in full.
	/// </summary>
	/// <param name="margin">The margin to reveal.</param>
	private static void Reveal(FoldingChevronMargin margin)
	{
		margin.TrackPointer();
		margin.AdvanceFade(s_fullFade);
	}

	[TestMethod]
	public void FoldingManager_Default_IsNull()
	{
		// The margin reads its folds from the manager a host installs, so it shows nothing on its own.
		Assert.IsNull(new FoldingChevronMargin().FoldingManager);
	}

	[TestMethod]
	public void ChevronPen_WithoutATheme_IsThePenOfTheFallbacks()
	{
		var pen = new FoldingChevronMargin().ChevronPen;

		Assert.AreEqual(1.4, pen.Thickness);
#if AVALONIA
		Assert.AreEqual(Color.FromArgb(a: 0xB4, r: 0x80, g: 0x80, b: 0x80), ((ISolidColorBrush)pen.Brush!).Color);
#else
		Assert.AreEqual(Color.FromArgb(a: 0xB4, r: 0x80, g: 0x80, b: 0x80), ((SolidColorBrush)pen.Brush).Color);
#endif
	}

	[TestMethod]
	public void ChevronPen_AssignedNull_ReturnsToThePenOfTheKeys()
	{
		var margin = new FoldingChevronMargin();
		var themed = margin.ChevronPen;

		margin.ChevronPen = CreateUnthemedPen();

		Assert.AreNotSame(themed, margin.ChevronPen);

		margin.ChevronPen = null;

		Assert.AreSame(themed, margin.ChevronPen);
	}

	private static Pen CreateUnthemedPen() => new(new SolidColorBrush(Colors.Red), 3.0);

	[TestMethod]
	public void ExpandedChevrons_Default_IsOnGutterHover() =>
		Assert.AreEqual(FoldingChevronMode.OnGutterHover, new FoldingChevronMargin().ExpandedChevrons);

	[TestMethod]
	public void FadeDuration_Default_IsHalfASecond() => Assert.AreEqual(TimeSpan.FromMilliseconds(500.0), new FoldingChevronMargin().FadeDuration);

	[TestMethod]
	public void FadeDuration_Negative_IsRefused()
	{
		var margin = new FoldingChevronMargin();
		Assert.Throws<ArgumentException>(() => margin.FadeDuration = TimeSpan.FromMilliseconds(-1.0));
	}

	[TestMethod]
	public void Draw_WithoutAFoldingManager_DrawsNothing()
	{
		var editor = new TextEditor { Document = new TextDocument(Text), FontSize = 12.0 };
		var margin = new FoldingChevronMargin();

		using var host = new HostedMarginTestHost(editor, margin);

		Assert.IsNull(Draw(margin));
	}

	[TestMethod]
	public void Draw_AnExpandedFold_DrawsNoChevronUntilThePointerRestsOnTheGutter()
	{
		var editor = new TextEditor { Document = new TextDocument(Text), FontSize = 12.0 };
		var margin = new FoldingChevronMargin();

		using var host = new HostedMarginTestHost(editor, margin);

		margin.FoldingManager = InstallManager(editor, (5, 16));

		Assert.IsNull(Draw(margin));

		Reveal(margin);
		DrawingGroup? drawing = Draw(margin);

		Assert.IsNotNull(drawing);
		Assert.AreEqual(1, CountChevrons(drawing));
	}

	[TestMethod]
	public void Draw_ACollapsedFold_DrawsItsChevronWithoutThePointer()
	{
		var editor = new TextEditor { Document = new TextDocument(Text), FontSize = 12.0 };
		var margin = new FoldingChevronMargin();

		using var host = new HostedMarginTestHost(editor, margin);

		FoldingManager manager = InstallManager(editor, (5, 16));

		margin.FoldingManager = manager;
		manager.AllFoldings.First().IsFolded = true;

		SettleLayout(editor);

		DrawingGroup? drawing = Draw(margin);

		Assert.IsNotNull(drawing);
		Assert.AreEqual(1, CountChevrons(drawing));
	}

	[TestMethod]
	public void Draw_PointerOnTheMargin_DrawsTheChevronOfEveryFoldInTheView()
	{
		var editor = new TextEditor { Document = new TextDocument(Text), FontSize = 12.0 };
		var margin = new FoldingChevronMargin();

		using var host = new HostedMarginTestHost(editor, margin);

		margin.FoldingManager = InstallManager(editor, (5, 16), (16, 22));
		Reveal(margin);

		DrawingGroup? drawing = Draw(margin);

		Assert.IsNotNull(drawing);
		Assert.AreEqual(2, CountChevrons(drawing), "Each of the two folds shows its chevron.");

		margin.ForgetPointer();
		margin.AdvanceFade(s_fullFade);

		Assert.IsNull(Draw(margin));
	}

	[TestMethod]
	public void Draw_WhileTheFadeIsUnderway_DrawsTheChevronOfAnExpandedFold()
	{
		var editor = new TextEditor { Document = new TextDocument(Text), FontSize = 12.0 };
		var margin = new FoldingChevronMargin();

		using var host = new HostedMarginTestHost(editor, margin);

		margin.FoldingManager = InstallManager(editor, (5, 16));
		margin.TrackPointer();
		margin.AdvanceFade(TimeSpan.FromMilliseconds(250.0));

		DrawingGroup? drawing = Draw(margin);

		Assert.IsNotNull(drawing);
		Assert.AreEqual(1, CountChevrons(drawing));

		margin.AdvanceFade(s_fullFade);
	}

	[TestMethod]
	public void GetExpandedOpacity_WhenThePointerEntersAndLeavesTheGutter_FollowsTheFadeInBothDirections()
	{
		var margin = new FoldingChevronMargin();

		margin.TrackPointer();

		Assert.AreEqual(0.0, margin.GetExpandedOpacity());

		margin.AdvanceFade(TimeSpan.FromMilliseconds(250.0));

		Assert.AreEqual(
			expected: 0.5,
			actual: margin.GetExpandedOpacity(),
			delta: 1e-9,
			message: "Half of the default duration is half of the progress."
		);

		margin.AdvanceFade(TimeSpan.FromMilliseconds(250.0));

		Assert.AreEqual(1.0, margin.GetExpandedOpacity());

		margin.ForgetPointer();
		margin.AdvanceFade(TimeSpan.FromMilliseconds(250.0));

		Assert.AreEqual(0.5, margin.GetExpandedOpacity(), delta: 1e-9);

		margin.AdvanceFade(TimeSpan.FromMilliseconds(250.0));

		Assert.AreEqual(0.0, margin.GetExpandedOpacity());
	}

	[TestMethod]
	public void GetExpandedOpacity_WithAZeroFadeDuration_ShowsAndHidesAtOnce()
	{
		var margin = new FoldingChevronMargin { FadeDuration = TimeSpan.Zero };

		margin.TrackPointer();

		Assert.AreEqual(1.0, margin.GetExpandedOpacity());

		margin.ForgetPointer();

		Assert.AreEqual(0.0, margin.GetExpandedOpacity());
	}

	[TestMethod]
	public void Draw_AnExpandedFold_WithTheChevronsAlways_DrawsItsChevronWithoutThePointer()
	{
		var editor = new TextEditor { Document = new TextDocument(Text), FontSize = 12.0 };
		var margin = new FoldingChevronMargin { ExpandedChevrons = FoldingChevronMode.Always };

		using var host = new HostedMarginTestHost(editor, margin);

		margin.FoldingManager = InstallManager(editor, (5, 16));

		DrawingGroup? drawing = Draw(margin);

		Assert.IsNotNull(drawing);
		Assert.AreEqual(1, CountChevrons(drawing));
	}

	[TestMethod]
	public void Draw_WithTheChevronsNever_DrawsTheChevronOfACollapsedFoldOnly()
	{
		var editor = new TextEditor { Document = new TextDocument(Text), FontSize = 12.0 };
		var margin = new FoldingChevronMargin { ExpandedChevrons = FoldingChevronMode.Never };

		using var host = new HostedMarginTestHost(editor, margin);

		FoldingManager manager = InstallManager(editor, (5, 16));

		margin.FoldingManager = manager;
		Reveal(margin);

		Assert.IsNull(Draw(margin), "No expanded fold shows a chevron.");

		manager.AllFoldings.First().IsFolded = true;
		SettleLayout(editor);

		DrawingGroup? drawing = Draw(margin);

		Assert.IsNotNull(drawing);
		Assert.AreEqual(1, CountChevrons(drawing), "The collapsed fold keeps its chevron.");
	}

	[TestMethod]
	public void TheTextArea_WhenThePointerMovesOverTheGutterAndThenOverTheText_RevealsAndHidesTheChevrons()
	{
		var editor = new TextEditor { Document = new TextDocument(Text), FontSize = 12.0 };
		FoldingChevronMargin margin = CreateMargin();

		using var host = new HostedMarginTestHost(editor, margin);

		margin.FoldingManager = InstallManager(editor, (5, 16));

		MovePointerOver(editor, overGutter: true);
		margin.AdvanceFade(s_fullFade);

		Assert.AreEqual(1.0, margin.GetExpandedOpacity(), "A move anywhere over the gutter reveals the chevrons, not only a move over the margin.");

		MovePointerOver(editor, overGutter: false);
		margin.AdvanceFade(s_fullFade);

		Assert.AreEqual(0.0, margin.GetExpandedOpacity(), "A move over the text hides them.");

		MovePointerOver(editor, overGutter: true);
		margin.AdvanceFade(s_fullFade);
		LeaveTextArea(editor);
		margin.AdvanceFade(s_fullFade);

		Assert.AreEqual(0.0, margin.GetExpandedOpacity(), "The pointer that leaves the text area hides them.");
	}

	[TestMethod]
	public void Draw_AFoldThatStartsAboveTheView_DrawsNothing()
	{
		TextDocument document = new(string.Join("\n", Enumerable.Repeat("text", 400)));

		var editor = new TextEditor { Document = document, FontSize = 12.0 };
		var margin = new FoldingChevronMargin();

		using var host = new HostedMarginTestHost(editor, margin);

		margin.FoldingManager = InstallManager(editor, (4, 9));

		editor.ScrollToLine(200);
		SettleLayout(editor);

		Reveal(margin);

		Assert.IsNull(Draw(margin));
	}

	[TestMethod]
	public void Draw_AFoldThatStartsAtTheFirstCharacterOfALine_DrawsItsChevron()
	{
		// The fold starts on the first character of the second line, which the lookup of a line's folds must still find.
		var editor = new TextEditor { Document = new TextDocument(Text), FontSize = 12.0 };
		var margin = new FoldingChevronMargin();

		using var host = new HostedMarginTestHost(editor, margin);

		margin.FoldingManager = InstallManager(editor, (6, 16));
		Reveal(margin);

		DrawingGroup? drawing = Draw(margin);

		Assert.IsNotNull(drawing);
		Assert.AreEqual(1, CountChevrons(drawing));
	}

	[TestMethod]
	public void Press_OnTheFirstLineOfAFoldThatStartsAtItsFirstCharacter_TogglesIt()
	{
		var editor = new TextEditor { Document = new TextDocument(Text), FontSize = 12.0 };
		FoldingChevronMargin margin = CreateMargin();

		using var host = new HostedMarginTestHost(editor, margin);

		FoldingManager manager = InstallManager(editor, (6, 16));
		FoldingSection fold = manager.AllFoldings.First();

		margin.FoldingManager = manager;

		Assert.IsTrue(Press(margin, GetRowTop(editor, lineNumber: 2)), "The margin handles the press on the fold's first line.");
		Assert.IsTrue(fold.IsFolded);
	}

	[TestMethod]
	public void Press_OnTheFirstLineOfAFold_TogglesIt()
	{
		var editor = new TextEditor { Document = new TextDocument(Text), FontSize = 12.0 };
		FoldingChevronMargin margin = CreateMargin();

		using var host = new HostedMarginTestHost(editor, margin);

		FoldingManager manager = InstallManager(editor, (5, 16));
		FoldingSection fold = manager.AllFoldings.First();

		margin.FoldingManager = manager;

		Assert.IsTrue(Press(margin, GetRowTop(editor, lineNumber: 1)), "The margin handles the press that toggles a fold.");
		Assert.IsTrue(fold.IsFolded);

		SettleLayout(editor);

		Assert.IsTrue(Press(margin, GetRowTop(editor, lineNumber: 1)), "The margin handles the press that expands the fold again.");
		Assert.IsFalse(fold.IsFolded);
	}

	[TestMethod]
	public void Press_OnARowThatStartsNoFold_TogglesNoFold()
	{
		var editor = new TextEditor { Document = new TextDocument(Text), FontSize = 12.0 };
		FoldingChevronMargin margin = CreateMargin();

		using var host = new HostedMarginTestHost(editor, margin);

		FoldingManager manager = InstallManager(editor, (5, 16));
		FoldingSection fold = manager.AllFoldings.First();

		margin.FoldingManager = manager;

		Press(margin, GetRowTop(editor, lineNumber: 3));

		Assert.IsFalse(fold.IsFolded);
	}

	/// <summary>
	/// Installs a folding manager and the folds it shows, which also adds the editor's own folding margin
	/// beside the chevron margin.
	/// </summary>
	/// <param name="editor">The editor whose folds the manager serves.</param>
	/// <param name="folds">The start and end offsets of each fold.</param>
	/// <returns>The installed manager.</returns>
	private static FoldingManager InstallManager(TextEditor editor, params (int StartOffset, int EndOffset)[] folds)
	{
		var manager = FoldingManager.Install(editor.TextArea);

		manager.UpdateFoldings(folds.Select(fold => new NewFolding(fold.StartOffset, fold.EndOffset)), firstErrorOffset: -1);

		// Installing the manager and changing its folds invalidates the visual lines, which the draw pass and the line lookup both require.
		SettleLayout(editor);

		return manager;
	}

	/// <summary>
	/// Lays the editor out again and pumps the dispatcher until the text view has rebuilt its visual lines.
	/// </summary>
	/// <param name="editor">The editor to settle.</param>
	private static void SettleLayout(TextEditor editor)
	{
		editor.UpdateLayout();
		DispatcherTestHelpers.PumpUntil(() => editor.TextArea.TextView.VisualLinesValid);
	}

	/// <summary>Returns the top of a line's text row in the margin's coordinate space.</summary>
	/// <param name="editor">The editor that holds the line.</param>
	/// <param name="lineNumber">The one-based number of the line.</param>
	/// <returns>The top of the row relative to the viewport.</returns>
	private static double GetRowTop(TextEditor editor, int lineNumber)
	{
		TextView textView = editor.TextArea.TextView;
		VisualLine line = textView.VisualLines.First(visualLine => visualLine.FirstDocumentLine.LineNumber == lineNumber);

		return line.VisualTop - textView.VerticalOffset + 2.0;
	}
}
