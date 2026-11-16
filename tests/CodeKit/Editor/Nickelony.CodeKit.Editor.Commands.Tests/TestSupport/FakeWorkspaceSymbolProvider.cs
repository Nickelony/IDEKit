using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.Commands.Tests;

/// <summary>
/// A workspace symbol provider that answers fixed symbols, resolves the range of a symbol
/// that has none, and stands for a server that is loading until a test finishes the load.
/// </summary>
internal sealed class FakeWorkspaceSymbolProvider(IReadOnlyList<WorkspaceSymbol> symbols)
	: IWorkspaceSymbolProvider,
		IWorkspaceSymbolResolver,
		IWorkspaceSymbolReadiness
{
	private readonly TaskCompletionSource _loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>The queries in call order.</summary>
	public List<string> Queries { get; } = [];

	/// <summary>
	/// The range that <see cref="ResolveAsync"/> gives a symbol without one, or <see langword="null"/> to leave
	/// it unresolved.
	/// </summary>
	public TextPositionRange? ResolvedRange { get; init; }

	/// <summary>
	/// Whether the provider is loading, which makes it answer an empty list as a server that loads its projects does.
	/// </summary>
	public bool IsLoading { get; private set; }

	/// <summary>The number of symbols resolved.</summary>
	public int ResolveCount { get; private set; }

	/// <summary>Makes the provider load: it answers nothing until <see cref="FinishLoading"/>.</summary>
	public void StartLoading() => IsLoading = true;

	/// <summary>Ends the load, after which the provider answers its symbols.</summary>
	public void FinishLoading()
	{
		IsLoading = false;
		_loaded.TrySetResult();
	}

	public Task<IReadOnlyList<WorkspaceSymbol>> GetWorkspaceSymbolsAsync(
		WorkspaceSymbolRequest request,
		CancellationToken cancellationToken = default
	)
	{
		Queries.Add(request.Query);
		return Task.FromResult<IReadOnlyList<WorkspaceSymbol>>(IsLoading ? [] : symbols);
	}

	public Task<WorkspaceSymbol> ResolveAsync(WorkspaceSymbol symbol, CancellationToken cancellationToken = default)
	{
		ResolveCount++;

		if (ResolvedRange is not { } range || symbol.Location.Range is not null)
			return Task.FromResult(symbol);

		return Task.FromResult(
			new WorkspaceSymbol(symbol.Name, symbol.Kind, new WorkspaceSymbolLocation(symbol.Location.DocumentUri, range))
			{
				ContainerName = symbol.ContainerName,
				IsDeprecated = symbol.IsDeprecated,
			}
		);
	}

	public Task WaitUntilLoadedAsync(CancellationToken cancellationToken = default) => _loaded.Task.WaitAsync(cancellationToken);
}
