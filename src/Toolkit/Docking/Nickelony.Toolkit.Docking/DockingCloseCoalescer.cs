using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.EditorGroups;

namespace Nickelony.Toolkit.Docking;

/// <summary>
/// Collects the close requests of one dispatcher turn into one close, so the user is asked once for each unsaved
/// document and a kept document stops the rest.
/// </summary>
/// <remarks>
/// <para>
/// A docking library asks to close a window through one request
/// for each document in it, or for the window itself, and the question about unsaved text is asynchronous.
/// The adapter cancels each request, hands it to the coalescer, and the coalescer closes everything it collected
/// through the <see cref="EditorTabCloser"/> when the turn ends: the tabs of a single window by area,
/// and any other set by tab. The tabs close pinned or not, as the user who closes a window means.
/// </para>
/// </remarks>
public sealed class DockingCloseCoalescer
{
	private readonly Func<IReadOnlyList<EditorTab>, Task<EditorTabCloseResult>> _closeTabsAsync;
	private readonly Func<EditorArea, Task<EditorTabCloseResult>> _closeAreaAsync;
	private readonly IUiDispatcher _dispatcher;
	private readonly List<EditorTab> _tabs = [];
	private readonly List<EditorArea> _areas = [];

	private TaskCompletionSource<EditorTabCloseResult>? _batch;

	/// <param name="closer">The closer that applies the close rules and asks the host.</param>
	/// <param name="dispatcher">The dispatcher of the thread that owns the layout, on which the close starts.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="closer"/> or <paramref name="dispatcher"/> is <see langword="null"/>.
	/// </exception>
	public DockingCloseCoalescer(EditorTabCloser closer, IUiDispatcher dispatcher)
	{
		ArgumentNullException.ThrowIfNull(closer);
		ArgumentNullException.ThrowIfNull(dispatcher);

		_closeTabsAsync = tabs => closer.CloseAsync(tabs);
		_closeAreaAsync = area => closer.CloseAreaAsync(area, includePinned: true);
		_dispatcher = dispatcher;
	}

	internal DockingCloseCoalescer(
		Func<IReadOnlyList<EditorTab>, Task<EditorTabCloseResult>> closeTabsAsync,
		Func<EditorArea, Task<EditorTabCloseResult>> closeAreaAsync,
		IUiDispatcher dispatcher
	)
	{
		_closeTabsAsync = closeTabsAsync;
		_closeAreaAsync = closeAreaAsync;
		_dispatcher = dispatcher;
	}

	/// <summary>Asks for the close of one tab, which closes pinned or not.</summary>
	/// <param name="tab">The tab the library asked to close.</param>
	/// <returns>A task that ends with the close of the whole batch that the request joined.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="tab"/> is <see langword="null"/>.</exception>
	public Task<EditorTabCloseResult> CloseAsync(EditorTab tab)
	{
		ArgumentNullException.ThrowIfNull(tab);

		if (!_tabs.Contains(tab))
			_tabs.Add(tab);

		return JoinBatchAsync();
	}

	/// <summary>Asks for the close of every tab of a floating area, the pinned ones too.</summary>
	/// <param name="area">The area whose window the library asked to close.</param>
	/// <returns>A task that ends with the close of the whole batch that the request joined.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="area"/> is <see langword="null"/>.</exception>
	public Task<EditorTabCloseResult> CloseAsync(EditorArea area)
	{
		ArgumentNullException.ThrowIfNull(area);

		if (!_areas.Contains(area))
			_areas.Add(area);

		return JoinBatchAsync();
	}

	private Task<EditorTabCloseResult> JoinBatchAsync()
	{
		if (_batch is { } running)
			return running.Task;

		var batch = new TaskCompletionSource<EditorTabCloseResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		_batch = batch;

		_dispatcher.Post(() => _ = RunAsync(batch));

		return batch.Task;
	}

	private async Task RunAsync(TaskCompletionSource<EditorTabCloseResult> batch)
	{
		EditorTab[] tabs = [.. _tabs];
		EditorArea[] areas = [.. _areas];

		_tabs.Clear();
		_areas.Clear();

		_batch = null;

		try
		{
			EditorTab[] chosen = [.. tabs.Concat(areas.SelectMany(static area => area.Groups.SelectMany(static group => group.Tabs))).Distinct()];

			EditorTabCloseResult result =
				tabs.Length == 0 && areas.Length == 1
					? await _closeAreaAsync(areas[0]).ConfigureAwait(false)
					: await _closeTabsAsync(chosen).ConfigureAwait(false);

			batch.SetResult(result);
		}
		catch (Exception exception)
		{
			batch.SetException(exception);
		}
	}
}
