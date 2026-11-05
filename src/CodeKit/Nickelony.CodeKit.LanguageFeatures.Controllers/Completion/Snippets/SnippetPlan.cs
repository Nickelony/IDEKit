namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;

/// <summary>The elements, in text order, of the editor snippet that an expanded completion snippet becomes.</summary>
/// <param name="Elements">The elements the snippet inserts, first to last.</param>
/// <remarks>
/// <see cref="SnippetPlanner"/> builds the plan, and an editor binding creates the engine's snippet element for each element. The plan carries
/// no engine type and no offset, only the text of each element and the tabstop index of the replaceable and mirror elements.
/// </remarks>
public sealed record SnippetPlan(IReadOnlyList<SnippetElementPlan> Elements);
