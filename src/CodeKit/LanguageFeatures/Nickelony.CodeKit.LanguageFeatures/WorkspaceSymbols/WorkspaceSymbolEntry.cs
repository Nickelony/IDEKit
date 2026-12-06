namespace Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;

/// <summary>
/// A merged workspace symbol with the provider that listed it, which resolves the range of the symbol when a host
/// opens it.
/// </summary>
/// <param name="Provider">The provider that listed the symbol.</param>
/// <param name="Symbol">The symbol as the provider listed it.</param>
/// <param name="Key">
/// The key of the symbol within its document: its kind, container, name and range start, and an occurrence suffix when
/// the same provider lists another symbol with the same four. The key is unique among the entries of one document in the
/// merged list, and stable between queries while the order of the provider holds. A host keys its rows by the document and
/// this value.
/// </param>
public sealed record WorkspaceSymbolEntry(IWorkspaceSymbolProvider Provider, WorkspaceSymbol Symbol, string Key);
