#if AVALONIAEDIT
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIAEDIT

/// <summary>Verifies which elements an expanded completion snippet is planned as: text, replaceable text, a mirror, and the caret.</summary>
/// <remarks>
/// The description writes <c>T</c> for text, <c>R</c> for replaceable text and <c>M</c> for a mirror, each of the last two with its tabstop index,
/// and <c>C</c> for the caret, which reads <c>C&gt;</c> when it keeps its place after text inserted at it.
/// </remarks>
[TestClass]
public sealed class CompletionSnippetPlannerTests
{
	[TestMethod]
	public void Plan_TwoParametersAndAFinalTabstop_PlansTextReplaceablesAndTheCaret() =>
		Assert.AreEqual("T[rep(] R1[s] T[, ] R2[n] T[)] C", Describe("rep(${1:s}, ${2:n})$0"));

	[TestMethod]
	public void Plan_WithoutAFinalTabstop_EndsWithTheCaret() => Assert.AreEqual("T[f(] R1[x] T[)] C", Describe("f(${1:x})"));

	[TestMethod]
	public void Plan_FinalTabstopWithDefaultText_KeepsTheTextBeforeTheCaret() =>
		Assert.AreEqual("T[f(] R1[a] T[)] T[tail] C", Describe("f(${1:a})${0:tail}"));

	[TestMethod]
	public void Plan_EmptyTabstops_PlansEmptyReplaceables() => Assert.AreEqual("T[f(] R1[] T[, ] R2[] T[)] C", Describe("f($1, $2)"));

	[TestMethod]
	public void Plan_TabstopsOutOfIndexOrder_FollowsTheTextOrder() => Assert.AreEqual("R2[b] T[ ] R1[a] C>", Describe("${2:b} ${1:a}"));

	[TestMethod]
	public void Plan_ChoicePlaceholder_UsesTheFirstChoiceAsTheText() => Assert.AreEqual("R1[a] C>", Describe("${1|a,b|}"));

	[TestMethod]
	public void Plan_RepeatedTabstop_MirrorsTheFirstOccurrence() => Assert.AreEqual("R1[x] T[ = ] M1 C>", Describe("${1:x} = $1"));

	[TestMethod]
	public void Plan_TabstopRepeatedBeforeItsDefault_MakesTheOccurrenceThatHasTextTheReplaceable() =>
		Assert.AreEqual("M1 T[ = ] R1[value] C>", Describe("$1 = ${1:value}"));

	[TestMethod]
	public void Plan_TabstopsSeparatedByAMirror_PlansBoth() => Assert.AreEqual("R1[a] M1 R2[] C>", Describe("${1:a}$1$2"));

	[TestMethod]
	public void Plan_FinalTabstopRightAfterAMirror_KeepsItsPlaceAfterTextTypedThere() => Assert.AreEqual("R1[a] M1 C>", Describe("${1:a}$1$0"));

	[TestMethod]
	public void Plan_FinalTabstopRightAfterATabstop_KeepsItsPlaceAfterTextTypedThere() =>
		Assert.AreEqual("T[f(] R1[x] C> T[)]", Describe("f(${1:x}$0)"));

	[TestMethod]
	public void Plan_FinalTabstopRightBeforeATabstop_StaysBeforeTextTypedThere() => Assert.AreEqual("T[f(] C R1[x] T[)]", Describe("f($0${1:x})"));

	[TestMethod]
	public void Plan_SeveralFinalTabstops_PlansTheCaretAfterTheFirstAndTheOthersAsText() =>
		Assert.AreEqual("R1[a] T[b] C T[c]", Describe("${1:a}${0:b}${0:c}"));

	[TestMethod]
	public void Plan_OnlyAFinalTabstop_PlansNothing() => Assert.IsNull(CompletionSnippetPlanner.Plan(SnippetExpander.Expand("f($0)")));

	[TestMethod]
	public void Plan_NoPlaceholders_PlansNothing() => Assert.IsNull(CompletionSnippetPlanner.Plan(SnippetExpander.Expand("print")));

	[TestMethod]
	public void Plan_NestedPlaceholders_PlansNothing() => Assert.IsNull(CompletionSnippetPlanner.Plan(SnippetExpander.Expand("${1:foo ${2:bar}}")));

	[TestMethod]
	[DataRow("${1:name}${2:args}")]
	[DataRow("f($1$2)")]
	[DataRow("${1:a}$2")]
	[DataRow("${1:a}$0${2:b}")]
	public void Plan_TouchingTabstops_PlansNothing(string snippetText) =>
		Assert.IsNull(CompletionSnippetPlanner.Plan(SnippetExpander.Expand(snippetText)));

	private static string Describe(string snippetText)
	{
		CompletionSnippetPlan plan =
			CompletionSnippetPlanner.Plan(SnippetExpander.Expand(snippetText))
			?? throw new AssertFailedException("The snippet has navigable tabstops.");

		return string.Join(
			" ",

			plan.Elements.Select(element =>
				element switch
				{
					CompletionSnippetTextPlan text => $"T[{text.Text}]",
					CompletionSnippetReplaceablePlan replaceable => $"R{replaceable.TabstopIndex}[{replaceable.Text}]",
					CompletionSnippetMirrorPlan mirror => $"M{mirror.TabstopIndex}",
					CompletionSnippetCaretPlan caret => caret.MovesAfterInsertion ? "C>" : "C",
					_ => throw new AssertFailedException($"Unexpected element {element.GetType().Name}."),
				}
			)
		);
	}
}
