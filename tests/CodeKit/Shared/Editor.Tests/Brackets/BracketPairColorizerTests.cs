using Nickelony.CodeKit.Editor.Brackets;
using Nickelony.CodeKit.Editor.Scanning;
#if AVALONIA
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Brackets;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Brackets;
using Brush = System.Windows.Media.Brush;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class BracketPairColorizerTests
{
	private static readonly Brush[] s_depthBrushes = [Brushes.Gold, Brushes.Orchid];

	private static (TextEditor Editor, BracketPairColorizer Colorizer, HostWindow Window) CreateHosted(string text)
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(text);

		var colorizer = new BracketPairColorizer(editor.TextArea)
		{
			PairBrushes = s_depthBrushes,
			UnmatchedBrush = Brushes.Red,
			MatchBackground = Brushes.Gray,
		};

		return (editor, colorizer, window);
	}

	private static VisualLineElementTextRunProperties GetPropertiesAt(TextEditor editor, int offset)
	{
		editor.TextArea.TextView.EnsureVisualLines();

		int lineNumber = editor.Document.GetLineByOffset(offset).LineNumber;

		VisualLine visualLine =
			editor.TextArea.TextView.GetVisualLine(lineNumber) ?? throw new InvalidOperationException($"Visual line {lineNumber} is not available.");

		int relativeOffset = offset - visualLine.FirstDocumentLine.Offset;

		foreach (VisualLineElement element in visualLine.Elements)
		{
			if (relativeOffset < element.DocumentLength)
				return element.TextRunProperties;

			relativeOffset -= element.DocumentLength;
		}

		throw new InvalidOperationException($"No visual line element exists at offset {offset}.");
	}

	[TestMethod]
	public void ANewColorizer_ChangesNothing()
	{
		(TextEditor editor, BracketPairColorizer colorizer, HostWindow window) = CreateHosted("(a)");

		using (window)
		using (colorizer)
		{
			Brush? plain = GetPropertiesAt(editor, 1).ForegroundBrush;

			Assert.IsFalse(colorizer.IsPairColoringEnabled);
			Assert.IsFalse(colorizer.IsMatchHighlightEnabled);
			Assert.AreEqual(plain, GetPropertiesAt(editor, 0).ForegroundBrush);
			Assert.AreEqual(plain, GetPropertiesAt(editor, 2).ForegroundBrush);
		}
	}

	[TestMethod]
	public void PairColoring_GivesEachDepthItsBrushAndCyclesThem()
	{
		(TextEditor editor, BracketPairColorizer colorizer, HostWindow window) = CreateHosted("(a[b{c}])");

		using (window)
		using (colorizer)
		{
			Brush? plain = GetPropertiesAt(editor, 1).ForegroundBrush;

			colorizer.IsPairColoringEnabled = true;

			Assert.AreEqual(Brushes.Gold, GetPropertiesAt(editor, 0).ForegroundBrush);
			Assert.AreEqual(Brushes.Orchid, GetPropertiesAt(editor, 2).ForegroundBrush);
			Assert.AreEqual(Brushes.Gold, GetPropertiesAt(editor, 4).ForegroundBrush);
			Assert.AreEqual(Brushes.Gold, GetPropertiesAt(editor, 6).ForegroundBrush);
			Assert.AreEqual(Brushes.Orchid, GetPropertiesAt(editor, 7).ForegroundBrush);
			Assert.AreEqual(Brushes.Gold, GetPropertiesAt(editor, 8).ForegroundBrush);
			Assert.AreEqual(plain, GetPropertiesAt(editor, 1).ForegroundBrush);
		}
	}

	[TestMethod]
	public void PairColoring_MarksAnUnmatchedBracket()
	{
		(TextEditor editor, BracketPairColorizer colorizer, HostWindow window) = CreateHosted("(a))");

		using (window)
		using (colorizer)
		{
			colorizer.IsPairColoringEnabled = true;

			Assert.AreEqual(Brushes.Gold, GetPropertiesAt(editor, 0).ForegroundBrush);
			Assert.AreEqual(Brushes.Gold, GetPropertiesAt(editor, 2).ForegroundBrush);
			Assert.AreEqual(Brushes.Red, GetPropertiesAt(editor, 3).ForegroundBrush);
		}
	}

	[TestMethod]
	public void PairColoring_SkipsBracketsInStringsAndComments()
	{
		(TextEditor editor, BracketPairColorizer colorizer, HostWindow window) = CreateHosted("f(\"(\") -- )");

		using (window)
		using (colorizer)
		{
			colorizer.Comments = new CommentSyntax("--", null, StringLiteralStyles.DoubleQuoted);
			colorizer.IsPairColoringEnabled = true;

			Brush? plain = GetPropertiesAt(editor, 0).ForegroundBrush;

			Assert.AreEqual(Brushes.Gold, GetPropertiesAt(editor, 1).ForegroundBrush);
			Assert.AreEqual(plain, GetPropertiesAt(editor, 3).ForegroundBrush);
			Assert.AreEqual(Brushes.Gold, GetPropertiesAt(editor, 5).ForegroundBrush);
			Assert.AreEqual(plain, GetPropertiesAt(editor, 10).ForegroundBrush);
		}
	}

	[TestMethod]
	public void PairColoring_RecolorsLaterLinesWhenAnEditChangesTheirDepth()
	{
		(TextEditor editor, BracketPairColorizer colorizer, HostWindow window) = CreateHosted("a\n(b)\nc");

		using (window)
		using (colorizer)
		{
			colorizer.IsPairColoringEnabled = true;

			Assert.AreEqual(Brushes.Gold, GetPropertiesAt(editor, 2).ForegroundBrush);

			// An opener on the first line puts the pair of the second line one level deeper.
			editor.Document.Insert(1, "(");

			Assert.AreEqual(Brushes.Orchid, GetPropertiesAt(editor, 3).ForegroundBrush);
		}
	}

	[TestMethod]
	public void PairColoring_RecolorsLinesWhenAnEditSwapsWhichBracketsAreCode_AndLeavesTheDepthsAsTheyWere()
	{
		(TextEditor editor, BracketPairColorizer colorizer, HostWindow window) = CreateHosted("x\n(a)\n\"\"\"\n(b)\n\"\"\"");

		using (window)
		using (colorizer)
		{
			colorizer.Comments = new CommentSyntax(lineCommentDelimiter: null, blockComment: null, StringLiteralStyles.TripleDoubleQuoted);
			colorizer.IsPairColoringEnabled = true;

			Brush? plain = GetPropertiesAt(editor, 0).ForegroundBrush;

			Assert.AreEqual(Brushes.Gold, GetPropertiesAt(editor, 2).ForegroundBrush);
			Assert.AreEqual(plain, GetPropertiesAt(editor, 10).ForegroundBrush);

			// A triple quote on the first line puts the first pair inside a string and the second pair outside it, with the same depths.
			editor.Document.Insert(1, "\"\"\"");

			Assert.AreEqual(plain, GetPropertiesAt(editor, 5).ForegroundBrush);
			Assert.AreEqual(Brushes.Gold, GetPropertiesAt(editor, 13).ForegroundBrush);
		}
	}

	[TestMethod]
	public void MatchHighlight_MarksTheBracketAtTheCaretAndItsPartner()
	{
		(TextEditor editor, BracketPairColorizer colorizer, HostWindow window) = CreateHosted("(a)b");

		using (window)
		using (colorizer)
		{
			colorizer.IsMatchHighlightEnabled = true;
			editor.CaretOffset = 0;

			Assert.AreEqual(Brushes.Gray, GetPropertiesAt(editor, 0).BackgroundBrush);
			Assert.AreEqual(Brushes.Gray, GetPropertiesAt(editor, 2).BackgroundBrush);
			Assert.AreNotEqual(Brushes.Gray, GetPropertiesAt(editor, 1).BackgroundBrush);

			editor.CaretOffset = 3;

			Assert.AreEqual(Brushes.Gray, GetPropertiesAt(editor, 2).BackgroundBrush);
			Assert.AreEqual(Brushes.Gray, GetPropertiesAt(editor, 0).BackgroundBrush);

			editor.CaretOffset = 4;

			Assert.AreNotEqual(Brushes.Gray, GetPropertiesAt(editor, 0).BackgroundBrush);
			Assert.AreNotEqual(Brushes.Gray, GetPropertiesAt(editor, 2).BackgroundBrush);
		}
	}

	[TestMethod]
	public void MatchHighlight_LeavesAnUnmatchedBracketPlain()
	{
		(TextEditor editor, BracketPairColorizer colorizer, HostWindow window) = CreateHosted("(a");

		using (window)
		using (colorizer)
		{
			colorizer.IsMatchHighlightEnabled = true;
			editor.CaretOffset = 0;

			Assert.AreNotEqual(Brushes.Gray, GetPropertiesAt(editor, 0).BackgroundBrush);
		}
	}

	[TestMethod]
	public void TheColors_OfABracket_LeaveAnElementWithoutTextAtItsOffsetPlain()
	{
		(TextEditor editor, BracketPairColorizer colorizer, HostWindow window) = CreateHosted("f(a)");

		using (window)
		using (colorizer)
		{
			// An inlay hint stands in front of the closing bracket and holds no text, so the colors of the bracket are not its colors.
			editor.TextArea.TextView.ElementGenerators.Add(new ElementWithoutTextGenerator(offset: 3));

			colorizer.IsPairColoringEnabled = true;
			colorizer.IsMatchHighlightEnabled = true;
			editor.CaretOffset = 4;

			editor.TextArea.TextView.EnsureVisualLines();

			VisualLine line = editor.TextArea.TextView.GetVisualLine(1) ?? throw new InvalidOperationException("The visual line is not available.");
			VisualLineElementTextRunProperties hint = line.Elements.Single(element => element.DocumentLength == 0).TextRunProperties;

			Assert.AreEqual(Brushes.Gray, GetPropertiesAt(editor, 3).BackgroundBrush, "The closing bracket takes the match background.");
			Assert.AreNotEqual(Brushes.Gray, hint.BackgroundBrush);
			Assert.AreNotEqual(Brushes.Gold, hint.ForegroundBrush);
		}
	}

	[TestMethod]
	public void MatchHighlight_FollowsAnEditThatMovesThePair()
	{
		(TextEditor editor, BracketPairColorizer colorizer, HostWindow window) = CreateHosted("(a)");

		using (window)
		using (colorizer)
		{
			colorizer.IsMatchHighlightEnabled = true;
			editor.CaretOffset = 0;

			editor.Document.Insert(0, "xx");
			editor.CaretOffset = 2;

			Assert.AreEqual(Brushes.Gray, GetPropertiesAt(editor, 2).BackgroundBrush);
			Assert.AreEqual(Brushes.Gray, GetPropertiesAt(editor, 4).BackgroundBrush);
		}
	}

	[TestMethod]
	public void MatchHighlight_AfterTheDocumentIsSwapped_DropsTheHighlightOfTheOldOffsets()
	{
		(TextEditor editor, BracketPairColorizer colorizer, HostWindow window) = CreateHosted("(a)");

		using (window)
		using (colorizer)
		{
			colorizer.IsMatchHighlightEnabled = true;
			editor.CaretOffset = 0;

			Assert.AreEqual(Brushes.Gray, GetPropertiesAt(editor, 2).BackgroundBrush);

			// The new text has an unmatched bracket at each offset that the old pair held.
			editor.Document = new TextDocument("(b(c");

			Assert.AreNotEqual(Brushes.Gray, GetPropertiesAt(editor, 0).BackgroundBrush);
			Assert.AreNotEqual(Brushes.Gray, GetPropertiesAt(editor, 2).BackgroundBrush);
		}
	}

	[TestMethod]
	public void MaxTextCharacters_DefaultsToAValueThatKeepsEachKeystrokeCheap()
	{
		(TextEditor _, BracketPairColorizer colorizer, HostWindow window) = CreateHosted(string.Empty);

		using (window)
		using (colorizer)
			Assert.AreEqual(200_000, colorizer.MaxTextCharacters);
	}

	[TestMethod]
	public void Pairs_AddAKindOfBracketToTheColoring()
	{
		(TextEditor editor, BracketPairColorizer colorizer, HostWindow window) = CreateHosted("<a>");

		using (window)
		using (colorizer)
		{
			Brush? plain = GetPropertiesAt(editor, 0).ForegroundBrush;

			colorizer.IsPairColoringEnabled = true;

			Assert.AreEqual(plain, GetPropertiesAt(editor, 0).ForegroundBrush);

			colorizer.Pairs = [.. BracketOperations.StandardPairs, new BracketPair('<', '>')];

			Assert.AreEqual(Brushes.Gold, GetPropertiesAt(editor, 0).ForegroundBrush);
			Assert.AreEqual(Brushes.Gold, GetPropertiesAt(editor, 2).ForegroundBrush);
		}
	}

	[TestMethod]
	public void Pairs_RejectInvalidKinds()
	{
		(TextEditor _, BracketPairColorizer colorizer, HostWindow window) = CreateHosted("");

		using (window)
		using (colorizer)
		{
			Assert.ThrowsExactly<ArgumentNullException>(() => colorizer.Pairs = null!);
			Assert.ThrowsExactly<ArgumentException>(() => colorizer.Pairs = [new BracketPair('|', '|')]);
		}
	}

	[TestMethod]
	public void MaxTextCharacters_StopsTheColoringOfALongerDocument()
	{
		(TextEditor editor, BracketPairColorizer colorizer, HostWindow window) = CreateHosted("(a)");

		using (window)
		using (colorizer)
		{
			Brush? plain = GetPropertiesAt(editor, 1).ForegroundBrush;

			colorizer.IsPairColoringEnabled = true;
			colorizer.MaxTextCharacters = 2;

			Assert.AreEqual(plain, GetPropertiesAt(editor, 0).ForegroundBrush);

			colorizer.MaxTextCharacters = 3;

			Assert.AreEqual(Brushes.Gold, GetPropertiesAt(editor, 0).ForegroundBrush);
		}
	}

	[TestMethod]
	public void Dispose_RemovesTheColorizerAndItsColors()
	{
		(TextEditor editor, BracketPairColorizer colorizer, HostWindow window) = CreateHosted("(a)");

		using (window)
		{
			Brush? plain = GetPropertiesAt(editor, 1).ForegroundBrush;

			colorizer.IsPairColoringEnabled = true;

			Assert.AreEqual(Brushes.Gold, GetPropertiesAt(editor, 0).ForegroundBrush);

			colorizer.Dispose();
			colorizer.Dispose();

			Assert.IsFalse(editor.TextArea.TextView.LineTransformers.Contains(colorizer));
			Assert.AreEqual(plain, GetPropertiesAt(editor, 0).ForegroundBrush);
		}
	}

	[TestMethod]
	public void MoveToEnd_AfterAnotherTransformerWasAdded_GivesTheBracketColorsBackTheirPriority()
	{
		(TextEditor editor, BracketPairColorizer colorizer, HostWindow window) = CreateHosted("(a)");

		using (window)
		using (colorizer)
		{
			colorizer.IsPairColoringEnabled = true;

			var later = new ForegroundTransformer(Brushes.Blue);

			editor.TextArea.TextView.LineTransformers.Add(later);
			editor.TextArea.TextView.Redraw();

			Assert.AreEqual(Brushes.Blue, GetPropertiesAt(editor, 0).ForegroundBrush, "A transformer added later wins over the colorizer.");

			colorizer.MoveToEnd();

			Assert.AreSame(colorizer, editor.TextArea.TextView.LineTransformers[^1]);
			Assert.AreEqual(Brushes.Gold, GetPropertiesAt(editor, 0).ForegroundBrush);
		}
	}

	[TestMethod]
	public void MoveToEnd_ForAColorizerThatIsLastOrDisposed_ChangesNothing()
	{
		(TextEditor editor, BracketPairColorizer colorizer, HostWindow window) = CreateHosted("(a)");

		using (window)
		{
			IList<IVisualLineTransformer> transformers = editor.TextArea.TextView.LineTransformers;

			colorizer.MoveToEnd();

			Assert.AreSame(colorizer, transformers[^1]);

			colorizer.Dispose();
			transformers.Add(new ForegroundTransformer(Brushes.Blue));

			int count = transformers.Count;

			colorizer.MoveToEnd();

			Assert.AreEqual(count, transformers.Count);
			Assert.IsFalse(transformers.Contains(colorizer), "A disposed colorizer does not join the list again.");
		}
	}

	private sealed class ForegroundTransformer(Brush brush) : DocumentColorizingTransformer
	{
		protected override void ColorizeLine(DocumentLine line) =>
			ChangeLinePart(line.Offset, line.EndOffset, element => element.TextRunProperties.SetForegroundBrush(brush));
	}

	[TestMethod]
	public void TheBrushProperties_RejectInvalidValues()
	{
		(TextEditor _, BracketPairColorizer colorizer, HostWindow window) = CreateHosted("");

		using (window)
		using (colorizer)
		{
			Assert.ThrowsExactly<ArgumentException>(() => colorizer.PairBrushes = []);
			Assert.ThrowsExactly<ArgumentException>(() => colorizer.PairBrushes = [Brushes.Gold, null!]);
			Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => colorizer.MaxTextCharacters = -1);
		}
	}

	[TestMethod]
	public void TheBrushProperties_AssignedNull_ReturnToTheBrushesOfTheKeys()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor("");

		using (window)
		using (var colorizer = new BracketPairColorizer(editor.TextArea))
		{
			IReadOnlyList<Brush> themedPairs = colorizer.PairBrushes;

			Brush themedUnmatched = colorizer.UnmatchedBrush;
			Brush themedMatch = colorizer.MatchBackground;

			colorizer.PairBrushes = s_depthBrushes;
			colorizer.UnmatchedBrush = Brushes.Red;
			colorizer.MatchBackground = Brushes.Gray;

			Assert.AreEqual(2, colorizer.PairBrushes.Count);
			Assert.AreSame(Brushes.Red, colorizer.UnmatchedBrush);

			colorizer.PairBrushes = null;
			colorizer.UnmatchedBrush = null;
			colorizer.MatchBackground = null;

			Assert.HasCount(3, colorizer.PairBrushes);
			Assert.AreSame(themedPairs[0], colorizer.PairBrushes[0]);
			Assert.AreSame(themedUnmatched, colorizer.UnmatchedBrush);
			Assert.AreSame(themedMatch, colorizer.MatchBackground);
		}
	}

	[TestMethod]
	public void Constructor_NullTextArea_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new BracketPairColorizer(null!));

	/// <summary>Puts one zero-length element with a label at an offset, as an inlay hint does.</summary>
	private sealed class ElementWithoutTextGenerator(int offset) : VisualLineElementGenerator
	{
		public override int GetFirstInterestedOffset(int startOffset)
		{
			bool isInThisLine =
				offset >= CurrentContext.VisualLine.FirstDocumentLine.Offset && offset <= CurrentContext.VisualLine.LastDocumentLine.EndOffset;

			return isInThisLine && startOffset <= offset ? offset : -1;
		}

		public override VisualLineElement ConstructElement(int elementOffset) => new FormattedTextElement("hint", 0);
	}
}
