using System.Diagnostics.CodeAnalysis;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.EditorGroups;

/// <summary>
/// Closes tabs of an <see cref="EditorLayout"/> by the close rules, and asks the host before the last tab of an unsaved
/// document goes.
/// </summary>
/// <remarks>
/// <para>
/// A rule chooses
/// its tabs when it starts, and it spares the pinned tabs, except <c>CloseAsync</c>, which closes the tabs it is given,
/// and <see cref="CloseAllAsync"/> and <see cref="CloseAreaAsync"/> with <c>includePinned</c>. The closer closes
/// the chosen tabs one at a time in strip order, and the tabs of a set or an area as one operation.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// A tab needs an answer from the host when no other tab shows its document and the document has unsaved changes,
/// which the host reports through the hook that the constructor takes. A tab whose document another tab
/// still shows closes without a question, so closing one of two views of an unsaved document never asks.
/// </description>
/// </item>
/// <item>
/// <description>
/// The host saves or drops the changes inside its answer, because only it knows how, such as the file
/// to give an untitled document. <see cref="EditorTabCloseDecision.Close"/> closes the tab,
/// and <see cref="EditorTabCloseDecision.Keep"/> stops the whole close at that tab.
/// </description>
/// </item>
/// <item>
/// <description>
/// The closer calls the host on the thread of the dispatcher before the first await of the hook,
/// and it awaits the returned task off that thread. Operations run one after another, so the host is never asked
/// twice at once, and a tab that closed while an operation waited is skipped.
/// </description>
/// </item>
/// </list>
/// <para>
/// A host disposes
/// the views of the closed tabs when <see cref="EditorLayout.TabClosed"/> reports them, because the closer closes a tab
/// through <see cref="EditorLayout.Remove"/>.
/// </para>
/// </remarks>
public sealed class EditorTabCloser : IDisposable
{
	private const string OverloadJustification =
		"The overload takes a list where the other takes one tab, so a call with a tab or a list never binds to the wrong one.";

	private readonly EditorLayout _layout;
	private readonly Func<DocumentUri, bool> _isDirty;
	private readonly Func<EditorTab, CancellationToken, Task<EditorTabCloseDecision>> _confirmCloseAsync;
	private readonly IUiDispatcher _dispatcher;
	private readonly SemaphoreSlim _gate = new(1, 1);
	private readonly CancellationTokenSource _disposal = new();

	private volatile bool _isDisposed;

	/// <param name="layout">The layout whose tabs the closer closes.</param>
	/// <param name="isDirty">
	/// Says whether the document of a URI has unsaved changes. The closer calls it on the dispatcher thread, and it must
	/// answer without waiting. A host that keeps its documents in a <c>DocumentViewCoordinator</c> passes the
	/// <c>IsDocumentDirty</c> extension method of its coordinator. The <c>IsDirty</c> hook of a docking presenter should
	/// answer the same fact, so a tab that shows the unsaved marker is the one whose close asks.
	/// </param>
	/// <param name="confirmCloseAsync">
	/// Asks the host what to do with the unsaved changes of a tab's document that is about to close:
	/// save them or drop them. The closer calls it on the dispatcher thread before the first await,
	/// and never twice at once, so the code before that await may show a window. The token is canceled when the close
	/// is canceled or the closer is disposed. A close that is canceled after the answer leaves the tab open, whatever the
	/// answer was.
	/// </param>
	/// <param name="dispatcher">
	/// The dispatcher of the thread that owns the layout, on which every layout change and every call of the hook runs.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="layout"/>, <paramref name="isDirty"/>,
	/// <paramref name="confirmCloseAsync"/> or <paramref name="dispatcher"/> is <see langword="null"/>.
	/// </exception>
	public EditorTabCloser(
		EditorLayout layout,
		Func<DocumentUri, bool> isDirty,
		Func<EditorTab, CancellationToken, Task<EditorTabCloseDecision>> confirmCloseAsync,
		IUiDispatcher dispatcher
	)
	{
		ArgumentNullException.ThrowIfNull(layout);
		ArgumentNullException.ThrowIfNull(isDirty);
		ArgumentNullException.ThrowIfNull(confirmCloseAsync);
		ArgumentNullException.ThrowIfNull(dispatcher);

		_layout = layout;
		_isDirty = isDirty;
		_confirmCloseAsync = confirmCloseAsync;
		_dispatcher = dispatcher;
	}

	/// <summary>Closes one tab, pinned or not.</summary>
	/// <param name="tab">The tab to close; a tab that is closed already counts as closed.</param>
	/// <param name="cancellationToken">A token that can cancel the close.</param>
	/// <returns>How the close ended.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="tab"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The closer was disposed before the call.</exception>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public Task<EditorTabCloseResult> CloseAsync(EditorTab tab, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(tab);
		return RunAsync(() => [tab], cancellationToken);
	}

	/// <summary>Closes a set of tabs, pinned or not, as one operation.</summary>
	/// <param name="tabs">
	/// The tabs to close, in the order they close; a tab that is closed already counts as closed.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the close.</param>
	/// <returns>How the close ended.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="tabs"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="tabs"/> holds a <see langword="null"/> tab.</exception>
	/// <exception cref="ObjectDisposedException">The closer was disposed before the call.</exception>
	/// <remarks>
	/// The host is asked once for each unsaved document, one at a time, and a <see cref="EditorTabCloseDecision.Keep"/>
	/// answer stops the rest, so closing the tabs of a window with one call
	/// asks in the order of <paramref name="tabs"/> and never keeps closing after the user kept a document.
	/// The tabs after the one that stopped the close stay open.
	/// </remarks>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public Task<EditorTabCloseResult> CloseAsync(IReadOnlyList<EditorTab> tabs, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(tabs);

		if (tabs.Any(static tab => tab is null))
			throw new ArgumentException("The tabs must not hold a null tab.", nameof(tabs));

		EditorTab[] chosen = [.. tabs];

		return RunAsync(() => chosen, cancellationToken);
	}

	/// <summary>
	/// Closes the tabs of an area as one operation, the pinned ones excepted unless a flag includes them.
	/// </summary>
	/// <param name="area">The area whose tabs close, such as a floating window that the user closes.</param>
	/// <param name="includePinned">Whether the pinned tabs close too.</param>
	/// <param name="cancellationToken">A token that can cancel the close.</param>
	/// <returns>How the close ended.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="area"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The closer was disposed before the call.</exception>
	/// <remarks>
	/// The close follows <see cref="CloseAsync(IReadOnlyList{EditorTab}, CancellationToken)"/>:
	/// the host is asked once for each unsaved document, in the order of the groups
	/// of the area, and a <see cref="EditorTabCloseDecision.Keep"/> answer stops the rest. An area whose pinned tabs
	/// stay open stays in the layout. An area that left the layout, or that belongs to another layout, closes no tab,
	/// because its groups may live on in another area.
	/// </remarks>
	public Task<EditorTabCloseResult> CloseAreaAsync(EditorArea area, bool includePinned = false, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(area);
		return RunAsync(() => ChooseInArea(area, includePinned), cancellationToken);
	}

	/// <summary>Closes the other tabs of the group of a tab, the pinned ones excepted.</summary>
	/// <param name="keep">The tab that stays open.</param>
	/// <param name="cancellationToken">A token that can cancel the close.</param>
	/// <returns>How the close ended.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="keep"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The closer was disposed before the call.</exception>
	public Task<EditorTabCloseResult> CloseOthersAsync(EditorTab keep, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(keep);
		return RunAsync(() => ChooseInGroupOf(keep, static (tab, other) => tab != other), cancellationToken);
	}

	/// <summary>Closes the tabs after a tab in its strip, the pinned ones excepted.</summary>
	/// <param name="tab">The tab that stays open together with the tabs before it.</param>
	/// <param name="cancellationToken">A token that can cancel the close.</param>
	/// <returns>How the close ended.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="tab"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The closer was disposed before the call.</exception>
	public Task<EditorTabCloseResult> CloseToTheRightAsync(EditorTab tab, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(tab);

		return RunAsync(
			() => tab.Group is { } group ? ChooseTabs(group.TabList.Skip(group.TabList.IndexOf(tab) + 1), includePinned: false) : [],
			cancellationToken
		);
	}

	/// <summary>Closes the tabs whose documents have no unsaved changes, the pinned ones excepted.</summary>
	/// <param name="group">The group whose tabs close, or <see langword="null"/> for every group.</param>
	/// <param name="cancellationToken">A token that can cancel the close.</param>
	/// <returns>How the close ended.</returns>
	/// <exception cref="ObjectDisposedException">The closer was disposed before the call.</exception>
	public Task<EditorTabCloseResult> CloseSavedAsync(EditorGroup? group = null, CancellationToken cancellationToken = default) =>
		RunAsync(() => ChooseTabs(TabsOf(group).Where(tab => !_isDirty(tab.DocumentUri)), includePinned: false), cancellationToken);

	/// <summary>Closes the tabs of a group, or of every group, the pinned ones excepted unless <paramref name="includePinned"/> is set.</summary>
	/// <param name="group">The group whose tabs close, or <see langword="null"/> for every group.</param>
	/// <param name="includePinned">Whether the pinned tabs close too, as when the window closes.</param>
	/// <param name="cancellationToken">A token that can cancel the close.</param>
	/// <returns>How the close ended.</returns>
	/// <exception cref="ObjectDisposedException">The closer was disposed before the call.</exception>
	public Task<EditorTabCloseResult> CloseAllAsync(
		EditorGroup? group = null,
		bool includePinned = false,
		CancellationToken cancellationToken = default
	)
	{
		return RunAsync(() => ChooseTabs(TabsOf(group), includePinned), cancellationToken);
	}

	/// <summary>Ends the operation that is running and refuses the next one.</summary>
	/// <remarks>
	/// The operation that is running or waiting reports <see cref="EditorTabCloseOutcome.Canceled"/> and keeps the tabs
	/// that closed before.
	/// </remarks>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

		// The gate stays usable, because the operation that holds it releases it when it ends and a waiter that is canceled here leaves it alone.
		_disposal.Cancel();
	}

	private static IReadOnlyList<EditorTab> ChooseTabs(IEnumerable<EditorTab> tabs, bool includePinned) =>
		[.. tabs.Where(tab => includePinned || !tab.IsPinned)];

	private static IReadOnlyList<EditorTab> ChooseInGroupOf(EditorTab tab, Func<EditorTab, EditorTab, bool> choose) =>
		tab.Group is { } group ? ChooseTabs(group.Tabs.Where(other => choose(other, tab)), includePinned: false) : [];

	private IReadOnlyList<EditorTab> ChooseInArea(EditorArea area, bool includePinned) =>
		ReferenceEquals(area.Owner, _layout) ? ChooseTabs(area.Groups.SelectMany(static group => group.Tabs), includePinned) : [];

	private IEnumerable<EditorTab> TabsOf(EditorGroup? group) => (group is null ? _layout.Groups : [group]).SelectMany(each => each.Tabs);

	// The tab that goes last is the one that carries the document away, so it is the one the host is asked about.
	private bool NeedsAnswer(EditorTab tab) =>
		tab.IsOpen && _isDirty(tab.DocumentUri) && !_layout.FindTabs(tab.DocumentUri).Any(other => other != tab);

	private async Task<EditorTabCloseResult> RunAsync(Func<IReadOnlyList<EditorTab>> choose, CancellationToken cancellationToken)
	{
		ObjectDisposedException.ThrowIf(_isDisposed, this);

		// A disposal ends the wait for the gate and the run, so an operation never outlives the closer.
		using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _disposal.Token);
		CancellationToken token = linked.Token;

		try
		{
			await _gate.WaitAsync(token).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (token.IsCancellationRequested)
		{
			return new EditorTabCloseResult(EditorTabCloseOutcome.Canceled, []);
		}

		List<EditorTab> closed = [];

		try
		{
			return await CloseChosenAsync(choose, closed, token).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (token.IsCancellationRequested)
		{
			return new EditorTabCloseResult(EditorTabCloseOutcome.Canceled, closed);
		}
		finally
		{
			_ = _gate.Release();
		}
	}

	private async Task<EditorTabCloseResult> CloseChosenAsync(
		Func<IReadOnlyList<EditorTab>> choose,
		List<EditorTab> closed,
		CancellationToken cancellationToken
	)
	{
		IReadOnlyList<EditorTab> chosen = [];

		await _dispatcher.InvokeAsync(() => chosen = choose(), cancellationToken).ConfigureAwait(false);

		foreach (EditorTab tab in chosen)
		{
			cancellationToken.ThrowIfCancellationRequested();

			bool needsAnswer = false;

			await _dispatcher.InvokeAsync(() => needsAnswer = NeedsAnswer(tab), cancellationToken).ConfigureAwait(false);

			if (needsAnswer && await AskAsync(tab, cancellationToken).ConfigureAwait(false) != EditorTabCloseDecision.Close)
				return new EditorTabCloseResult(EditorTabCloseOutcome.Declined, closed, tab);

			bool removed = false;

			await _dispatcher
				.InvokeAsync(
					() =>
					{
						removed = tab.IsOpen;
						_layout.Remove(tab);
					},

					cancellationToken
				)
				.ConfigureAwait(false);

			if (removed)
				closed.Add(tab);
		}

		return new EditorTabCloseResult(EditorTabCloseOutcome.Closed, closed);
	}

	// The hook starts inside the dispatched action, so its code before the first await may touch the UI; its task is awaited off the dispatcher
	// thread, so a question that stays open does not hold the dispatcher.
	private async Task<EditorTabCloseDecision> AskAsync(EditorTab tab, CancellationToken cancellationToken)
	{
		Task<EditorTabCloseDecision>? asked = null;

		await _dispatcher.InvokeAsync(() => asked = _confirmCloseAsync(tab, cancellationToken), cancellationToken).ConfigureAwait(false);

		return await (asked ?? throw new InvalidOperationException("The dispatcher completed the call without running the hook.")).ConfigureAwait(
			false
		);
	}
}
