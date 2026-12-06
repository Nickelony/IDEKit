using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.AsyncCoordination.Requests;
using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.Toolkit.QuickPick;

/// <summary>
/// Drives one quick pick: it picks the provider by the prefix of the typed text, queries it, ranks the items,
/// keeps the active item, previews it, and accepts it.
/// </summary>
/// <remarks>
/// <para>
/// The controller presents nothing itself. A presenter or a host
/// window reads <see cref="State"/> when <see cref="Changed"/> is raised,
/// and calls <see cref="SetText"/>, <see cref="MoveActiveRow"/>, <see cref="SetActiveRow"/>, <see cref="AcceptAsync"/>,
/// and <see cref="Dismiss"/> for the user's input. The controller belongs
/// to the thread of its dispatcher, which is the creating thread when no dispatcher is passed. That thread starts
/// the queries, calls the providers, and publishes the state, and a query's continuation returns to it through
/// the synchronization context.
/// Only <see cref="Dispose"/> and <see cref="RequestRefresh"/> may run on another thread, and each hands its work
/// to the dispatcher thread.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// Typed text starts a query after <see cref="QuickPickControllerOptions.QueryDebounceDelay"/>, and the first query
/// of a session starts at once. A provider that cancels its own query is a failed query.
/// </description>
/// </item>
/// <item>
/// <description>
/// While the help mode is on, a text that starts with the reserved prefix <c>?</c>, or that no mode claims when no mode
/// has an empty prefix, lists the modes instead.
/// </description>
/// </item>
/// <item>
/// <description>
/// A query that leaves no item shows one row that holds <see cref="IQuickPickProvider.EmptyText"/>
/// and cannot become active.
/// </description>
/// </item>
/// <item>
/// <description>
/// The first selectable row is active after each answer, except that a <see cref="Refresh"/> keeps the item
/// that is active when the answer arrives.
/// </description>
/// </item>
/// <item>
/// <description>
/// The active item is previewed through its provider. A session that ends without an accept, a change of mode,
/// or an answer without an active item cancels the preview.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="AcceptAsync"/> records the item as recently used and then calls the provider.
/// The accepts of the providers run one after another.
/// </description>
/// </item>
/// </list>
/// <para>
/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/QuickPickGuide.md#drive-the-controller">guide</see>
/// states the rest of the contract: stale answers, busy reporting, the accept-once rule, contained failures,
/// and disposal.
/// </para>
/// </remarks>
public sealed class QuickPickController : IDisposable
{
	// A list longer than this is ranked on a pool thread; a shorter one is cheaper to rank than to hand over.
	private const int OffThreadRankingThreshold = 500;

	private readonly IUiDispatcher _dispatcher;
	private readonly QuickPickControllerOptions _options;
	private readonly Action<Exception>? _reportFault;
	private readonly QuickPickRecentTracker _recents;
	private readonly QuickPickPreviewer _preview;
	private readonly QuickPickAcceptGate _acceptGate = new();
	private readonly RequestLifetime _lifetime = new();

	private readonly DispatcherDebouncer _queryDebouncer;
	private readonly DispatcherDebouncer _busyDebouncer;

	// The resolver of the open session. A mode set that SetModes gave waits in _pendingResolver until the next Open takes it.
	private QuickPickModeResolver _resolver;
	private QuickPickModeResolver? _pendingResolver;

	private IQuickPickProvider _mode;

	// The provider whose ItemsChanged the controller listens to: the mode of the open session, and none while no session is open.
	private IQuickPickProvider? _listenedMode;
	private readonly EventHandler _handleItemsChanged;

	private string _text = string.Empty;
	private string _query = string.Empty;

	private IReadOnlyList<QuickPickRow> _rows = [];
	private int _activeRowIndex = -1;

	private bool _keepsActiveItem;

	// Set when a session opens, and cleared by its first answer, which starts on the item the mode names.
	private bool _awaitsFirstAnswer;

	// The rows on screen answer an older text from a change of the text until its answer arrives, so a refresh in between has no active item to keep.
	private bool _isTextAnswerOutstanding;
	private bool _isOpen;
	private bool _isBusy;

	// The newest query whose answer applied, and the state of the interim list that a query showed before its answer.
	private int _answeredGeneration = -1;
	private int _interimGeneration = -1;
	private int _interimSequence;

	// Set when the user made a row active, and cleared when the first interim list of a query shows, so the answer keeps the item that a user
	// chose while the interim lists of that query were on screen.
	private bool _hasUserChosenDuringInterim;

	// The newest list that a provider reported and the dispatcher has not taken yet.
	private readonly object _interimSync = new();

	private (QueryPlan Plan, IReadOnlyList<QuickPickItem> Items)? _pendingInterim;
	private bool _isInterimPosted;

	// Whether a refresh that RequestRefresh posted has not run yet; 1 while one is waiting for the dispatcher.
	private int _isRefreshPosted;

	private Task _queryTask = Task.CompletedTask;

	// A session has a number, so a call that waited across the end of its session can tell. The number of the session whose accept is
	// waiting or running is kept to refuse a second accept of that session.
	private int _session;
	private int _acceptingSession = -1;

	/// <param name="modes">
	/// The modes the host offers, each a provider under a prefix. No two share a prefix, and a quick pick whose help
	/// mode is off needs one with the empty prefix.
	/// </param>
	/// <param name="recentStore">
	/// The store that keeps the recently accepted items between runs, or <see langword="null"/> to keep
	/// them for the life of the controller.
	/// </param>
	/// <param name="options">The controller options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="dispatcher">
	/// The dispatcher of the thread that owns the controller, which runs the debounce and the busy delay and checks
	/// the thread of each member, or <see langword="null"/> for a dispatcher over the synchronization context
	/// of the creating thread.
	/// </param>
	/// <param name="timeProvider">
	/// The source of the timers of the dispatcher that the controller creates when <paramref name="dispatcher"/> is
	/// <see langword="null"/>, or <see langword="null"/> for the system clock. It is ignored when a dispatcher
	/// is passed, because the debounce and the busy delay then run through <see cref="IUiDispatcher.Schedule"/>.
	/// </param>
	/// <param name="reportFault">
	/// Receives each contained failure: a provider that threw or canceled
	/// its own query, a store, or a <see cref="Changed"/> handler. It runs on the creating thread, also for a failure
	/// that <see cref="Dispose"/> contains, and must not throw. <see langword="null"/> drops the failures.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="modes"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="modes"/> fails one of these checks:
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// It holds a <see langword="null"/> entry, a mode without a prefix, or a mode with the reserved prefix <c>?</c>
	/// while <see cref="QuickPickControllerOptions.EnableHelpMode"/> is on.
	/// </description>
	/// </item>
	/// <item><description>Two modes share a prefix, or one provider is in two modes.</description></item>
	/// <item><description>The help mode is off and no mode has the empty prefix.</description></item>
	/// </list>
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// <paramref name="dispatcher"/> is <see langword="null"/> and the creating thread has no
	/// <see cref="SynchronizationContext.Current"/>, or its context is the base <see cref="SynchronizationContext"/> type.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The thread of the dispatcher, which is the creating thread when no dispatcher is passed, owns the controller,
	/// and every method but <see cref="Dispose"/> and <see cref="RequestRefresh"/> throws when another thread
	/// calls it. The controller needs a single-threaded <see cref="SynchronizationContext.Current"/> on that thread
	/// as its route back, because the answers of its providers and its own awaits resume through it, and its timers
	/// do too when no dispatcher is passed. The UI thread of a WPF, Avalonia or Windows Forms host has one; a console
	/// host installs a pump of its own first. The base <see cref="SynchronizationContext"/> type posts to the thread
	/// pool, so the controller refuses it when it creates the dispatcher.
	/// </para>
	/// <para>
	/// The controller does not dispose the providers of its modes or the recent store; the host disposes a provider that
	/// implements <see cref="IDisposable"/> after it disposes the controller.
	/// </para>
	/// </remarks>
	public QuickPickController(
		IReadOnlyList<QuickPickMode> modes,
		IQuickPickRecentStore? recentStore = null,
		QuickPickControllerOptions? options = null,
		IUiDispatcher? dispatcher = null,
		TimeProvider? timeProvider = null,
		Action<Exception>? reportFault = null
	)
	{
		ArgumentNullException.ThrowIfNull(modes);

		_options = options ?? QuickPickControllerOptions.Default;
		_reportFault = reportFault;
		_resolver = new QuickPickModeResolver(modes, _options, ReportFault);
		_dispatcher = dispatcher ?? CreateDispatcher(timeProvider);
		_recents = new QuickPickRecentTracker(recentStore, _options.MaxRecentItems, ReportFault);
		_preview = new QuickPickPreviewer(ReportFault);
		_queryDebouncer = new DispatcherDebouncer(_options.QueryDebounceDelay, _dispatcher);
		_busyDebouncer = new DispatcherDebouncer(_options.BusyDelay, _dispatcher);
		_mode = _resolver.Default;
		_handleItemsChanged = (_, _) => RequestRefresh();
	}

	/// <summary>The state the controller last published.</summary>
	public QuickPickPresentationState State { get; private set; } = QuickPickPresentationState.Closed;

	/// <summary>Raised after <see cref="State"/> changed, on the dispatcher thread.</summary>
	public event EventHandler? Changed;

	/// <summary>Opens a session with the given text, replacing an open session.</summary>
	/// <param name="text">
	/// The text of the input, including the prefix that picks the mode; empty for the default mode.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// The session starts its first query at once. An open session ends without an accept, so its preview is canceled.
	/// </remarks>
	public void Open(string text = "")
	{
		ArgumentNullException.ThrowIfNull(text);

		if (_lifetime.IsDisposed)
			return;

		_dispatcher.VerifyAccess();

		EndSession(cancelPreview: true);

		if (_pendingResolver is not null)
		{
			_resolver = _pendingResolver;
			_pendingResolver = null;
			_mode = _resolver.Default;
		}

		_isOpen = true;
		_awaitsFirstAnswer = true;

		SelectMode(text);
		Publish();
		RunQuery();
	}

	/// <summary>Gives the controller a new set of modes, which the next <see cref="Open"/> starts with.</summary>
	/// <param name="modes">
	/// The modes the host offers from now on, under the rules of the constructor: each a provider under a prefix, and no two
	/// share a prefix.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="modes"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="modes"/> fails one of the checks of the constructor: a <see langword="null"/> entry, a mode without
	/// a prefix, the reserved prefix <c>?</c> while the help mode is on, a shared prefix, one provider in two modes, or no
	/// mode with the empty prefix while the help mode is off. The controller keeps its modes then.
	/// </exception>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// <para>
	/// The set is checked at once and replaces the whole set. An open session keeps the modes it started with, and the
	/// next <see cref="Open"/> starts with the new ones. A second call before that <see cref="Open"/> replaces the first.
	/// The recent items stay, because the controller keeps them by prefix: a mode that comes back under the same prefix
	/// finds its recent items, and the items of a prefix that no mode has wait until one does.
	/// </para>
	/// <para>
	/// The controller reads the prefix of each mode when the set is given, and does not dispose the providers of the old
	/// set, which stay the host's. The call does nothing after <see cref="Dispose"/>.
	/// </para>
	/// </remarks>
	public void SetModes(IReadOnlyList<QuickPickMode> modes)
	{
		ArgumentNullException.ThrowIfNull(modes);

		if (_lifetime.IsDisposed)
			return;

		_dispatcher.VerifyAccess();

		_pendingResolver = new QuickPickModeResolver(modes, _options, ReportFault);
	}

	/// <summary>Changes the text of the input of an open session, as typing does.</summary>
	/// <param name="text">The new text of the input, including the prefix that picks the mode.</param>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// The call does nothing when no session is open or the text is the current one.
	/// </remarks>
	public void SetText(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		if (_lifetime.IsDisposed)
			return;

		_dispatcher.VerifyAccess();

		if (_isOpen && text != _text)
			ChangeText(text, startNow: false);
	}

	/// <summary>Runs the current query again and keeps the active item when the new answer holds its key.</summary>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// A host calls it when the candidates of the provider changed, such as a file list after a file was created.
	/// The item that stays active is the one that is active when the answer arrives, so a move
	/// of the user while the query runs holds. A refresh that arrives before the answer to typed text finds the rows
	/// of the older text, so the first row of the new answer is active.
	/// </remarks>
	public void Refresh()
	{
		if (_lifetime.IsDisposed)
			return;

		_dispatcher.VerifyAccess();

		if (!_isOpen)
			return;

		_keepsActiveItem = !_isTextAnswerOutstanding;
		RunQuery();
	}

	/// <summary>Asks for <see cref="Refresh"/> from any thread, which runs on the dispatcher thread.</summary>
	/// <remarks>
	/// A provider event that arrives on a pool thread calls this member directly, as the controller does for
	/// <see cref="IQuickPickProvider.ItemsChanged"/> of the mode of the open session. The refresh runs when the
	/// dispatcher thread pumps its context, and a controller that is disposed or whose thread is gone ignores it.
	/// Requests that arrive before the dispatcher runs the posted refresh share it, so a burst of events usually
	/// costs one query.
	/// </remarks>
	public void RequestRefresh()
	{
		if (_lifetime.IsDisposed || Interlocked.Exchange(ref _isRefreshPosted, 1) == 1)
			return;

		_dispatcher.Post(RunRequestedRefresh);
	}

	// The flag clears before the refresh runs, so a request that arrives during it posts another refresh, which sees the change behind that request.
	private void RunRequestedRefresh()
	{
		Volatile.Write(ref _isRefreshPosted, 0);
		Refresh();
	}

	/// <summary>Moves the active row by a number of selectable rows, skipping separators and disabled items.</summary>
	/// <param name="delta">The number of selectable rows to move; negative moves up.</param>
	/// <param name="wrap">
	/// <see langword="true"/> to continue from the opposite end when the move passes an end;
	/// <see langword="false"/> to stop at the end, as a page move does.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when a different row became active; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	public bool MoveActiveRow(int delta, bool wrap = true)
	{
		if (_lifetime.IsDisposed)
			return false;

		_dispatcher.VerifyAccess();

		if (!_isOpen)
			return false;

		List<int> selectable = [];

		for (int index = 0; index < _rows.Count; index++)
		{
			if (_rows[index].IsSelectable)
				selectable.Add(index);
		}

		if (selectable.Count == 0 || delta == 0)
			return false;

		int position = selectable.IndexOf(_activeRowIndex);

		// Without an active row, a move down starts at the first row and a move up at the last.
		int target = position < 0 ? (delta > 0 ? delta - 1 : selectable.Count + delta) : position + delta;
		target = wrap ? ((target % selectable.Count) + selectable.Count) % selectable.Count : Math.Clamp(target, 0, selectable.Count - 1);

		return ActivateRow(selectable[target]);
	}

	/// <summary>Makes a row active, as a click or a pointer move does.</summary>
	/// <param name="rowIndex">The index in <see cref="QuickPickPresentationState.Rows"/> of an enabled item.</param>
	/// <returns>
	/// <see langword="true"/> when the row became active; <see langword="false"/> when the row is already active,
	/// is a separator, holds a disabled item, or does not exist.
	/// </returns>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	public bool SetActiveRow(int rowIndex)
	{
		if (_lifetime.IsDisposed)
			return false;

		_dispatcher.VerifyAccess();

		return _isOpen && rowIndex >= 0 && rowIndex < _rows.Count && _rows[rowIndex].IsSelectable && ActivateRow(rowIndex);
	}

	/// <summary>
	/// Accepts the active item: it waits for the answer to the typed text, closes the session, and calls the provider.
	/// </summary>
	/// <param name="openToSide">
	/// The value of <see cref="QuickPickAcceptRequest.OpenToSide"/> that the provider reads, which asks it to open
	/// the item beside the current view.
	/// </param>
	/// <returns>
	/// A task that completes after the provider's accept ends, with <see langword="true"/> when an item was accepted,
	/// and <see langword="false"/> when no session is open, another call is already accepting, no item is active,
	/// or the session ended while the call waited.
	/// </returns>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the controller's dispatcher thread; the call throws.
	/// </exception>
	/// <remarks>
	/// A session accepts at most once, because the session is closed before the provider runs. A call that waited
	/// when its session ended accepts nothing, even in a session that opened since. The provider's accept starts
	/// when the earlier accept of any session completed. Accepting a mode in the list of modes switches to that mode,
	/// keeps the session open, and reports <see langword="true"/>. The task does not fault: a failure of the provider
	/// is reported.
	/// </remarks>
	public Task<bool> AcceptAsync(bool openToSide = false)
	{
		if (_lifetime.IsDisposed)
			return Task.FromResult(false);

		_dispatcher.VerifyAccess();

		return AcceptCoreAsync(openToSide);
	}

	/// <summary>Ends the session without accepting, and cancels the preview.</summary>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// The call does nothing when no session is open.
	/// </remarks>
	public void Dismiss()
	{
		if (_lifetime.IsDisposed)
			return;

		_dispatcher.VerifyAccess();

		if (!_isOpen)
			return;

		EndSession(cancelPreview: true);
		Publish();
	}

	/// <summary>Ends the session, cancels the preview and in-flight query, and stops the controller.</summary>
	/// <remarks>
	/// Disposal is idempotent and does not verify the thread, because it runs during the teardown
	/// of the host. On the dispatcher thread it completes before it returns. From another thread, it makes every member
	/// return without effect and cancels the query in flight at once, then posts the rest to the dispatcher thread:
	/// ending the session, the preview and deactivation hooks, and the closed <see cref="State"/> that raises
	/// <see cref="Changed"/> run there when the thread pumps its context. A dispatcher thread that is gone drops
	/// the posted part without a fault report.
	/// </remarks>
	public void Dispose()
	{
		if (_dispatcher.CheckAccess())
		{
			TearDown();
			return;
		}

		// Another thread touches only the lifetime, which is thread-safe, makes every member inert, and cancels the work in flight.
		// The state belongs to the dispatcher thread, so the teardown that touches it and calls the host goes there. A disposal that finds
		// the lifetime disposed has nothing to add, and two that race both post, which the teardown absorbs.
		if (_lifetime.IsDisposed)
			return;

		_lifetime.Dispose();
		_dispatcher.Post(TearDown);
	}

	// Runs on the dispatcher thread only. A repeated run finds the session ended and the preview forgotten, so it does nothing: a disposal on the
	// dispatcher thread can finish a teardown that another thread posted before the thread pumped, and the posted run then has nothing left.
	private void TearDown()
	{
		bool wasOpen = _isOpen;

		EndSession(cancelPreview: true);

		_lifetime.Dispose();
		_queryDebouncer.Dispose();
		_busyDebouncer.Dispose();
		_recents.Dispose();

		if (wasOpen)
			Publish();
	}

	private static SynchronizationContextDispatcher CreateDispatcher(TimeProvider? timeProvider)
	{
		try
		{
			return new SynchronizationContextDispatcher(timeProvider);
		}
		catch (InvalidOperationException exception)
		{
			throw new InvalidOperationException(
				"A quick-pick controller belongs to the thread that creates it, and that thread needs a single-threaded synchronization context. "
					+ "Create the controller on the UI thread of the host, pass a dispatcher, or install a pump of your own on the thread first; the base "
					+ "SynchronizationContext type posts to the thread pool and does not qualify.",

				exception
			);
		}
	}

	private void ReportFault(Exception exception) => _reportFault?.Invoke(exception);

	// A member of a provider that describes the mode can throw, and the controller then uses the fallback instead of failing the session.
	private T Read<T>(Func<T> read, T fallback) => CallbackContainment.RunOrDefault(read, fallback, ReportFault);

	private void SelectMode(string text)
	{
		_text = text;
		(_mode, _query) = _resolver.Resolve(text);

		ListenToMode();
	}

	// The controller refreshes by itself when the open mode says its candidates changed, and stops listening when the mode stops being the open one.
	private void ListenToMode()
	{
		IQuickPickProvider? wanted = _isOpen ? _mode : null;

		if (ReferenceEquals(_listenedMode, wanted))
			return;

		if (_listenedMode is { } previous)
			CallbackContainment.TryRun(() => previous.ItemsChanged -= _handleItemsChanged, ReportFault);

		_listenedMode = wanted;

		if (wanted is not null)
			CallbackContainment.TryRun(() => wanted.ItemsChanged += _handleItemsChanged, ReportFault);
	}

	private void ChangeText(string text, bool startNow)
	{
		IQuickPickProvider previousMode = _mode;

		SelectMode(text);
		_keepsActiveItem = false;

		_isTextAnswerOutstanding = true;

		// The answer to the older text must never show, so the query in flight is canceled and its answer is made stale.
		_lifetime.CancelAndInvalidate();
		_lifetime.AdvanceGeneration();

		if (!ReferenceEquals(previousMode, _mode))
		{
			// The rows belong to the mode that answered them, and so does the preview.
			_preview.Cancel();
			Deactivate(previousMode);
			_busyDebouncer.Cancel();

			_rows = [];
			_activeRowIndex = -1;
			_isBusy = false;
		}

		Publish();

		if (startNow)
			RunQuery();
		else
			_queryDebouncer.Arm(RunQuery, ReadQueryDelay(_mode));
	}

	// A mode may ask for its own rest before a query; a missing or negative value falls back to the delay of the controller.
	private TimeSpan ReadQueryDelay(IQuickPickProvider mode) =>
		Read<TimeSpan?>(() => mode.QueryDebounceDelay, fallback: null) is { } delay && delay >= TimeSpan.Zero ? delay : _options.QueryDebounceDelay;

	private void Deactivate(IQuickPickProvider mode) => CallbackContainment.TryRun(mode.OnDeactivated, ReportFault);

	private void RunQuery()
	{
		if (_lifetime.IsDisposed || !_isOpen)
			return;

		_queryDebouncer.Cancel();

		int generation = _lifetime.AdvanceGeneration();
		IQuickPickProvider provider = _mode;
		string query = _query;

		// The ranking runs on any thread, so what it needs from the provider is read here, on the dispatcher thread.
		QuickPickGroup? recentGroup = Read(() => provider.RecentGroup, fallback: null);
		QuickPickFilterMode filterMode = Read(() => provider.FilterMode, QuickPickFilterMode.Fuzzy);
		string? emptyText = query.Trim().Length > 0 ? Read<string?>(() => provider.EmptyText, fallback: null) : null;
		string recentPrefix = _resolver.PrefixOf(provider);
		IReadOnlyList<string> recentKeys = recentGroup is null ? [] : _recents.GetRecentKeys(recentPrefix);
		string filterText = Read(() => provider.GetFilterText(query), query) ?? query;

		StartBusyTimer(generation);

		_queryTask = RunQueryAsync(
			new QueryPlan(provider, query, recentPrefix, recentKeys, filterText, filterMode, recentGroup, emptyText, generation)
		);
	}

	private async Task RunQueryAsync(QueryPlan plan)
	{
		try
		{
			// The first query can start before the store has answered, so a mode with recent items waits for the store and then reads the keys.
			if (plan.RecentGroup is not null && !_recents.IsLoaded)
			{
				await _recents.WhenLoadedAsync.ConfigureAwait(true);

				if (!_isOpen || !_lifetime.IsCurrent(plan.Generation))
					return;

				plan = plan with { RecentKeys = _recents.GetRecentKeys(plan.RecentPrefix) };
			}

			// The lifetime cancels the previous query when a newer one starts, and drops its answer even if the provider ignored the token.
			// The provider starts on this thread, and the ranking runs wherever the answer arrives or on a pool thread. The publication and
			// the failure report resume on the synchronization context of the creating thread, the dispatcher thread.
			RequestOutcome outcome = await _lifetime
				.RunAsync(
					state: plan,
					computeAsync: ComputeRowsAsync,
					apply: rows => ApplyRows(plan.Generation, rows),

					onFailure: exception =>
					{
						ReportFault(exception);
						CallbackContainment.TryRun(() => ApplyFailure(plan.Generation), ReportFault);
					}
				)
				.ConfigureAwait(true);

			// A cancellation that neither the controller nor the user asked for, such as a timeout of the provider's own client, still
			// belongs to the current query, so it ends the wait and reports the failure.
			if (outcome == RequestOutcome.Canceled && _isOpen && _lifetime.IsCurrent(plan.Generation))
			{
				ReportFault(new OperationCanceledException("The provider canceled its own query."));
				ApplyFailure(plan.Generation);
			}
		}
		catch (OperationCanceledException)
		{
			// A superseded or dismissed query reports cancellation, not a failure.
		}
		catch (Exception)
		{
			// The failure callback reported the exception when this query still owned the slot; a superseded query's failure carries no information.
		}
	}

	private async Task<IReadOnlyList<QuickPickRow>> ComputeRowsAsync(QueryPlan plan, CancellationToken cancellationToken)
	{
		var request = new QuickPickRequest(plan.Query, plan.RecentKeys) { ReportInterimItems = items => PostInterim(plan, items) };

		IReadOnlyList<QuickPickItem> items = await plan.Provider.GetItemsAsync(request, cancellationToken).ConfigureAwait(false) ?? [];

		IReadOnlyList<QuickPickRow> rows = await RankAsync(
				filterMode: plan.FilterMode,
				recentGroup: plan.RecentGroup,
				items,
				filterText: plan.FilterText,
				recentKeys: plan.RecentKeys,
				cancellationToken
			)
			.ConfigureAwait(false);

		// A query that leaves no item shows one message row instead of an empty box.
		return rows.Count == 0 && plan.EmptyText is not null ? [QuickPickRow.ForMessage(plan.EmptyText)] : rows;
	}

	// A provider reports from any thread, so the list is handed to the dispatcher thread, where the stale checks run. A report that arrives
	// before the dispatcher took the one before it replaces that one, so a provider that reports faster than the dispatcher ranks queues one list.
	private void PostInterim(QueryPlan plan, IReadOnlyList<QuickPickItem> items)
	{
		if (items is not { Count: > 0 } || _lifetime.IsDisposed)
			return;

		lock (_interimSync)
		{
			_pendingInterim = (plan, items);

			if (_isInterimPosted)
				return;

			_isInterimPosted = true;
		}

		_dispatcher.Post(TakeInterim);
	}

	private void TakeInterim()
	{
		(QueryPlan Plan, IReadOnlyList<QuickPickItem> Items)? pending;

		lock (_interimSync)
		{
			pending = _pendingInterim;

			_pendingInterim = null;
			_isInterimPosted = false;
		}

		if (pending is { } taken)
			_ = ApplyInterimAsync(taken.Plan, taken.Items);
	}

	private async Task ApplyInterimAsync(QueryPlan plan, IReadOnlyList<QuickPickItem> items)
	{
		if (!CanApplyInterim(plan))
			return;

		// A newer report supersedes an older one that is still being ranked.
		int sequence = ++_interimSequence;

		try
		{
			IReadOnlyList<QuickPickRow> rows = await RankAsync(
					filterMode: plan.FilterMode,
					recentGroup: plan.RecentGroup,
					items,
					filterText: plan.FilterText,
					recentKeys: plan.RecentKeys,
					cancellationToken: _lifetime.LifetimeToken
				)
				.ConfigureAwait(true);

			if (sequence == _interimSequence && rows.Count > 0 && CanApplyInterim(plan))
				ApplyInterimRows(plan.Generation, rows);
		}
		catch (OperationCanceledException)
		{
			// The controller was disposed while the list was ranked.
		}
		catch (Exception exception)
		{
			ReportFault(exception);
		}
	}

	// The query that the interim list answers must still be the newest, and its final answer must not have applied.
	private bool CanApplyInterim(QueryPlan plan) => _isOpen && _lifetime.IsCurrent(plan.Generation) && _answeredGeneration != plan.Generation;

	private void ApplyInterimRows(int generation, IReadOnlyList<QuickPickRow> rows)
	{
		// The first interim list of a query starts where the final answer would, and a later one keeps the item that is active now.
		bool isFirstList = _interimGeneration != generation;
		string? preferredKey = isFirstList && !_keepsActiveItem ? null : State.ActiveItem?.Key;

		if (isFirstList)
		{
			_hasUserChosenDuringInterim = false;

			if (_awaitsFirstAnswer)
				preferredKey ??= Read<string?>(() => _mode.InitialActiveKey, fallback: null);
		}

		_rows = rows;
		_activeRowIndex = ChooseActiveRow(rows, preferredKey);
		_interimGeneration = generation;

		Publish();
		SyncPreview();
	}

	private Task<IReadOnlyList<QuickPickRow>> RankAsync(
		QuickPickFilterMode filterMode,
		QuickPickGroup? recentGroup,
		IReadOnlyList<QuickPickItem> items,
		string filterText,
		IReadOnlyList<string> recentKeys,
		CancellationToken cancellationToken
	)
	{
		IReadOnlyList<QuickPickRow> Rank()
		{
			return QuickPickRanker.Rank(
				filterMode,
				recentGroup,
				items,
				query: filterText,
				recentKeys,
				maxItems: _options.MaxItems,
				createMatcher: _options.CreateMatcher,
				cancellationToken
			);
		}

		return items.Count > OffThreadRankingThreshold && _dispatcher.CheckAccess() ? Task.Run(Rank, cancellationToken) : Task.FromResult(Rank());
	}

	private void ApplyRows(int generation, IReadOnlyList<QuickPickRow> rows)
	{
		if (!_isOpen || !_lifetime.IsCurrent(generation))
			return;

		_busyDebouncer.Cancel();

		// A refresh keeps the item that is active now, which is not the item that was active when the query started.
		string? keptKey = _keepsActiveItem ? State.ActiveItem?.Key : null;

		// A user who chose an item while the interim lists of this query showed keeps it through the final answer.
		if (keptKey is null && _interimGeneration == generation && _hasUserChosenDuringInterim)
			keptKey = State.ActiveItem?.Key;

		_answeredGeneration = generation;
		_hasUserChosenDuringInterim = false;
		_keepsActiveItem = false;
		_isTextAnswerOutstanding = false;
		_isBusy = false;
		_rows = rows;

		string? preferredKey = keptKey;

		if (_awaitsFirstAnswer)
		{
			_awaitsFirstAnswer = false;
			preferredKey ??= Read<string?>(() => _mode.InitialActiveKey, fallback: null);
		}

		_activeRowIndex = ChooseActiveRow(rows, preferredKey);

		Publish();
		SyncPreview();
	}

	private void ApplyFailure(int generation)
	{
		if (!_isOpen || !_lifetime.IsCurrent(generation))
			return;

		_busyDebouncer.Cancel();

		_answeredGeneration = generation;
		_keepsActiveItem = false;
		_isTextAnswerOutstanding = false;
		_isBusy = false;
		_rows = [];
		_activeRowIndex = -1;

		Publish();
		SyncPreview();
	}

	private static int ChooseActiveRow(IReadOnlyList<QuickPickRow> rows, string? preferredKey)
	{
		if (preferredKey is not null)
		{
			for (int index = 0; index < rows.Count; index++)
			{
				if (rows[index] is { IsSelectable: true, Item: { } item } && item.Key == preferredKey)
					return index;
			}
		}

		for (int index = 0; index < rows.Count; index++)
		{
			if (rows[index].IsSelectable)
				return index;
		}

		return -1;
	}

	private bool ActivateRow(int rowIndex)
	{
		if (rowIndex == _activeRowIndex)
			return false;

		_activeRowIndex = rowIndex;
		_hasUserChosenDuringInterim = true;

		Publish();
		SyncPreview();

		return true;
	}

	private bool IsSessionOpen(int session) => !_lifetime.IsDisposed && _isOpen && _session == session;

	private async Task<bool> AcceptCoreAsync(bool openToSide)
	{
		if (!_isOpen || _acceptingSession == _session)
			return false;

		int session = _session;

		_acceptingSession = session;

		IQuickPickProvider provider;
		QuickPickAcceptRequest request;

		try
		{
			// An accept that follows typing waits for the answer to the text that was typed, so it never accepts a row of an older text.
			await CompleteQueryAsync(session).ConfigureAwait(true);

			if (!IsSessionOpen(session) || State.ActiveItem is not { IsEnabled: true } active)
				return false;

			provider = _mode;
			request = new QuickPickAcceptRequest(active, _query) { OpenToSide = openToSide };

			if (ReferenceEquals(provider, _resolver.Help))
			{
				// Accepting a mode of the list switches to that mode and keeps the session open.
				ChangeText(request.Item.Key, startNow: true);
				return true;
			}

			RecordRecent(provider, request.Item);

			// The accept keeps what the preview changed, so the provider is not asked to cancel it.
			EndSession(cancelPreview: false);
			Publish();
		}
		finally
		{
			// Only the accept of the session that is still current holds the flag; a session that opened since has set its own.
			if (_acceptingSession == session)
				_acceptingSession = -1;
		}

		await _acceptGate.RunAsync(() => AcceptInProviderAsync(provider, request)).ConfigureAwait(true);

		return true;
	}

	// Starts the query that typing scheduled and waits until the newest query of the session has answered or has been dropped.
	private async Task CompleteQueryAsync(int session)
	{
		while (IsSessionOpen(session))
		{
			if (_queryDebouncer.IsPending)
				RunQuery();

			Task query = _queryTask;

			if (query.IsCompleted)
				return;

			await query.ConfigureAwait(true);
		}
	}

	private async Task AcceptInProviderAsync(IQuickPickProvider provider, QuickPickAcceptRequest request)
	{
		try
		{
			await provider.AcceptAsync(request, _lifetime.LifetimeToken).ConfigureAwait(true);
		}
		catch (OperationCanceledException) when (_lifetime.IsDisposed)
		{
			// The controller was disposed while the provider accepted, which ends the accept.
		}
		catch (Exception exception)
		{
			ReportFault(exception);
		}
	}

	private void RecordRecent(IQuickPickProvider provider, QuickPickItem item)
	{
		if (Read(() => provider.RecentGroup, fallback: null) is not null)
			_recents.Record(_resolver.PrefixOf(provider), item.Key);
	}

	// Previews the active item through the mode that listed it, and cancels the preview of the previous item when nothing can be previewed.
	private void SyncPreview()
	{
		if (!_isOpen || State.ActiveItem is not { IsEnabled: true } item)
		{
			_preview.Cancel();
			return;
		}

		_preview.Show(_mode, item);
	}

	private void EndSession(bool cancelPreview)
	{
		_queryDebouncer.Cancel();
		_busyDebouncer.Cancel();

		_lifetime.CancelAndInvalidate();
		_lifetime.AdvanceGeneration();

		if (cancelPreview)
			_preview.Cancel();
		else
			_preview.Forget();

		if (_isOpen)
			Deactivate(_mode);

		// The next session is a different one, and an accept that waits for this one finds the number changed.
		_session++;
		_acceptingSession = -1;
		_isOpen = false;
		_isBusy = false;
		_keepsActiveItem = false;
		_isTextAnswerOutstanding = false;
		_text = string.Empty;
		_query = string.Empty;
		_rows = [];
		_activeRowIndex = -1;
		_mode = _resolver.Default;

		ListenToMode();
	}

	private void StartBusyTimer(int generation)
	{
		_busyDebouncer.Arm(() =>
		{
			if (_isOpen && !_isBusy && _lifetime.IsCurrent(generation))
			{
				_isBusy = true;
				Publish();
			}
		});
	}

	private void Publish()
	{
		State = _isOpen
			? new QuickPickPresentationState
			{
				IsOpen = true,
				Text = _text,
				Placeholder = Read(() => _mode.Placeholder, fallback: string.Empty) ?? string.Empty,
				Rows = _rows,
				ActiveRowIndex = _activeRowIndex,
				IsBusy = _isBusy,
			}
			: QuickPickPresentationState.Closed;

		CallbackContainment.TryRun(() => Changed?.Invoke(this, EventArgs.Empty), ReportFault);
	}

	// What one query needs from the provider, read on the dispatcher thread because the ranking can run on any thread.
	private readonly record struct QueryPlan(
		IQuickPickProvider Provider,
		string Query,
		string RecentPrefix,
		IReadOnlyList<string> RecentKeys,
		string FilterText,
		QuickPickFilterMode FilterMode,
		QuickPickGroup? RecentGroup,
		string? EmptyText,
		int Generation
	);
}
