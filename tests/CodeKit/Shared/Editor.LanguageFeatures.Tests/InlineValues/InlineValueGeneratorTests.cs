using Nickelony.CodeKit.LanguageFeatures.InlineValues;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
#if AVALONIA
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Rendering;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.InlineValues;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Rendering;
using Nickelony.CodeKit.LanguageFeatures.Wpf.InlineValues;
using LogicalDirection = System.Windows.Documents.LogicalDirection;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies that the generator draws the values at the end of the lines of a laid-out text view, and that the caret
/// passes them by.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class InlineValueGeneratorTests
{
	// The lines start at the offsets 0, 12 and 24.
	private const string Source = "local a = 1\nlocal b = a\nprint(b)";

	private static (TextEditor Editor, InlineValueGenerator Generator, HostWindow Window) CreateHosted(string text = Source)
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(text);
		var generator = new InlineValueGenerator(editor.TextArea.TextView);

		editor.TextArea.TextView.ElementGenerators.Add(generator);
		editor.TextArea.TextView.LineTransformers.Add(generator);

		return (editor, generator, window);
	}

	private static VisualLine VisualLineOf(TextEditor editor, int lineNumber)
	{
		editor.TextArea.TextView.EnsureVisualLines();

		return editor.TextArea.TextView.GetVisualLine(lineNumber)
			?? throw new InvalidOperationException($"Visual line {lineNumber} is not available.");
	}

	private static IEnumerable<VisualLineElement> Runs(VisualLine line) =>
		line.Elements.Where(element => element is FormattedTextElement && element.DocumentLength == 0);

	private static ResolvedInlineValue Value(int offset, string text) => new(new TextRange(offset, 1), text);

	[TestMethod]
	public void SetValues_DrawsOneRunAfterTheLastCharacterOfTheLine_WithoutChangingTheText()
	{
		(TextEditor editor, InlineValueGenerator generator, HostWindow window) = CreateHosted();

		using (window)
		{
			int plainLength = VisualLineOf(editor, 1).VisualLength;

			generator.SetValues(new TextRange(0, Source.Length), [Value(6, "a = 1")]);

			VisualLine line = VisualLineOf(editor, 1);
			VisualLineElement run = Assert.ContainsSingle(Runs(line));

			Assert.AreEqual(Source, editor.Text, "A value never enters the document.");
			Assert.AreEqual(plainLength + 1, line.VisualLength, "The run takes one visual column of its own.");
			Assert.AreEqual(0, run.DocumentLength);
			Assert.AreEqual(11, run.RelativeTextOffset, "The run stands after the eleven characters of the line.");
			Assert.IsEmpty(Runs(VisualLineOf(editor, 2)), "A line without a value draws nothing.");
		}
	}

	[TestMethod]
	public void SetValues_TheValuesOfOneLineShareOneRun_AndEachLineDrawsItsOwn()
	{
		(TextEditor editor, InlineValueGenerator generator, HostWindow window) = CreateHosted();

		using (window)
		{
			int plainLength = VisualLineOf(editor, 2).VisualLength;

			generator.SetValues(new TextRange(0, Source.Length), [Value(18, "b = 1"), Value(22, "a = 1"), Value(30, "b = 2")]);

			Assert.IsEmpty(Runs(VisualLineOf(editor, 1)));
			Assert.AreEqual(plainLength + 1, VisualLineOf(editor, 2).VisualLength);
			Assert.AreEqual(1, Runs(VisualLineOf(editor, 2)).Count());
			Assert.AreEqual(1, Runs(VisualLineOf(editor, 3)).Count());
		}
	}

	[TestMethod]
	public void SetValues_StylesTheRunAndNotTheText()
	{
		(TextEditor editor, InlineValueGenerator generator, HostWindow window) = CreateHosted();

		using (window)
		{
			generator.Style = new TextRunStyle(Foreground: Brushes.Red, IsBold: false, IsItalic: true, TextDecorations: null);
			generator.SetValues(new TextRange(0, Source.Length), [Value(6, "a = 1")]);

			VisualLine line = VisualLineOf(editor, 1);

			Assert.AreEqual(Brushes.Red, Assert.ContainsSingle(Runs(line)).TextRunProperties.ForegroundBrush);
			Assert.AreNotEqual(Brushes.Red, line.Elements.First(element => element.DocumentLength > 0).TextRunProperties.ForegroundBrush);
		}
	}

	[TestMethod]
	public void TheCaret_AtTheEndOfTheText_TakesOneStepAcrossTheRun_AndAStepBackSkipsIt()
	{
		(TextEditor editor, InlineValueGenerator generator, HostWindow window) = CreateHosted();

		using (window)
		{
			generator.SetValues(new TextRange(0, Source.Length), [Value(6, "a = 1")]);

			VisualLine line = VisualLineOf(editor, 1);

			int endOfText = Runs(line).Single().VisualColumn;
			int afterRun = line.VisualLength;

			Assert.AreEqual(11, endOfText);

			// The text view gives the end of a line one stop of its own, which lies after the run and stands at the same offset as the end of the text.
			Assert.AreEqual(
				afterRun,

				line.GetNextCaretPosition(
					visualColumn: endOfText,
					direction: LogicalDirection.Forward,
					mode: CaretPositioningMode.Normal,
					allowVirtualSpace: false
				)
			);

			Assert.AreEqual(
				-1,

				line.GetNextCaretPosition(
					visualColumn: afterRun,
					direction: LogicalDirection.Forward,
					mode: CaretPositioningMode.Normal,
					allowVirtualSpace: false
				)
			);

			// A step back from either side of the run lands before the last character, so the run costs no key press going back.
			Assert.AreEqual(
				endOfText - 1,

				line.GetNextCaretPosition(
					visualColumn: endOfText,
					direction: LogicalDirection.Backward,
					mode: CaretPositioningMode.Normal,
					allowVirtualSpace: false
				)
			);

			Assert.AreEqual(
				endOfText - 1,

				line.GetNextCaretPosition(
					visualColumn: afterRun,
					direction: LogicalDirection.Backward,
					mode: CaretPositioningMode.Normal,
					allowVirtualSpace: false
				)
			);
		}
	}

	[TestMethod]
	public void SetValues_ReplacesTheValuesThatStartInsideTheRange_AndKeepsTheOnesOutside()
	{
		(TextEditor editor, InlineValueGenerator generator, HostWindow window) = CreateHosted();

		using (window)
		{
			generator.SetValues(new TextRange(0, Source.Length), [Value(6, "a = 1"), Value(30, "b = 2")]);
			Assert.HasCount(2, generator.Values);

			generator.SetValues(new TextRange(0, 12), []);

			Assert.AreEqual("b = 2", Assert.ContainsSingle(generator.Values).Text);

			generator.SetValues(new TextRange(0, 12), [Value(18, "outside the range"), Value(7, "c = 3")]);

			Assert.AreSequenceEqual([7, 30], generator.Values.Select(entry => entry.Range.Offset));
		}
	}

	[TestMethod]
	public void SetValues_LeavesOutAValueBeyondTheTextOrWithoutText()
	{
		(TextEditor editor, InlineValueGenerator generator, HostWindow window) = CreateHosted();

		using (window)
		{
			generator.SetValues(
				new TextRange(0, Source.Length + 10),
				[Value(Source.Length, "past the text"), Value(6, string.Empty), Value(7, "kept")]
			);

			Assert.AreEqual("kept", Assert.ContainsSingle(generator.Values).Text);
		}
	}

	[TestMethod]
	public void AnEdit_MovesTheAnchoredValueWithTheTextItDescribes()
	{
		(TextEditor editor, InlineValueGenerator generator, HostWindow window) = CreateHosted();

		using (window)
		{
			generator.SetValues(new TextRange(0, Source.Length), [Value(18, "b = 1")]);
			editor.Document.Insert(0, "xx\n");

			(TextRange range, string text) = Assert.ContainsSingle(generator.Values);

			Assert.AreEqual(21, range.Offset);
			Assert.AreEqual("b = 1", text);
			Assert.AreEqual(1, Runs(VisualLineOf(editor, 3)).Count(), "The value stays on the line of the text it describes.");
		}
	}

	[TestMethod]
	public void SetValues_ALineBreakInsideAValue_IsDrawnAsASpace_SoTheValueStaysOnOneLine()
	{
		(TextEditor editor, InlineValueGenerator generator, HostWindow window) = CreateHosted();

		using (window)
		{
			int plainLength = VisualLineOf(editor, 1).VisualLength;

			generator.SetValues(new TextRange(0, Source.Length), [Value(6, "first\nsecond")]);

			Assert.AreEqual(plainLength + 1, VisualLineOf(editor, 1).VisualLength);
			Assert.AreEqual(3, editor.Document.LineCount);
		}
	}

	[TestMethod]
	public void SetValues_WithANullList_Throws()
	{
		(TextEditor _, InlineValueGenerator generator, HostWindow window) = CreateHosted();

		using (window)
			Assert.ThrowsExactly<ArgumentNullException>(() => generator.SetValues(new TextRange(0, 1), null!));
	}

	[TestMethod]
	public void Constructor_WithoutATextView_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new InlineValueGenerator(null!));
}
