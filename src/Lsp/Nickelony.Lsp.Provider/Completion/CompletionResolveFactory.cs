using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Builds the lazy-resolve callback for a parsed completion item whose detail or documentation is incomplete.
/// </summary>
/// <remarks>
/// The parser decides whether an item needs resolution before invoking the factory, and passes the item's zero-based
/// protocol ordering rank so a resolved item keeps the same priority hint.
/// </remarks>
internal delegate Func<CancellationToken, Task<CompletionItem>> CompletionResolveFactory(
	CompletionItem item,
	CompletionItemPayload payload,
	int priorityRank
);
