#if AVALONIA
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Rendering;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.SemanticTokens;
using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.CodeKit.Text;
using Brush = Avalonia.Media.IBrush;
using FontWeights = Avalonia.Media.FontWeight;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Rendering;
using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.CodeKit.LanguageFeatures.Wpf.SemanticTokens;
using Nickelony.CodeKit.Text;
using Brush = System.Windows.Media.Brush;
using FontWeights = System.Windows.FontWeights;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

public sealed partial class SemanticTokensColorizerTests
{
	private const string FourLines = "one two\nthree four\nfive six\nseven eight";

	[TestMethod]
	public void Redraw_AfterThemeChange_PaintsTheNewStyleWithoutRebuildingTheTokens()
	{
		var resolver = new StubSemanticTokenStyleResolver();
		(TextEditor editor, SemanticTokensColorizer colorizer, HostWindow window) = CreateHostedColorizer("final value = 1", resolver);

		using (window)
		{
			Assert.IsTrue(colorizer.ApplyTokens([CreateToken(0, SemanticTokenTypes.Variable)]));
			Assert.AreEqual(Brushes.Red, GetFirstElementProperties(editor).ForegroundBrush);

			// The theme changes in the resolver only; the styles are read each time the line is drawn, so the redraw shows the new theme.
			resolver.SetStyle(Brushes.Lime, isBold: true);
			editor.TextArea.TextView.Redraw();

			Assert.AreEqual(Brushes.Lime, GetFirstElementProperties(editor).ForegroundBrush);
			Assert.AreEqual(FontWeights.Bold, GetFirstElementProperties(editor).Typeface.Weight);

			// An unchanged push is still a repeat, and the theme the resolver holds stays in effect.
			Assert.IsFalse(colorizer.ApplyTokens([CreateToken(0, SemanticTokenTypes.Variable)]));
			Assert.AreEqual(Brushes.Lime, GetFirstElementProperties(editor).ForegroundBrush);
		}
	}

	[TestMethod]
	public void ApplyTokens_WithIdenticalTokenSet_IsIgnored()
	{
		var resolver = new StubSemanticTokenStyleResolver();
		(TextEditor editor, SemanticTokensColorizer colorizer, HostWindow window) = CreateHostedColorizer("final value = 1", resolver);

		using (window)
		{
			Assert.IsTrue(
				colorizer.ApplyTokens([
					new SemanticToken(new TextRange(0, 5), SemanticTokenTypes.Variable),
					new SemanticToken(new TextRange(6, 5), SemanticTokenTypes.Property),
				])
			);

			// A fresh but equal token set is a repeat: nothing changes, so nothing is redrawn.
			Assert.IsFalse(
				colorizer.ApplyTokens([
					new SemanticToken(new TextRange(0, 5), SemanticTokenTypes.Variable),
					new SemanticToken(new TextRange(6, 5), SemanticTokenTypes.Property),
				])
			);

			Assert.AreEqual(Brushes.Red, GetFirstElementProperties(editor).ForegroundBrush);
		}
	}

	[TestMethod]
	public void ApplyTokens_AfterAnEditOutsideTheTokens_WithTheSetForThatText_IsIgnored()
	{
		var resolver = new StubSemanticTokenStyleResolver();
		(TextEditor editor, SemanticTokensColorizer colorizer, HostWindow window) = CreateHostedColorizer("final value = 1", resolver);

		using (window)
		{
			Assert.IsTrue(colorizer.ApplyTokens([new SemanticToken(new TextRange(0, 5), SemanticTokenTypes.Variable)]));

			// The replaced character lies outside the token, so the token already stands where the set for the edited text puts it.
			editor.Document.Replace(8, 1, "L");

			Assert.IsFalse(colorizer.ApplyTokens([new SemanticToken(new TextRange(0, 5), SemanticTokenTypes.Variable)]));
			Assert.AreEqual(Brushes.Red, GetElementPropertiesAtOffset(editor, 1).ForegroundBrush);
		}
	}

	[TestMethod]
	public void ApplyTokens_AfterAnEditDroppedTheToken_WithTheSameSet_PaintsItAgain()
	{
		var resolver = new StubSemanticTokenStyleResolver();
		(TextEditor editor, SemanticTokensColorizer colorizer, HostWindow window) = CreateHostedColorizer("final value = 1", resolver);

		using (window)
		{
			Assert.IsTrue(colorizer.ApplyTokens([new SemanticToken(new TextRange(0, 5), SemanticTokenTypes.Variable)]));

			// Typing punctuation inside the token drops it, and the set the server computes for the edited text names the word again.
			editor.Document.Insert(2, "(");
			editor.Document.Remove(2, 1);

			Assert.AreNotEqual(Brushes.Red, GetElementPropertiesAtOffset(editor, 1).ForegroundBrush);
			Assert.IsTrue(colorizer.ApplyTokens([new SemanticToken(new TextRange(0, 5), SemanticTokenTypes.Variable)]));
			Assert.AreEqual(Brushes.Red, GetElementPropertiesAtOffset(editor, 1).ForegroundBrush);
		}
	}

	[TestMethod]
	public void ApplyTokens_OnAnotherDocument_PaintsNothingUntilThePushStylesIt()
	{
		var resolver = new StubSemanticTokenStyleResolver();
		(TextEditor editor, SemanticTokensColorizer colorizer, HostWindow window) = CreateHostedColorizer("final value = 1", resolver);

		using (window)
		{
			var token = new SemanticToken(new TextRange(0, 5), SemanticTokenTypes.Variable);

			Assert.IsTrue(colorizer.ApplyTokens([token]));

			Brush? styledForeground = GetFirstElementProperties(editor).ForegroundBrush;

			editor.Document = new TextDocument("final value = 1");

			Brush? unstyledForeground = GetFirstElementProperties(editor).ForegroundBrush;

			// The shown tokens belong to the replaced document, so there is nothing to paint on the new one.
			Assert.AreNotEqual(styledForeground, unstyledForeground);
			Assert.AreEqual(unstyledForeground, GetFirstElementProperties(editor).ForegroundBrush);

			Assert.IsTrue(colorizer.ApplyTokens([token]));
			Assert.AreEqual(styledForeground, GetFirstElementProperties(editor).ForegroundBrush);
		}
	}

	[TestMethod]
	public void ApplyTokens_AfterClear_ReappliesTheSameTokens()
	{
		var resolver = new StubSemanticTokenStyleResolver();
		(TextEditor editor, SemanticTokensColorizer colorizer, HostWindow window) = CreateHostedColorizer("final value = 1", resolver);

		using (window)
		{
			Assert.IsTrue(colorizer.ApplyTokens([new SemanticToken(new TextRange(0, 5), SemanticTokenTypes.Variable)]));
			Assert.IsTrue(colorizer.ClearTokens());

			// With nothing shown there is nothing to recognize as a repeat.
			Assert.IsTrue(colorizer.ApplyTokens([new SemanticToken(new TextRange(0, 5), SemanticTokenTypes.Variable)]));
			Assert.AreEqual(Brushes.Red, GetFirstElementProperties(editor).ForegroundBrush);
		}
	}

	[TestMethod]
	public void ClearTokens_WithoutShownTokens_ReturnsFalse()
	{
		var resolver = new StubSemanticTokenStyleResolver();
		(TextEditor editor, SemanticTokensColorizer colorizer, HostWindow window) = CreateHostedColorizer("final value = 1", resolver);

		using (window)
			Assert.IsFalse(colorizer.ClearTokens());
	}

	[TestMethod]
	public void ApplyTokens_TakesOwnedSnapshot_AndTheStylesFollowTheMovedSpans()
	{
		var resolver = new StubSemanticTokenStyleResolver();
		(TextEditor editor, SemanticTokensColorizer colorizer, HostWindow window) = CreateHostedColorizer("final value = 1", resolver);

		using (window)
		{
			var tokens = new List<SemanticToken> { CreateToken(0, SemanticTokenTypes.Variable) };

			colorizer.ApplyTokens(tokens);

			// Mutating the caller's list after ApplyTokens must not affect the colorizer.
			tokens.Clear();

			Assert.AreEqual(Brushes.Red, GetFirstElementProperties(editor).ForegroundBrush);

			Brush? unstyledForeground = GetElementPropertiesAtOffset(editor, 1).ForegroundBrush;

			// The next style is read where the edit moved the span, not at the token's pushed offset.
			editor.Document.Insert(0, "x ");
			resolver.SetStyle(Brushes.Lime);
			editor.TextArea.TextView.Redraw();

			Assert.AreEqual(unstyledForeground, GetFirstElementProperties(editor).ForegroundBrush);
			Assert.AreEqual(Brushes.Lime, GetElementPropertiesAtOffset(editor, 2).ForegroundBrush);
		}
	}

	[TestMethod]
	public void ApplyTokens_RepeatedIdenticalPush_DoesNotRedraw()
	{
		var resolver = new StubSemanticTokenStyleResolver();
		(TextEditor editor, SemanticTokensColorizer colorizer, HostWindow window) = CreateHostedColorizer("final value = 1", resolver);

		using (window)
		{
			Assert.IsTrue(colorizer.ApplyTokens([new SemanticToken(new TextRange(0, 5), SemanticTokenTypes.Variable)]));

			editor.TextArea.TextView.EnsureVisualLines();
			Assert.IsTrue(editor.TextArea.TextView.VisualLinesValid);

			// A redraw throws the visual lines away, so lines that stay valid prove the repeat redrew nothing.
			Assert.IsFalse(colorizer.ApplyTokens([new SemanticToken(new TextRange(0, 5), SemanticTokenTypes.Variable)]));
			Assert.IsTrue(editor.TextArea.TextView.VisualLinesValid);

			Assert.IsTrue(colorizer.ApplyTokens([new SemanticToken(new TextRange(6, 5), SemanticTokenTypes.Variable)]));
			Assert.IsFalse(editor.TextArea.TextView.VisualLinesValid);
		}
	}

	[TestMethod]
	public void ApplyTokens_ASetThatChangesTheTokenOfOneLine_RedrawsOnlyThatLine()
	{
		var resolver = new StubSemanticTokenStyleResolver();
		resolver.SetStyleFactory(token => new TextRunStyle(Foreground: Brushes.Red, IsBold: false, IsItalic: false, TextDecorations: null));

		(TextEditor editor, SemanticTokensColorizer colorizer, HostWindow window) = CreateHostedColorizer(FourLines, resolver);

		using (window)
		{
			// The first token of each line starts the line, which the redraw of the line before it must not touch.
			Assert.IsTrue(colorizer.ApplyTokens([CreateSpan(0, 3), CreateSpan(8, 5), CreateSpan(19, 4), CreateSpan(28, 5)]));

			VisualLine[] before = GetVisualLines(editor, 4);

			resolver.SetStyleFactory(token => new TextRunStyle(
				Foreground: token.Type == SemanticTokenTypes.Function ? Brushes.Lime : Brushes.Red,
				IsBold: false,
				IsItalic: false,
				TextDecorations: null
			));

			Assert.IsTrue(
				colorizer.ApplyTokens([CreateSpan(0, 3), CreateSpan(8, 5), CreateSpan(19, 4, SemanticTokenTypes.Function), CreateSpan(28, 5)])
			);

			VisualLine[] after = GetVisualLines(editor, 4);

			Assert.AreSame(before[0], after[0]);
			Assert.AreSame(before[1], after[1]);
			Assert.AreNotSame(before[2], after[2]);
			Assert.AreSame(before[3], after[3]);
			Assert.AreEqual(Brushes.Lime, GetPropertiesAt(editor, 19).ForegroundBrush);
		}
	}

	[TestMethod]
	public void ApplyTokens_ATokenAddedAndATokenRemoved_RedrawTheirLinesOnly()
	{
		var resolver = new StubSemanticTokenStyleResolver();
		(TextEditor editor, SemanticTokensColorizer colorizer, HostWindow window) = CreateHostedColorizer(FourLines, resolver);

		using (window)
		{
			Assert.IsTrue(colorizer.ApplyTokens([CreateSpan(0, 3), CreateSpan(8, 5), CreateSpan(19, 4)]));

			VisualLine[] before = GetVisualLines(editor, 4);

			Assert.IsTrue(colorizer.ApplyTokens([CreateSpan(0, 3), CreateSpan(19, 4), CreateSpan(28, 5)]));

			VisualLine[] after = GetVisualLines(editor, 4);

			Assert.AreSame(before[0], after[0]);
			Assert.AreNotSame(before[1], after[1]);
			Assert.AreSame(before[2], after[2]);
			Assert.AreNotSame(before[3], after[3]);
		}
	}

	[TestMethod]
	public void ApplyTokens_ATokenThatSpansLines_RedrawsEveryLineItSpans()
	{
		var resolver = new StubSemanticTokenStyleResolver();
		(TextEditor editor, SemanticTokensColorizer colorizer, HostWindow window) = CreateHostedColorizer(FourLines, resolver);

		using (window)
		{
			Assert.IsTrue(colorizer.ApplyTokens([CreateSpan(0, 3)]));

			VisualLine[] before = GetVisualLines(editor, 4);

			// The token covers the end of the second line, the third line and the start of the fourth.
			Assert.IsTrue(colorizer.ApplyTokens([CreateSpan(0, 3), new SemanticToken(new TextRange(14, 17), SemanticTokenTypes.Variable)]));

			VisualLine[] after = GetVisualLines(editor, 4);

			Assert.AreSame(before[0], after[0]);
			Assert.AreNotSame(before[1], after[1]);
			Assert.AreNotSame(before[2], after[2]);
			Assert.AreNotSame(before[3], after[3]);
		}
	}

	[TestMethod]
	public void ClearTokens_RedrawsOnlyTheLinesThatHeldTokens()
	{
		var resolver = new StubSemanticTokenStyleResolver();
		(TextEditor editor, SemanticTokensColorizer colorizer, HostWindow window) = CreateHostedColorizer(FourLines, resolver);

		using (window)
		{
			Assert.IsTrue(colorizer.ApplyTokens([CreateSpan(0, 3), CreateSpan(19, 4)]));

			VisualLine[] before = GetVisualLines(editor, 4);

			Assert.IsTrue(colorizer.ClearTokens());

			VisualLine[] after = GetVisualLines(editor, 4);

			Assert.AreNotSame(before[0], after[0]);
			Assert.AreSame(before[1], after[1]);
			Assert.AreNotSame(before[2], after[2]);
			Assert.AreSame(before[3], after[3]);
		}
	}

	[TestMethod]
	public void ApplyTokens_WhileTheViewIsDetached_ShowsNothingAndStylesTheDocumentThatArrives()
	{
		// A text view without a document is the documented detached state: tokens cannot be positioned, so
		// nothing is shown and the resolver is not asked until a document exists.
		var textView = new TextView { Document = null };
		var resolver = new StubSemanticTokenStyleResolver();
		var colorizer = new SemanticTokensColorizer(textView, resolver);

		var token = new SemanticToken(new TextRange(0, 5), SemanticTokenTypes.Variable);

		Assert.IsFalse(colorizer.ApplyTokens([token]));
		Assert.IsFalse(colorizer.ClearTokens());
		Assert.AreEqual(0, resolver.ResolveCallCount);

		// Attaching a document makes the next push of the same set a real application.
		textView.Document = new TextDocument("final value = 1");

		Assert.IsTrue(colorizer.ApplyTokens([token]));
		Assert.IsTrue(colorizer.ClearTokens());
	}

	private static SemanticToken CreateSpan(int offset, int length, string type = SemanticTokenTypes.Variable) =>
		new(new TextRange(offset, length), type);

	private static VisualLine[] GetVisualLines(TextEditor editor, int count)
	{
		editor.TextArea.TextView.EnsureVisualLines();

		var lines = new VisualLine[count];

		for (int index = 0; index < count; index++)
		{
			lines[index] =
				editor.TextArea.TextView.GetVisualLine(index + 1)
				?? throw new InvalidOperationException($"Visual line {index + 1} is not available.");
		}

		return lines;
	}
}
