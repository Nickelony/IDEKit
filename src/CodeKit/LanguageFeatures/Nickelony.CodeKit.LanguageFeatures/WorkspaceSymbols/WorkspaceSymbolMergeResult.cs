namespace Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;

/// <summary>The merged answer of several workspace symbol providers to one request.</summary>
/// <param name="Entries">
/// The symbols without duplicates, the ones of the first provider first, each in the order its provider gave them.
/// </param>
/// <param name="Faults">The failure of each provider that threw, in the order of the providers.</param>
public sealed record WorkspaceSymbolMergeResult(IReadOnlyList<WorkspaceSymbolEntry> Entries, IReadOnlyList<Exception> Faults);
