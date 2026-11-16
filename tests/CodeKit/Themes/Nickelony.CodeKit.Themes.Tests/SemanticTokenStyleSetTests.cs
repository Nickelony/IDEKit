using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.TextMate;
using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.CodeKit.Themes.Tests;

/// <summary>Pins how the <c>semanticTokenColors</c> of a theme file style a semantic token.</summary>
[TestClass]
public sealed class SemanticTokenStyleSetTests
{
	private const string Styles = """
		{
			"semanticTokenColors": {
				"*": "#111111",
				"function": "#DCDCAA",
				"*.deprecated": { "fontStyle": "strikethrough" },
				"variable.readonly": { "foreground": "#4FC1FF", "bold": true },
				"type": { "foreground": "#4EC9B0", "fontStyle": "bold italic underline" },
				"method:csharp": "#00FF00",
				"parameter": { "fontStyle": "" },
			},
		}
		""";

	private static SemanticTokenStyleSet Read(string json = Styles, ILogger? logger = null)
	{
		ColorThemeReadResult result = new ColorThemeReader(logger).Read(json);

		Assert.IsTrue(result.Succeeded, result.Issue?.Message);

		return result.Theme.SemanticStyles;
	}

	private static ArgbColor Color(string text)
	{
		Assert.IsTrue(ArgbColor.TryParse(text, out ArgbColor color));
		return color;
	}

	[TestMethod]
	public void Resolve_NoRules_ReturnsAStyleWithoutFormatting()
	{
		TextMateTokenStyle style = SemanticTokenStyleSet.Empty.Resolve("function", ["declaration"]);
		Assert.AreEqual(TextMateTokenStyle.Empty, style);
	}

	[TestMethod]
	public void Resolve_ATypeSelector_ColorsThatType() => Assert.AreEqual(Color("#DCDCAA"), Read().Resolve("function").Foreground);

	[TestMethod]
	public void Resolve_ATypeTheSelectorsDoNotName_TakesTheWildcard() => Assert.AreEqual(Color("#111111"), Read().Resolve("namespace").Foreground);

	[TestMethod]
	public void Resolve_AMoreSpecificRule_WinsEachPropertyItSets()
	{
		TextMateTokenStyle style = Read().Resolve("function", ["deprecated"]);

		// The modifier rule sets no color, so the color of the type rule stays; the modifier rule sets the strikethrough.
		Assert.AreEqual(Color("#DCDCAA"), style.Foreground);
		Assert.IsTrue(style.IsStrikethrough);
	}

	[TestMethod]
	public void Resolve_AModifierSelector_NeedsEveryModifierOfTheSelector()
	{
		SemanticTokenStyleSet styles = Read();

		Assert.AreEqual(Color("#4FC1FF"), styles.Resolve("variable", ["readonly", "declaration"]).Foreground);
		Assert.IsTrue(styles.Resolve("variable", ["readonly"]).IsBold);
		Assert.AreEqual(Color("#111111"), styles.Resolve("variable", ["declaration"]).Foreground);
		Assert.IsFalse(styles.Resolve("variable").IsBold);
	}

	[TestMethod]
	public void Resolve_AFontStyleString_SetsEachTraitItNames()
	{
		TextMateTokenStyle style = Read().Resolve("type");

		Assert.IsTrue(style.IsBold);
		Assert.IsTrue(style.IsItalic);
		Assert.IsTrue(style.IsUnderline);
		Assert.IsFalse(style.IsStrikethrough);
	}

	[TestMethod]
	public void Resolve_AnEmptyFontStyle_ClearsTheTraitsOfLessSpecificRules()
	{
		SemanticTokenStyleSet styles = Read("""{ "semanticTokenColors": { "*": { "fontStyle": "bold" }, "parameter": { "fontStyle": "" } } }""");

		Assert.IsTrue(styles.Resolve("variable").IsBold);
		Assert.IsFalse(styles.Resolve("parameter").IsBold);
	}

	[TestMethod]
	public void Resolve_ALanguageSelector_MatchesOnlyThatLanguage()
	{
		SemanticTokenStyleSet styles = Read();

		Assert.AreEqual(Color("#00FF00"), styles.Resolve("method", languageId: "csharp").Foreground);
		Assert.AreEqual(Color("#00FF00"), styles.Resolve("method", languageId: "CSharp").Foreground);
		Assert.AreEqual(Color("#111111"), styles.Resolve("method", languageId: "lua").Foreground);
		Assert.AreEqual(Color("#111111"), styles.Resolve("method").Foreground);
	}

	[TestMethod]
	public void Resolve_RulesOfTheSameSpecificity_LetTheLaterRuleWin()
	{
		SemanticTokenStyleSet styles = Read("""{ "semanticTokenColors": { "function": "#111111", "function": "#222222" } }""");
		Assert.AreEqual(Color("#222222"), styles.Resolve("function").Foreground);
	}

	[TestMethod]
	public void Read_ASelectorThatIsNoSelector_IsIgnoredAndLogged()
	{
		var logger = new RecordingLogger();

		SemanticTokenStyleSet styles = Read(
			"""{ "semanticTokenColors": { "bad selector": "#FFFFFF", "function.": "#FFFFFF", "ok": "#123456" } }""",
			logger
		);

		Assert.AreEqual(Color("#123456"), styles.Resolve("ok").Foreground);
		Assert.HasCount(2, logger.Entries);
		Assert.IsTrue(logger.Entries.All(entry => entry.EventId.Id == 5001 && entry.Level == LogLevel.Warning));
	}

	[TestMethod]
	public void Read_AForegroundThatIsNoColor_IsIgnoredAndLogged()
	{
		var logger = new RecordingLogger();

		SemanticTokenStyleSet styles = Read("""{ "semanticTokenColors": { "function": { "foreground": "blue", "bold": true } } }""", logger);

		TextMateTokenStyle style = styles.Resolve("function");

		Assert.IsNull(style.Foreground);
		Assert.IsTrue(style.IsBold);
		Assert.HasCount(1, logger.Entries);
	}

	[TestMethod]
	public void Resolve_ANullTokenType_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => SemanticTokenStyleSet.Empty.Resolve(null!));
}
