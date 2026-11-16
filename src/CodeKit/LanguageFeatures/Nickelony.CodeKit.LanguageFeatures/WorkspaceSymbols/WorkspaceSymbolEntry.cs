namespace Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;

/// <summary>
/// A merged workspace symbol with the provider that listed it, which resolves the range of the symbol when a host
/// opens it.
/// </summary>
/// <param name="Provider">The provider that listed the symbol.</param>
/// <param name="Symbol">The symbol as the provider listed it.</param>
/// <param name="Identity">
/// The duplicate key of the symbol within its document: its kind, container, name and range start. A host keys its rows
/// by the document and this value, so a row keeps its key between queries.
/// </param>
public sealed record WorkspaceSymbolEntry(IWorkspaceSymbolProvider Provider, WorkspaceSymbol Symbol, string Identity);
