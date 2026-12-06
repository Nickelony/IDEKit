namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;

/// <summary>Expands the snippet text of a completion item into its visible text and a placeholder model.</summary>
/// <remarks>
/// <see cref="SnippetExpander.Default"/> reads the LSP snippet dialect. A host whose items use another placeholder
/// syntax implements the interface, so the commit path inserts the text and walks the placeholders of that syntax.
/// A host passes the expander to <see cref="Commit.CompletionInsertionResolver"/>, and passes its
/// <see cref="Expand"/> method as the <c>ExpandSnippet</c> hook of the binding's <c>CompletionItemAdapterHooks</c>,
/// which takes a function of the snippet text, so a method group bridges the two shapes.
/// Members added after 1.0 arrive as default interface members, so an expander that the host wrote keeps compiling.
/// </remarks>
public interface ISnippetExpander
{
	/// <summary>Expands <paramref name="snippet"/> into its visible text and placeholder model.</summary>
	/// <param name="snippet">The snippet text to expand.</param>
	/// <returns>
	/// The expanded text together with its placeholders; an implementation returns plain text unchanged with an empty
	/// list of placeholders, and never <see langword="default"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="snippet"/> is <see langword="null"/>.</exception>
	SnippetExpansion Expand(string snippet);
}
