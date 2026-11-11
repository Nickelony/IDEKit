using Nickelony.CodeKit.LanguageFeatures.InlayHints;

#if AVALONIAEDIT
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>Answers every inlay hint request with the hints it was given.</summary>
/// <param name="hints">The hints to answer.</param>
internal sealed class FakeInlayHintProvider(params InlayHint[] hints) : IInlayHintProvider
{
	public Task<IReadOnlyList<InlayHint>?> GetInlayHintsAsync(InlayHintRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<IReadOnlyList<InlayHint>?>(hints);
}
