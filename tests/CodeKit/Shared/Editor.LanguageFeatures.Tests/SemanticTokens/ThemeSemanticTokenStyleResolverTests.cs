using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.ColorThemes;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Rendering;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.SemanticTokens;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Media;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.CodeKit.Editor.Wpf.Rendering;
using Nickelony.CodeKit.LanguageFeatures.Wpf.SemanticTokens;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

[STATestClass]
public sealed class ThemeSemanticTokenStyleResolverTests
{
	private const string Styles = """
		{
			"semanticTokenColors": {
				"function": "#DCDCAA",
				"*.deprecated": { "fontStyle": "strikethrough" },
				"type": { "foreground": "#4EC9B0", "fontStyle": "bold italic underline" },
				"interface": { "foreground": "#FF0000", "fontStyle": "underline" },
				"method:csharp": "#00FF00",
				"variable": { "fontStyle": "underline strikethrough" },
			},
		}
		""";

	private static readonly ArgbColor s_functionColor = new(A: 255, R: 0xDC, G: 0xDC, B: 0xAA);
	private static readonly ArgbColor s_typeColor = new(A: 255, R: 0x4E, G: 0xC9, B: 0xB0);

	private static SemanticTokenStyleSet ReadStyles(string json = Styles)
	{
		ColorThemeReadResult result = new ColorThemeReader().Read(json);

		Assert.IsTrue(result.Succeeded, result.Issue?.Message);

		return result.Theme.SemanticTokenStyles;
	}

	private static SemanticToken CreateToken(string type, params string[] modifiers) => new(new TextRange(0, 1), type, modifiers);

#if AVALONIA
	private static Color ColorOf(TextRunStyle style) => Assert.IsInstanceOfType<ISolidColorBrush>(style.Foreground).Color;
#else
	private static Color ColorOf(TextRunStyle style) => Assert.IsInstanceOfType<SolidColorBrush>(style.Foreground).Color;
#endif // AVALONIA

	[TestMethod]
	public void Resolve_ATokenTheSetStyles_ReturnsTheColorOfTheRule()
	{
		var resolver = new ThemeSemanticTokenStyleResolver(ReadStyles());

		TextRunStyle style = resolver.Resolve(CreateToken(SemanticTokenTypes.Function));

		Assert.AreEqual(s_functionColor.ToColor(), ColorOf(style));
		Assert.IsFalse(style.IsBold);
		Assert.IsFalse(style.IsItalic);
		Assert.IsNull(style.TextDecorations);
	}

	[TestMethod]
	public void Resolve_ATokenNoRuleNames_ReturnsAStyleWithoutFormatting()
	{
		var resolver = new ThemeSemanticTokenStyleResolver(ReadStyles());

		TextRunStyle style = resolver.Resolve(CreateToken(SemanticTokenTypes.Namespace));

		Assert.IsFalse(style.HasFormatting);
	}

	[TestMethod]
	public void Resolve_TheEmptySet_ReturnsAStyleWithoutFormatting()
	{
		var resolver = new ThemeSemanticTokenStyleResolver(SemanticTokenStyleSet.Empty);

		Assert.IsFalse(resolver.Resolve(CreateToken(SemanticTokenTypes.Function)).HasFormatting);
	}

	[TestMethod]
	public void Resolve_BoldItalicAndUnderline_AreCarriedToTheStyle()
	{
		var resolver = new ThemeSemanticTokenStyleResolver(ReadStyles());

		TextRunStyle style = resolver.Resolve(CreateToken(SemanticTokenTypes.Type));

		Assert.AreEqual(s_typeColor.ToColor(), ColorOf(style));
		Assert.IsTrue(style.IsBold);
		Assert.IsTrue(style.IsItalic);
		Assert.IsNotNull(style.TextDecorations);
		Assert.HasCount(1, style.TextDecorations);
		Assert.AreEqual(TextDecorationLocation.Underline, style.TextDecorations[0].Location);
	}

	[TestMethod]
	public void Resolve_UnderlineAndStrikethrough_ShareBothDecorations()
	{
		var resolver = new ThemeSemanticTokenStyleResolver(ReadStyles());

		TextRunStyle style = resolver.Resolve(CreateToken(SemanticTokenTypes.Variable));

		Assert.IsNotNull(style.TextDecorations);
		Assert.HasCount(2, style.TextDecorations);
		CollectionAssert.AreEquivalent(
			new[] { TextDecorationLocation.Underline, TextDecorationLocation.Strikethrough },
			style.TextDecorations.Select(decoration => decoration.Location).ToArray()
		);
	}

	[TestMethod]
	public void Resolve_StrikethroughAlone_CarriesOnlyTheStrikethroughDecoration()
	{
		var resolver = new ThemeSemanticTokenStyleResolver(ReadStyles());

		TextRunStyle style = resolver.Resolve(CreateToken(SemanticTokenTypes.Class, SemanticTokenModifiers.Deprecated));

		Assert.IsNotNull(style.TextDecorations);
		Assert.HasCount(1, style.TextDecorations);
		Assert.AreEqual(TextDecorationLocation.Strikethrough, style.TextDecorations[0].Location);
	}

	[TestMethod]
	public void Resolve_AModifierRule_AppliesToATokenThatHasTheModifier()
	{
		var resolver = new ThemeSemanticTokenStyleResolver(ReadStyles());

		TextRunStyle style = resolver.Resolve(CreateToken(SemanticTokenTypes.Function, SemanticTokenModifiers.Deprecated));

		// The modifier rule sets no color, so the color of the type rule stays.
		Assert.AreEqual(s_functionColor.ToColor(), ColorOf(style));
		Assert.IsNotNull(style.TextDecorations);
	}

	[TestMethod]
	public void Resolve_ALanguageRule_MatchesOnlyWhenTheResolverNamesThatLanguage()
	{
		SemanticTokenStyleSet styles = ReadStyles();
		SemanticToken method = CreateToken(SemanticTokenTypes.Method);

		Assert.IsFalse(new ThemeSemanticTokenStyleResolver(styles).Resolve(method).HasFormatting);
		Assert.IsFalse(new ThemeSemanticTokenStyleResolver(styles, "lua").Resolve(method).HasFormatting);
		Assert.IsTrue(new ThemeSemanticTokenStyleResolver(styles, "csharp").Resolve(method).HasFormatting);
	}

	[TestMethod]
	public void Resolve_TwoTokensWithTheSameStyle_ShareOneBrushAndOneDecorationCollection()
	{
		var resolver = new ThemeSemanticTokenStyleResolver(ReadStyles());

		TextRunStyle first = resolver.Resolve(CreateToken(SemanticTokenTypes.Function));
		TextRunStyle second = resolver.Resolve(CreateToken(SemanticTokenTypes.Function));

		Assert.AreSame(first.Foreground, second.Foreground);

		first = resolver.Resolve(CreateToken(SemanticTokenTypes.Variable));
		second = resolver.Resolve(CreateToken(SemanticTokenTypes.Variable));

		Assert.AreSame(first.TextDecorations, second.TextDecorations);
	}

	[TestMethod]
	public void Resolve_TokensThatDifferInColor_ShareTheDecorationCollectionOfTheirTraits()
	{
		var resolver = new ThemeSemanticTokenStyleResolver(ReadStyles());

		TextRunStyle type = resolver.Resolve(CreateToken(SemanticTokenTypes.Type));
		TextRunStyle interfaceStyle = resolver.Resolve(CreateToken(SemanticTokenTypes.Interface));

		Assert.AreNotSame(type.Foreground, interfaceStyle.Foreground);
		Assert.AreSame(type.TextDecorations, interfaceStyle.TextDecorations);
	}

#if !AVALONIA
	[TestMethod]
	public void Resolve_TheDecorationCollections_AreFrozen()
	{
		var resolver = new ThemeSemanticTokenStyleResolver(ReadStyles());

		Assert.IsTrue(resolver.Resolve(CreateToken(SemanticTokenTypes.Type)).TextDecorations!.IsFrozen);
		Assert.IsTrue(resolver.Resolve(CreateToken(SemanticTokenTypes.Variable)).TextDecorations!.IsFrozen);
		Assert.IsTrue(resolver.Resolve(CreateToken(SemanticTokenTypes.Class, SemanticTokenModifiers.Deprecated)).TextDecorations!.IsFrozen);
	}
#endif // !AVALONIA

	[TestMethod]
	public void Styles_AssignedAnotherSet_RestylesTheNextToken()
	{
		var resolver = new ThemeSemanticTokenStyleResolver(ReadStyles());
		SemanticToken token = CreateToken(SemanticTokenTypes.Function);

		Assert.IsTrue(resolver.Resolve(token).HasFormatting);

		resolver.Styles = SemanticTokenStyleSet.Empty;

		Assert.IsFalse(resolver.Resolve(token).HasFormatting);
	}

	[TestMethod]
	public void LanguageId_Assigned_TakesEffectOnTheNextToken()
	{
		var resolver = new ThemeSemanticTokenStyleResolver(ReadStyles());
		SemanticToken method = CreateToken(SemanticTokenTypes.Method);

		Assert.IsFalse(resolver.Resolve(method).HasFormatting);

		resolver.LanguageId = "csharp";

		Assert.IsTrue(resolver.Resolve(method).HasFormatting);
	}

	[TestMethod]
	public void NullStyles_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new ThemeSemanticTokenStyleResolver(null!));

		var resolver = new ThemeSemanticTokenStyleResolver(SemanticTokenStyleSet.Empty);

		Assert.ThrowsExactly<ArgumentNullException>(() => resolver.Styles = null!);
	}

	[TestMethod]
	public void Resolve_ANullToken_Throws()
	{
		var resolver = new ThemeSemanticTokenStyleResolver(SemanticTokenStyleSet.Empty);

		Assert.ThrowsExactly<ArgumentNullException>(() => resolver.Resolve(null!));
	}
}
