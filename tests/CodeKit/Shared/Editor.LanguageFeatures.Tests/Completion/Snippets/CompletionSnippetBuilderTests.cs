#if AVALONIAEDIT
using AvaloniaEdit.Snippets;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit.Snippets;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIAEDIT

/// <summary>
/// Verifies which editor snippet elements an expanded completion snippet becomes: text, replaceable text, a bound mirror, and the caret.
/// </summary>
/// <remarks>
/// The description writes <c>T</c> for text, <c>R</c> for replaceable text, <c>B</c> for a mirror with the index of its target,
/// and <c>C</c> for the caret, which reads <c>C&gt;</c> when it keeps its place after text inserted at it.
/// </remarks>
[STATestClass]
public sealed class CompletionSnippetBuilderTests
{
	private const string Spaces = "    ";

	[TestMethod]
	public void Build_TwoParametersAndAFinalTabstop_BuildsTextReplaceablesAndTheCaret() =>
		Assert.AreEqual("T[rep(] R[s] T[, ] R[n] T[)] C", Describe("rep(${1:s}, ${2:n})$0"));

	[TestMethod]
	public void Build_WithoutAFinalTabstop_EndsWithTheCaret() => Assert.AreEqual("T[f(] R[x] T[)] C", Describe("f(${1:x})"));

	[TestMethod]
	public void Build_FinalTabstopBeforeMoreText_PlacesTheCaretThere() => Assert.AreEqual("T[f(] R[x] T[)] C T[;]", Describe("f(${1:x})$0;"));

	[TestMethod]
	public void Build_FinalTabstopWithDefaultText_KeepsTheTextBeforeTheCaret() =>
		Assert.AreEqual("T[f(] R[a] T[)] T[tail] C", Describe("f(${1:a})${0:tail}"));

	[TestMethod]
	public void Build_EmptyTabstops_BuildsEmptyReplaceables() => Assert.AreEqual("T[f(] R[] T[, ] R[] T[)] C", Describe("f($1, $2)"));

	[TestMethod]
	public void Build_TabstopsOutOfIndexOrder_FollowsTheTextOrder() => Assert.AreEqual("R[b] T[ ] R[a] C>", Describe("${2:b} ${1:a}"));

	[TestMethod]
	public void Build_ChoicePlaceholder_UsesTheFirstChoiceAsTheText() => Assert.AreEqual("R[a] C>", Describe("${1|a,b|}"));

	[TestMethod]
	public void Build_RepeatedTabstop_BindsTheLaterOccurrenceToTheFirst() => Assert.AreEqual("R[x] T[ = ] B[0] C>", Describe("${1:x} = $1"));

	[TestMethod]
	public void Build_TabstopRepeatedBeforeItsDefault_MirrorsTheFirstOccurrenceThatHasText() =>
		Assert.AreEqual("B[2] T[ = ] R[value] C>", Describe("$1 = ${1:value}"));

	[TestMethod]
	public void Build_CaretAfterTheEndingTabstop_KeepsItsPlaceAfterTextTypedThere() =>
		Assert.AreEqual("T[local ] R[name] C>", Describe("local ${1:name}"));

	[TestMethod]
	public void Build_FinalTabstopRightAfterATabstop_KeepsItsPlaceAfterTextTypedThere() =>
		Assert.AreEqual("T[f(] R[x] C> T[)]", Describe("f(${1:x}$0)"));

	[TestMethod]
	public void Build_FinalTabstopRightBeforeATabstop_StaysBeforeTextTypedThere() => Assert.AreEqual("T[f(] C R[x] T[)]", Describe("f($0${1:x})"));

	[TestMethod]
	public void Build_OnlyAFinalTabstop_ReturnsNull() => Assert.IsNull(Build("f($0)"));

	[TestMethod]
	public void Build_NoPlaceholders_ReturnsNull() => Assert.IsNull(Build("print"));

	[TestMethod]
	public void Build_NestedPlaceholders_ReturnsNull() => Assert.IsNull(Build("${1:foo ${2:bar}}"));

	[TestMethod]
	[DataRow("${1:name}${2:args}")]
	[DataRow("f($1$2)")]
	[DataRow("${1:a}$2")]
	[DataRow("${1:a}$0${2:b}")]
	public void Build_TouchingTabstops_ReturnsNull(string snippetText) => Assert.IsNull(Build(snippetText));

	[TestMethod]
	public void Build_TabstopsSeparatedByAMirror_BuildsTheSnippet() => Assert.AreEqual("R[a] B[0] R[] C>", Describe("${1:a}$1$2"));

	[TestMethod]
	public void Build_MultiLineTextBetweenTabstops_StaysOneVerbatimElement() =>
		Assert.AreEqual("T[do ] R[x] T[\n  y\n] C", Describe("do ${1:x}\n  y\n$0"));

	[TestMethod]
	[DataRow("f(${1:a\nb})")]
	[DataRow("f(${1:a\tb})")]
	[DataRow("f(${1:a\rb}, $2)")]
	public void Build_TabstopTextWithALineBreakOrATab_ReturnsNull(string snippetText) => Assert.IsNull(Build(snippetText));

	[TestMethod]
	public void Build_TabInTabstopTextWithATabAsIndentationString_BuildsTheSnippet() =>
		Assert.AreEqual("T[f(] R[a\tb] T[)] C", Describe("f(${1:a\tb})", indentationString: "\t"));

	[TestMethod]
	[DataRow("f(${1:a\nb})")]
	[DataRow("f(${1:a\rb}, $2)")]
	public void Build_LineBreakInTabstopTextWithATabAsIndentationString_ReturnsNull(string snippetText) =>
		Assert.IsNull(Build(snippetText, indentationString: "\t"));

	private static Snippet? Build(string snippetText, string indentationString = Spaces) =>
		CompletionSnippetBuilder.Build(SnippetExpander.Default.Expand(snippetText), indentationString);

	private static string Describe(string snippetText, string indentationString = Spaces)
	{
		Snippet snippet = Build(snippetText, indentationString) ?? throw new AssertFailedException("The snippet has navigable tabstops.");

		var parts = new List<string>();

		foreach (SnippetElement element in snippet.Elements)
		{
			parts.Add(
				element switch
				{
					SnippetBoundElement bound => $"B[{snippet.Elements.IndexOf(bound.TargetElement)}]",
					SnippetReplaceableTextElement replaceable => $"R[{replaceable.Text}]",
					CompletionSnippetBuilder.VerbatimTextElement text => $"T[{text.Text}]",
					CompletionSnippetBuilder.CaretElement caret => caret.MovesAfterInsertion ? "C>" : "C",
					_ => throw new AssertFailedException($"Unexpected element {element.GetType().Name}."),
				}
			);
		}

		return string.Join(" ", parts);
	}
}
