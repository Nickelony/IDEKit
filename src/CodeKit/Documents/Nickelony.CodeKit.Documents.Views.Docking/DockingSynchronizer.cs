using Nickelony.CodeKit.Documents.Views.Layout;
using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.CodeKit.Documents.Views.Docking;

/// <summary>
/// Keeps an editor layout and a docking library in step both ways, with the layout as the source of truth.
/// </summary>
/// <remarks>
/// <para>
/// A library changes its own arrangement first, during a drag or a command, so each edit
/// of the library is a proposal: <see cref="Reconcile"/> reads what the library shows, turns it into operations
/// of the layout, which applies its rules, and makes the library show the layout again when the layout differs,
/// such as a tab that merged or a pin border that held. A change of the layout reaches the library
/// through <see cref="Realize"/> on its own. The edits that the synchronizer makes are not read as new proposals,
/// and a library edit that arrives while a reconcile is pending or held waits for it, because that reconcile reads
/// the library first and repairs it afterward. A change of the layout that such a reconcile meets, such as a group
/// the layout moved meanwhile, stays as the layout has it.
/// </para>
/// <para>
/// A synchronizer belongs to the thread of its library and of its layout.
/// Call <see cref="Realize"/> once after the wiring so the library shows the layout, and dispose the synchronizer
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

	private int _holds;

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
	/// Receives a reconcile or a realize that failed, or <see langword="null"/> to log nothing.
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
	/// after it read it. During a <see cref="Hold"/> it asks for the reconcile that runs when the last hold ends,
	/// so a change of the layout reaches the library even when the library raised no event meanwhile. A call that fails
	/// is logged and asks for a reconcile, which repairs the library on the next turn, so no exception reaches the host
	/// call that changed the layout.
	/// </remarks>
	public void Realize()
	{
		if (_isApplying || _isDisposed || _isPosted || _isPending)
			return;

		if (_holds > 0)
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

			if (!wanted.Matches(_target.Describe()))
			{
				_target.Realize(wanted, Map);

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
	/// Requests that arrive before it runs share it, and a request during a <see cref="Hold"/> waits
	/// for the release of the last hold. A request that arrives while the synchronizer applies a change is the library
	/// reporting that change, and is ignored.
	/// </remarks>
	public void RequestReconcile()
	{
		if (_isApplying || _isDisposed)
			return;

		if (_holds > 0)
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
	/// Holds every reconcile until the returned handle is disposed, such as while a person drags a window whose move
	/// loop pumps the dispatcher.
	/// </summary>
	/// <returns>
	/// A handle that releases the hold; the reconcile that was requested meanwhile is requested again when the last
	/// hold is released.
	/// </returns>
	public IDisposable Hold()
	{
		_holds++;
		return new HoldLease(this);
	}

	/// <summary>Stops following the layout.</summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;
		_layout.Changed -= HandleLayoutChanged;
	}

	private void HandleLayoutChanged(object? sender, EventArgs e) => Realize();

	private void ReconcileCore()
	{
		DockingSnapshot shown = _target.Describe();

		// A library that shows no pane anywhere has not been realized yet, so its state says nothing about the layout. A main area with no pane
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
			_target.Realize(wanted, Map);
			wanted = DockingSnapshotBuilder.Build(_layout, Map);
		}

		_synced = wanted;
	}

	private void ShowLayout()
	{
		Map.Prune(_layout);
		_target.Realize(DockingSnapshotBuilder.Build(_layout, Map), Map);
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

		if (_holds > 0)
		{
			_isPending = true;
			return;
		}

		_isPending = false;

		Reconcile();
	}

	private void Release()
	{
		_holds--;

		if (_holds == 0 && _isPending)
		{
			_isPending = false;
			RequestReconcile();
		}
	}

	private sealed class HoldLease(DockingSynchronizer owner) : IDisposable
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
