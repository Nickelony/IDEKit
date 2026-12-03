using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.EditorGroups;

namespace Nickelony.Toolkit.Docking;

/// <summary>
/// Keeps an editor layout and a docking library in step both ways, with the layout as the source of truth.
/// </summary>
/// <remarks>
/// <para>
/// A library edit is a proposal: <see cref="Reconcile"/> reads what the library shows,
/// the layout applies its rules to it, and the library then shows the layout
/// again where the two differ. A change of the layout reaches the library through <see cref="ApplyLayout"/> on its own.
/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DockingGuide.md#how-an-edit-travels">docking
/// guide</see> walks through each step.
/// </para>
/// <para>
/// A synchronizer belongs to the thread of its library and of its layout.
/// Call <see cref="ApplyLayout"/> once after the wiring so the library shows the layout, and dispose the synchronizer
/// before the library.
/// </para>
/// </remarks>
public sealed class DockingSynchronizer : IDisposable
{
	private readonly EditorLayout _layout;
	private readonly IDockingTarget _target;
	private readonly IUiDispatcher _dispatcher;
	private readonly ILogger _logger;
	private readonly DockingSnapshotApplier _applier;

	// The layout as the library was last made to show it, which tells a move of the layout from an edit of the library while a reconcile waits.
	private DockingSnapshot? _synced;

	private int _deferrals;

	private bool _isPosted;
	private bool _isPending;
	private bool _isApplying;
	private bool _isDisposed;

	/// <param name="layout">The layout that owns the arrangement.</param>
	/// <param name="target">The surface over the docking library.</param>
	/// <param name="dispatcher">
	/// The dispatcher of the thread that owns the layout and the library, on which a requested reconcile runs.
	/// </param>
	/// <param name="logger">
	/// Receives a reconcile or an apply that failed, or <see langword="null"/> to log nothing.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="layout"/>, <paramref name="target"/> or <paramref name="dispatcher"/> is <see langword="null"/>.
	/// </exception>
	public DockingSynchronizer(EditorLayout layout, IDockingTarget target, IUiDispatcher dispatcher, ILogger? logger = null)
	{
		ArgumentNullException.ThrowIfNull(layout);
		ArgumentNullException.ThrowIfNull(target);
		ArgumentNullException.ThrowIfNull(dispatcher);

		_layout = layout;
		_target = target;
		_dispatcher = dispatcher;
		_logger = logger ?? NullLogger.Instance;
		_applier = new DockingSnapshotApplier(layout, Map);

		layout.Changed += HandleLayoutChanged;
	}

	/// <summary>The pairs of library objects and layout elements, which the target reads and binds.</summary>
	public DockingMap Map { get; } = new();

	/// <summary>
	/// Reads what the library shows, applies it to the layout, and makes the library equal the layout when they differ.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A call that arrives while the synchronizer is applying a change, or after it was disposed, does nothing.
	/// </para>
	/// <para>
	/// A reconcile that fails is logged, and the layout is shown over the library, because the layout is the source
	/// of truth and a failed read leaves the library as the only part that can be wrong. No exception leaves the call,
	/// so a posted reconcile cannot end the dispatcher.
	/// </para>
	/// </remarks>
	public void Reconcile()
	{
		if (_isApplying || _isDisposed)
			return;

		_isApplying = true;

		try
		{
			ReconcileCore();
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			ShowLayoutAfterFault(exception);
		}
		finally
		{
			_isApplying = false;
		}
	}

	/// <summary>Makes the library show the layout, which a change of the layout needs and a start does once.</summary>
	/// <remarks>
	/// The call does nothing while a reconcile is pending or running, because that reconcile repairs the library
	/// after it read it. During a <see cref="DeferReconcile"/> it asks for the reconcile that runs when the last
	/// deferral ends, so a change of the layout reaches the library even when the library raised no event meanwhile. A
	/// call that fails is logged and asks for a reconcile, which repairs the library on the next turn, so no exception
	/// reaches the host call that changed the layout.
	/// </remarks>
	public void ApplyLayout()
	{
		if (_isApplying || _isDisposed || _isPosted || _isPending)
			return;

		if (_deferrals > 0)
		{
			_isPending = true;
			return;
		}

		_isApplying = true;

		bool isFaulted = false;

		try
		{
			Map.Prune(_layout);

			DockingSnapshot wanted = DockingSnapshotBuilder.Build(_layout, Map);

			if (!wanted.Matches(_target.Capture()))
			{
				_target.Apply(wanted, Map);

				// The target bound the objects it made, so the snapshot of what the library shows names them.
				wanted = DockingSnapshotBuilder.Build(_layout, Map);
			}

			_synced = wanted;
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			_logger.LogError(exception, "Showing the layout in the docking library failed, so a reconcile is requested.");
			isFaulted = true;
		}
		finally
		{
			_isApplying = false;
		}

		if (isFaulted)
			RequestReconcile();
	}

	/// <summary>
	/// Asks for a reconcile that runs once on the dispatcher after the call that raised the library event has returned.
	/// </summary>
	/// <remarks>
	/// Requests that arrive before it runs share it, and a request during a <see cref="DeferReconcile"/> waits
	/// for the end of the last deferral. A request that arrives while the synchronizer applies a change is the library
	/// reporting that change, and is ignored.
	/// </remarks>
	public void RequestReconcile()
	{
		if (_isApplying || _isDisposed)
			return;

		if (_deferrals > 0)
		{
			_isPending = true;
			return;
		}

		if (_isPosted)
			return;

		_isPosted = true;

		_dispatcher.Post(RunPosted);
	}

	/// <summary>
	/// Defers every reconcile until the returned handle is disposed, such as while the user drags a window whose move
	/// loop pumps the dispatcher.
	/// </summary>
	/// <returns>
	/// A handle that ends the deferral; the reconcile that was requested meanwhile is requested again when the last
	/// deferral ends.
	/// </returns>
	public IDisposable DeferReconcile()
	{
		_deferrals++;
		return new DeferLease(this);
	}

	/// <summary>Stops following the layout.</summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;
		_layout.Changed -= HandleLayoutChanged;
	}

	private void HandleLayoutChanged(object? sender, EventArgs e) => ApplyLayout();

	private void ReconcileCore()
	{
		DockingSnapshot shown = _target.Capture();

		// A library that shows no pane anywhere has no layout applied yet, so its state says nothing about the layout. A main area with no pane
		// beside a window that has one is the library moving the only dock of the main area, which is a change to read.
		if (!ShowsPane(shown))
		{
			ShowLayout();
			return;
		}

		// A library that shows what it was last made to show has proposed nothing, so a difference is a change of the layout, which wins.
		if (_synced is null || !_synced.Matches(shown))
			_applier.Apply(shown, _synced);

		DockingSnapshot wanted = DockingSnapshotBuilder.Build(_layout, Map);

		if (!wanted.Matches(shown))
		{
			_target.Apply(wanted, Map);
			wanted = DockingSnapshotBuilder.Build(_layout, Map);
		}

		_synced = wanted;
	}

	private void ShowLayout()
	{
		Map.Prune(_layout);
		_target.Apply(DockingSnapshotBuilder.Build(_layout, Map), Map);
		_synced = DockingSnapshotBuilder.Build(_layout, Map);
	}

	private void ShowLayoutAfterFault(Exception fault)
	{
		_logger.LogError(fault, "A reconcile of the docking library failed, so the layout is shown over the library.");

		try
		{
			ShowLayout();
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			_logger.LogError(exception, "The layout could not be shown over the docking library.");
		}
	}

	private static bool ShowsPane(DockingSnapshot shown) => HasPane(shown.Main.Root) || shown.Floating.Any(static window => HasPane(window.Root));

	private static bool HasPane(DockingNodeSnapshot node) => node.Pane is not null || (node.Children?.Any(HasPane) ?? false);

	private void RunPosted()
	{
		_isPosted = false;

		if (_deferrals > 0)
		{
			_isPending = true;
			return;
		}

		_isPending = false;

		Reconcile();
	}

	private void Release()
	{
		_deferrals--;

		if (_deferrals == 0 && _isPending)
		{
			_isPending = false;
			RequestReconcile();
		}
	}

	private sealed class DeferLease(DockingSynchronizer owner) : IDisposable
	{
		private bool _isReleased;

		public void Dispose()
		{
			if (_isReleased)
				return;

			_isReleased = true;
			owner.Release();
		}
	}
}
