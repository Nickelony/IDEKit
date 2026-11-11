using Nickelony.CodeKit.LanguageFeatures.SelectionRanges;
using Nickelony.CodeKit.Text;

#if AVALONIAEDIT
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>Answers every selection range request with the chain it was given.</summary>
/// <param name="chain">The ranges that enclose the offset, from the innermost outward.</param>
internal sealed class FakeSelectionRangeProvider(params TextRange[] chain) : ISelectionRangeProvider
{
	public Task<IReadOnlyList<TextRange>> GetSelectionRangesAsync(SelectionRangeRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<IReadOnlyList<TextRange>>(chain);
}
