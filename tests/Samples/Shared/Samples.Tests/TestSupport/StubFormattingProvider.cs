using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.Formatting;

#if AVALONIAEDIT
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>Answers every formatting request with the edit it was given.</summary>
/// <param name="edit">The answer, or <see langword="null"/> for a provider that declines.</param>
internal sealed class StubFormattingProvider(WorkspaceEdit? edit) : IFormattingProvider
{
	public Task<WorkspaceEdit?> GetFormattingEditsAsync(FormattingRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult(edit);
}
