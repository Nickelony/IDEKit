namespace Nickelony.Lsp.Provider;

/// <summary>
/// Decides which members of a <see cref="CompositeLanguageServerFeatureProvider"/> take part in a request.
/// </summary>
/// <remarks>
/// The defaults send every document
/// to every member. How a rule that picks members by position inside a document joins these options is described by the
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ProviderGuide.md#embedded-languages">provider guide</see>.
/// </remarks>
public sealed record CompositeLanguageServerFeatureProviderOptions
{
	/// <summary>The options a composite uses when a host sets none.</summary>
	public static CompositeLanguageServerFeatureProviderOptions Default { get; } = new();

	/// <summary>
	/// Tells whether a member serves a document, or <see langword="null"/> when every member serves every document.
	/// A member that does not serve a document is neither told of it nor asked about it, and a member that serves
	/// it sees the whole text.
	/// </summary>
	/// <remarks>
	/// The composite calls the rule on whichever thread issues the request or raises the event, so it reads
	/// no slow state. A workspace that holds several languages passes a rule such as the file extension, so a server
	/// never receives a document of another one.
	/// </remarks>
	public Func<ILanguageServerFeatureProvider, DocumentUri, bool>? Serves { get; init; }
}
