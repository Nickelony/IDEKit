using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;

namespace Nickelony.CodeKit.Editor.Commands.Tests;

/// <summary>A workspace symbol provider whose every search fails.</summary>
internal sealed class ThrowingWorkspaceSymbolProvider(string message) : IWorkspaceSymbolProvider
{
	public Task<IReadOnlyList<WorkspaceSymbol>> GetWorkspaceSymbolsAsync(
		WorkspaceSymbolRequest request,
		CancellationToken cancellationToken = default
	)
	{
		throw new InvalidOperationException(message);
	}
}
