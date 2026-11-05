#if AVALONIAEDIT
using Avalonia.Media;
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.Rendering;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.SemanticTokens;
using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.CodeKit.Text;
using FontStyles = Avalonia.Media.FontStyle;
using FontWeights = Avalonia.Media.FontWeight;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.Rendering;
using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.CodeKit.LanguageFeatures.Wpf.SemanticTokens;
using Nickelony.CodeKit.Text;
using FontStyles = System.Windows.FontStyles;
using FontWeights = System.Windows.FontWeights;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIAEDIT

public sealed partial class SemanticTokensColorizerTests
{
	[TestMethod]
	public void ApplyTokens_BoldTokens_ReuseOneDerivedTypefaceAcrossPasses()
	{
		var resolver = new StubSemanticTokenStyleResolver();
		resolver.SetStyle(Brushes.Red, isBold: true);

		(TextEditor editor, SemanticTokensColorizer colorizer, HostWindow window) = CreateHostedColorizer("final value = 1", resolver);

		using (window)
		{
			colorizer.ApplyTokens([
				new SemanticToken(new TextRange(0, 5), SemanticTokenTypes.Variable),
				new SemanticToken(new TextRange(6, 5), SemanticTokenTypes.Variable),
			]);

			Typeface first = GetFirstElementProperties(editor).Typeface;

			Assert.AreEqual(FontWeights.Bold, first.Weight);

			for (int pass = 0; pass < 5; pass++)
			{
				editor.TextArea.TextView.Redraw();
				AssertSameTypeface(first, GetFirstElementProperties(editor).Typeface);
			}

			// Both tokens and every pass share the one typeface derived for the base typeface of the view.
			AssertSameTypeface(first, GetElementPropertiesAtOffset(editor, 6).Typeface);
		}
	}

	[TestMethod]
	public void ApplyTokens_BoldAndItalicTokens_KeepOneDerivedTypefaceEach()
	{
		var resolver = new StubSemanticTokenStyleResolver();

		resolver.SetStyleFactory(token => new TextRunStyle(
			Foreground: Brushes.Red,
			IsBold: token.Type == SemanticTokenTypes.Variable,
			IsItalic: token.Type == SemanticTokenTypes.Function,
			TextDecorations: null
		));

		(TextEditor editor, SemanticTokensColorizer colorizer, HostWindow window) = CreateHostedColorizer("final value = 1", resolver);

		using (window)
		{
			colorizer.ApplyTokens([
				new SemanticToken(new TextRange(0, 5), SemanticTokenTypes.Variable),
				new SemanticToken(new TextRange(6, 5), SemanticTokenTypes.Function),
			]);

			editor.TextArea.TextView.Redraw();

			Typeface bold = GetElementPropertiesAtOffset(editor, 0).Typeface;
			Typeface italic = GetElementPropertiesAtOffset(editor, 6).Typeface;

			Assert.AreEqual(FontWeights.Bold, bold.Weight);
			Assert.AreEqual(FontStyles.Italic, italic.Style);

			for (int pass = 0; pass < 3; pass++)
			{
				editor.TextArea.TextView.Redraw();

				AssertSameTypeface(bold, GetElementPropertiesAtOffset(editor, 0).Typeface);
				AssertSameTypeface(italic, GetElementPropertiesAtOffset(editor, 6).Typeface);
			}
		}
	}

	[TestMethod]
	public void ApplyTokens_NoBoldOrItalicToken_KeepsTheBaseTypeface()
	{
		var resolver = new StubSemanticTokenStyleResolver();
		resolver.SetStyle(Brushes.Red);

		(TextEditor editor, SemanticTokensColorizer colorizer, HostWindow window) = CreateHostedColorizer("final value = 1", resolver);

		using (window)
		{
			colorizer.ApplyTokens([new SemanticToken(new TextRange(0, 5), SemanticTokenTypes.Variable)]);

			Typeface typeface = GetFirstElementProperties(editor).Typeface;

			Assert.AreEqual(FontWeights.Normal, typeface.Weight);
			Assert.AreEqual(FontStyles.Normal, typeface.Style);
		}
	}

	private static void AssertSameTypeface(Typeface expected, Typeface actual)
	{
#if AVALONIAEDIT
		Assert.AreEqual(expected, actual);
#else
		Assert.AreSame(expected, actual);
#endif
	}
}
