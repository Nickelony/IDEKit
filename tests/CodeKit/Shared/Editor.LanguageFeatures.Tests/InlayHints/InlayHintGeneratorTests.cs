using Nickelony.CodeKit.LanguageFeatures.InlayHints;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
#if AVALONIA
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Rendering;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.InlayHints;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Rendering;
using Nickelony.CodeKit.LanguageFeatures.Wpf.InlayHints;
using LogicalDirection = System.Windows.Documents.LogicalDirection;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies that the generator draws the hints between the characters of a laid-out text view, and that the caret
/// crosses them.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class InlayHintGeneratorTests
{
	// The hint of the first argument stands before the `1` at offset 4, so the visual line reads `foo(` + hint + `1, 2)`.
	private const string Source = "foo(1, 2)\nbar";

	private static (TextEditor Editor, InlayHintGenerator Generator, HostWindow Window) CreateHosted(string text = Source)
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(text);
		var generator = new InlayHintGenerator(editor.TextArea.TextView);

		editor.TextArea.TextView.ElementGenerators.Add(generator);
		editor.TextArea.TextView.LineTransformers.Add(generator);

		return (editor, generator, window);
	}

	private static VisualLine FirstVisualLine(TextEditor editor)
	{
		editor.TextArea.TextView.EnsureVisualLines();
		return editor.TextArea.TextView.GetVisualLine(1) ?? throw new InvalidOperationException("The first visual line is not available.");
	}

	private static VisualLineElement HintElement(VisualLine line) =>
		line.Elements.Single(element => element is FormattedTextElement && element.DocumentLength == 0);

	[TestMethod]
	public void SetHints_DrawsTheLabelWithoutChangingTheText()
	{
		(TextEditor editor, InlayHintGenerator generator, HostWindow window) = CreateHosted();

		using (window)
		{
			VisualLine line = FirstVisualLine(editor);
			int unhintedLength = line.VisualLength;

			generator.SetHints(new TextRange(0, Source.Length), [new InlayHint(4, "a:", InlayHintKind.Parameter) { PaddingRight = true }]);

			line = FirstVisualLine(editor);

			Assert.AreEqual(Source, editor.Text, "A hint never enters the document.");
			Assert.AreEqual(unhintedLength + 1, line.VisualLength, "The hint takes one visual column of its own.");
			Assert.AreEqual(0, HintElement(line).DocumentLength);
			Assert.AreEqual(4, HintElement(line).RelativeTextOffset);
		}
	}

	[TestMethod]
	public void SetHints_StylesTheHintAndNotTheText()
	{
		(TextEditor editor, InlayHintGenerator generator, HostWindow window) = CreateHosted();

		using (window)
		{
			generator.Style = new TextRunStyle(Foreground: Brushes.Red, IsBold: false, IsItalic: true, TextDecorations: null);
			generator.SetHints(new TextRange(0, Source.Length), [new InlayHint(4, "a:", InlayHintKind.Parameter)]);

			VisualLine line = FirstVisualLine(editor);

			Assert.AreEqual(Brushes.Red, HintElement(line).TextRunProperties.ForegroundBrush);
			Assert.AreNotEqual(Brushes.Red, line.Elements.First(element => element.DocumentLength > 0).TextRunProperties.ForegroundBrush);
		}
	}

	[TestMethod]
	public void TheCaret_CrossesAHintAndTheNextCharacterInOneStep_InBothDirections()
	{
		(TextEditor editor, InlayHintGenerator generator, HostWindow window) = CreateHosted();

		using (window)
		{
			generator.SetHints(new TextRange(0, Source.Length), [new InlayHint(4, "a:", InlayHintKind.Parameter)]);

			VisualLine line = FirstVisualLine(editor);

			int beforeHint = HintElement(line).VisualColumn;
			int afterHint = beforeHint + 1;

			// Without the hint the caret goes from column 4 to 5; with it, the same step lands after the character the hint stands before.
			Assert.AreEqual(
				afterHint + 1,

				line.GetNextCaretPosition(
					visualColumn: beforeHint,
					direction: LogicalDirection.Forward,
					mode: CaretPositioningMode.Normal,
					allowVirtualSpace: false
				)
			);

			// From the far side of the hint, a step back lands before the character that precedes the hint.
			Assert.AreEqual(
				beforeHint - 1,

				line.GetNextCaretPosition(
					visualColumn: afterHint,
					direction: LogicalDirection.Backward,
					mode: CaretPositioningMode.Normal,
					allowVirtualSpace: false
				)
			);

			// From after the character that follows the hint, a step back lands on the far side of the hint, which is the offset the hint stands at.
			Assert.AreEqual(
				afterHint,

				line.GetNextCaretPosition(
					visualColumn: afterHint + 1,
					direction: LogicalDirection.Backward,
					mode: CaretPositioningMode.Normal,
					allowVirtualSpace: false
				)
			);
		}
	}

	[TestMethod]
	public void TheCaret_BeforeAHintAtTheEndOfALine_StopsAfterItAsTheLastStopOfTheLine()
	{
		(TextEditor editor, InlayHintGenerator generator, HostWindow window) = CreateHosted();

		using (window)
		{
			// The hint stands at the end of the first line, after the closing parenthesis.
			generator.SetHints(new TextRange(0, Source.Length), [new InlayHint(9, ": nil", InlayHintKind.Type)]);

			VisualLine line = FirstVisualLine(editor);

			int beforeHint = HintElement(line).VisualColumn;

			Assert.AreEqual(
				line.VisualLength,

				line.GetNextCaretPosition(
					visualColumn: beforeHint,
					direction: LogicalDirection.Forward,
					mode: CaretPositioningMode.Normal,
					allowVirtualSpace: false
				)
			);

			Assert.AreEqual(
				-1,

				line.GetNextCaretPosition(
					visualColumn: line.VisualLength,
					direction: LogicalDirection.Forward,
					mode: CaretPositioningMode.Normal,
					allowVirtualSpace: false
				)
			);
		}
	}

	[TestMethod]
	public void SetHints_ReplacesTheHintsInsideTheRangeAndKeepsTheOnesOutside()
	{
		(TextEditor editor, InlayHintGenerator generator, HostWindow window) = CreateHosted();

		using (window)
		{
			var inside = new InlayHint(4, "a:");
			var outside = new InlayHint(11, "b:");

			generator.SetHints(new TextRange(0, Source.Length), [inside, outside]);
			Assert.HasCount(2, generator.Hints);

			generator.SetHints(new TextRange(0, 10), []);

			Assert.AreSame(outside, Assert.ContainsSingle(generator.Hints).Hint);

			generator.SetHints(new TextRange(0, 10), [new InlayHint(6, "c:"), new InlayHint(12, "outside the range:")]);

			Assert.AreSequenceEqual([6, 11], [.. generator.Hints.Select(entry => entry.Offset)]);
		}
	}

	[TestMethod]
	public void AnEdit_MovesTheAnchoredHintWithTheText()
	{
		(TextEditor editor, InlayHintGenerator generator, HostWindow window) = CreateHosted();

		using (window)
		{
			var hint = new InlayHint(4, "a:");

			generator.SetHints(new TextRange(0, Source.Length), [hint]);
			editor.Document.Insert(0, "xx");

			Assert.AreEqual(6, Assert.ContainsSingle(generator.Hints).Offset);
		}
	}

	[TestMethod]
	public void SetHints_WithHintsAtOneOffset_DrawsOneElementWithTheLabelsInOrder()
	{
		(TextEditor editor, InlayHintGenerator generator, HostWindow window) = CreateHosted();

		using (window)
		{
			VisualLine line = FirstVisualLine(editor);
			int unhintedLength = line.VisualLength;

			generator.SetHints(new TextRange(0, Source.Length), [new InlayHint(4, "a:"), new InlayHint(4, "b:")]);

			line = FirstVisualLine(editor);

			Assert.AreEqual(unhintedLength + 1, line.VisualLength);
			Assert.AreEqual(1, line.Elements.Count(element => element is FormattedTextElement && element.DocumentLength == 0));
		}
	}

	[TestMethod]
	public void SetHints_WithANullList_Throws()
	{
		(TextEditor _, InlayHintGenerator generator, HostWindow window) = CreateHosted();

		using (window)
			Assert.ThrowsExactly<ArgumentNullException>(() => generator.SetHints(new TextRange(0, 1), null!));
	}
}
