using System.Reflection;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>Verifies which elements an expanded completion snippet is planned as: text, replaceable text, a mirror, and the caret.</summary>
/// <remarks>
/// The description writes <c>T</c> for text, <c>R</c> for replaceable text and <c>M</c> for a mirror, each of the last two with its tabstop index,
/// and <c>C</c> for the caret, which reads <c>C&gt;</c> when it keeps its place after text inserted at it.
/// </remarks>
[TestClass]
public sealed class SnippetPlannerTests
{
	[TestMethod]
	public void Plan_TwoParametersAndAFinalTabstop_PlansTextReplaceablesAndTheCaret() =>
		Assert.AreEqual("T[rep(] R1[s] T[, ] R2[n] T[)] C", Describe("rep(${1:s}, ${2:n})$0"));

	[TestMethod]
	public void SnippetElementPlan_Constructor_IsClosedToTypesOfOtherAssemblies()
	{
		ConstructorInfo constructor =
			typeof(SnippetElementPlan).GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, Type.EmptyTypes)
			?? throw new AssertFailedException("The element base has no parameterless constructor.");

		// A host element kind would reach an emitter that handles only the kinds of this package.
		Assert.IsTrue(constructor.IsFamilyAndAssembly);
	}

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
	public void Plan_OnlyAFinalTabstop_PlansNothing() => Assert.IsNull(SnippetPlanner.Plan(SnippetExpander.Default.Expand("f($0)")));

	[TestMethod]
	public void Plan_NoPlaceholders_PlansNothing() => Assert.IsNull(SnippetPlanner.Plan(SnippetExpander.Default.Expand("print")));

	[TestMethod]
	public void Plan_NestedPlaceholders_PlansNothing() => Assert.IsNull(SnippetPlanner.Plan(SnippetExpander.Default.Expand("${1:foo ${2:bar}}")));

	[TestMethod]
	[DataRow("${1:name}${2:args}")]
	[DataRow("f($1$2)")]
	[DataRow("${1:a}$2")]
	[DataRow("${1:a}$0${2:b}")]
	public void Plan_TouchingTabstops_PlansNothing(string snippetText) =>
		Assert.IsNull(SnippetPlanner.Plan(SnippetExpander.Default.Expand(snippetText)));

	[TestMethod]
	public void Plan_DefaultExpansion_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => SnippetPlanner.Plan(default));

	private static string Describe(string snippetText)
	{
		SnippetPlan plan =
			SnippetPlanner.Plan(SnippetExpander.Default.Expand(snippetText)) ?? throw new AssertFailedException("The snippet has navigable tabstops.");

		return string.Join(
			" ",

			plan.Elements.Select(element =>
				element switch
				{
					SnippetTextPlan text => $"T[{text.Text}]",
					SnippetReplaceablePlan replaceable => $"R{replaceable.TabstopIndex}[{replaceable.Text}]",
					SnippetMirrorPlan mirror => $"M{mirror.TabstopIndex}",
					SnippetCaretPlan caret => caret.MovesAfterInsertion ? "C>" : "C",
					_ => throw new AssertFailedException($"Unexpected element {element.GetType().Name}."),
				}
			)
		);
	}
}
