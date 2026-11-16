using static Nickelony.CodeKit.Editor.Tests.LineEditPlannerTestHelpers;

namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>
/// Verifies the commands that convert the selected text, or the word at the caret, to title, camel,
/// snake and kebab case.
/// </summary>
[TestClass]
public sealed class LineEditPlannerCaseConversionTests
{
	[TestMethod]
	[DataRow(LineEditKind.ConvertToTitleCase, "[Hello World]")]
	[DataRow(LineEditKind.ConvertToCamelCase, "[helloWorld]")]
	[DataRow(LineEditKind.ConvertToKebabCase, "[hello-world]")]
	public void Convert_OfSnakeCaseText_JoinsTheWordsInTheStyleOfTheCommand(LineEditKind kind, string expected) =>
		Assert.AreEqual(expected, Run("[hello_world]", kind));

	[TestMethod]
	[DataRow(LineEditKind.ConvertToTitleCase, "[Hello World]")]
	[DataRow(LineEditKind.ConvertToCamelCase, "[helloWorld]")]
	[DataRow(LineEditKind.ConvertToSnakeCase, "[hello_world]")]
	[DataRow(LineEditKind.ConvertToKebabCase, "[hello-world]")]
	public void Convert_OfAPhraseWithSpaces_JoinsTheWordsInTheStyleOfTheCommand(LineEditKind kind, string expected) =>
		Assert.AreEqual(expected, Run("[hello   World]", kind));

	[TestMethod]
	public void ConvertToCamelCase_OfSnakeCaseText_CapitalizesEachWordButTheFirst() =>
		Assert.AreEqual("[helloWorldAgain]", Run("[hello_world_again]", LineEditKind.ConvertToCamelCase));

	[TestMethod]
	public void ConvertToCamelCase_OfUpperSnakeCaseText_LowersTheRestOfEachWord() =>
		Assert.AreEqual("[fooBar]", Run("[FOO_BAR]", LineEditKind.ConvertToCamelCase));

	[TestMethod]
	public void ConvertToSnakeCase_OfCamelCaseText_SplitsAtTheHumps() =>
		Assert.AreEqual("[hello_world]", Run("[helloWorld]", LineEditKind.ConvertToSnakeCase));

	[TestMethod]
	public void ConvertToSnakeCase_OfAnAcronym_KeepsItAsOneWord() =>
		Assert.AreEqual("[html_parser]", Run("[HTMLParser]", LineEditKind.ConvertToSnakeCase));

	[TestMethod]
	public void ConvertToKebabCase_OfAnAcronymInTheMiddle_KeepsItAsOneWord() =>
		Assert.AreEqual("[get-http-response]", Run("[getHTTPResponse]", LineEditKind.ConvertToKebabCase));

	[TestMethod]
	public void ConvertToSnakeCase_OfADigitBeforeACapital_SplitsAfterTheDigit() =>
		Assert.AreEqual("[foo2_bar]", Run("[foo2Bar]", LineEditKind.ConvertToSnakeCase));

	[TestMethod]
	public void ConvertToTitleCase_OfCamelCaseText_SeparatesTheWordsWithSpaces() =>
		Assert.AreEqual("[Make It So]", Run("[makeItSo]", LineEditKind.ConvertToTitleCase));

	[TestMethod]
	public void ConvertToTitleCase_OfMixedCaseWords_LowersTheRestOfEachWord() =>
		Assert.AreEqual("[Hello World]", Run("[hello WORLD]", LineEditKind.ConvertToTitleCase));

	[TestMethod]
	public void ConvertToSnakeCase_OfAPhraseSeparatedByATab_JoinsTheWords() =>
		Assert.AreEqual("[a_b]", Run("[a\tb]", LineEditKind.ConvertToSnakeCase));

	[TestMethod]
	public void ConvertToSnakeCase_OfNonAsciiLetters_UsesTheirCase() =>
		Assert.AreEqual("[äpfel_saft]", Run("[ÄpfelSaft]", LineEditKind.ConvertToSnakeCase));

	[TestMethod]
	public void ConvertToSnakeCase_KeepsTheUnderscoresThatStartAndEndTheText() =>
		Assert.AreEqual("[_foo_bar_]", Run("[_fooBar_]", LineEditKind.ConvertToSnakeCase));

	[TestMethod]
	public void ConvertToSnakeCase_KeepsPunctuationAndConvertsEachPhraseAroundIt() =>
		Assert.AreEqual("[foo_bar();]", Run("[fooBar();]", LineEditKind.ConvertToSnakeCase));

	[TestMethod]
	public void ConvertToSnakeCase_TreatsAPunctuationMarkAsTheEndOfAPhrase() =>
		Assert.AreEqual("[a.foo_bar_b_c]", Run("[a.fooBar b_c]", LineEditKind.ConvertToSnakeCase));

	[TestMethod]
	public void ConvertToSnakeCase_OfSeveralLines_ConvertsEachLineAndKeepsTheTerminators() =>
		Assert.AreEqual("[foo_bar\r\nbaz_qux]", Run("[fooBar\r\nbazQux]", LineEditKind.ConvertToSnakeCase));

	[TestMethod]
	public void ConvertToSnakeCase_OfTextAlreadyInThatCase_ChangesNothing() =>
		Assert.AreEqual(Unchanged, Run("[hello_world]", LineEditKind.ConvertToSnakeCase));

	[TestMethod]
	public void ConvertToCamelCase_OfTextAlreadyInThatCase_ChangesNothing() =>
		Assert.AreEqual(Unchanged, Run("[helloWorld]", LineEditKind.ConvertToCamelCase));

	[TestMethod]
	public void ConvertToSnakeCase_OfTextWithNoLetterToChange_ChangesNothing() =>
		Assert.AreEqual(Unchanged, Run("[123 + 4]", LineEditKind.ConvertToSnakeCase));

	[TestMethod]
	public void ConvertToSnakeCase_WithTheCaretInAWord_ConvertsTheWordAndKeepsTheCaretAmongTheLetters() =>
		Assert.AreEqual("foo_b|ar baz", Run("fooB|ar baz", LineEditKind.ConvertToSnakeCase));

	[TestMethod]
	public void ConvertToSnakeCase_WithTheCaretAtTheEndOfAWord_KeepsTheCaretAtTheEnd() =>
		Assert.AreEqual("foo_bar| baz", Run("fooBar| baz", LineEditKind.ConvertToSnakeCase));

	[TestMethod]
	public void ConvertToSnakeCase_WithTheCaretAtTheStartOfAWord_KeepsTheCaretAtTheStart() =>
		Assert.AreEqual("|foo_bar baz", Run("|fooBar baz", LineEditKind.ConvertToSnakeCase));

	[TestMethod]
	public void ConvertToSnakeCase_WithTheCaretBetweenNonWordCharacters_ChangesNothing() =>
		Assert.AreEqual(Unchanged, Run("a  |  b", LineEditKind.ConvertToSnakeCase));

	[TestMethod]
	public void ConvertToSnakeCase_WithTheCaretInAnEmptyText_ChangesNothing() =>
		Assert.AreEqual(Unchanged, Run("|", LineEditKind.ConvertToSnakeCase));

	[TestMethod]
	public void ConvertToSnakeCase_OfABackwardSelection_KeepsTheCaretAtTheStart() =>
		Assert.AreEqual("<[foo_bar]", RunBackwards("[fooBar]", LineEditKind.ConvertToSnakeCase));

	[TestMethod]
	public void ConvertToSnakeCase_OfASelectionInsideALine_LeavesTheRestOfTheLine() =>
		Assert.AreEqual("let [my_var] = 1;", Run("let [myVar] = 1;", LineEditKind.ConvertToSnakeCase));
}
