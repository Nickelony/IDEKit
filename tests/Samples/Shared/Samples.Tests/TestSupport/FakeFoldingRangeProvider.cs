using Nickelony.CodeKit.LanguageFeatures.Folding;

#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Answers every folding-range request with the ranges it was given, as a language server that has analyzed
/// the document would.
/// </summary>
/// <param name="ranges">The ranges that every answer holds.</param>
internal sealed class FakeFoldingRangeProvider(params FoldingRange[] ranges) : IFoldingRangeProvider
{
	public Task<IReadOnlyList<FoldingRange>?> GetFoldingRangesAsync(FoldingRangeRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<IReadOnlyList<FoldingRange>?>(ranges);
}
