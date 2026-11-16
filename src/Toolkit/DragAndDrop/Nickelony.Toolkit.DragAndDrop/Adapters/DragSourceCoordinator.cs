using System.Globalization;

namespace Nickelony.Toolkit.DragAndDrop.Adapters;

/// <summary>
/// Turns the items a control found into the session of a drag out, and reports the end of the drag of the system
/// to the source policy.
/// </summary>
/// <remarks>
/// <para>
/// The coordinator holds no static state: the drag in progress lives in the <see cref="DragHub"/> it was given,
/// so sources that share a hub exchange items across windows and item types, and sources with their own hub stay apart.
/// It owns the role of a source and nothing of the role of a target, so a control that only drags needs
/// no <see cref="DropTargetCoordinator"/>.
/// </para>
/// <para>
/// The members belong to the UI thread.
/// </para>
/// </remarks>
public sealed class DragSourceCoordinator
{
	private readonly IDragSourcePolicy? _policy;
	private readonly Action<Exception>? _reportFault;
	private readonly DragOptions _options;

	private DragSession? _session;

	/// <summary>Creates a coordinator for a source.</summary>
	/// <param name="hub">The hub that holds the drag in progress; controls that exchange items share one.</param>
	/// <param name="policy">
	/// What the source lets the user drag out, or <see langword="null"/> for a source that cannot be dragged from.
	/// </param>
	/// <param name="reportFault">
	/// Receives each failure the coordinator contained, such as a policy that threw. It runs on the thread
	/// of the failure and must not throw. A <see langword="null"/> value drops the failures.
	/// </param>
	/// <param name="options">
	/// The label of a drag of several items, or <see langword="null"/> to use the defaults.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="hub"/> is <see langword="null"/>.</exception>
	public DragSourceCoordinator(DragHub hub, IDragSourcePolicy? policy = null, Action<Exception>? reportFault = null, DragOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(hub);

		Hub = hub;

		_policy = policy;
		_reportFault = reportFault;
		_options = options ?? DragOptions.Default;
	}

	/// <summary>The hub that holds the drag in progress.</summary>
	public DragHub Hub { get; }

	/// <summary>
	/// The id of this source, which its sessions carry and a target compares to tell a drop on the source itself.
	/// </summary>
	public Guid SourceId { get; } = Guid.NewGuid();

	/// <summary>Creates the session of a drag out and offers it to the hub.</summary>
	/// <param name="source">The element that starts the drag, as an object.</param>
	/// <param name="items">The items the control found, in visual order.</param>
	/// <param name="itemType">The type of the items.</param>
	/// <param name="firstItemLabel">
	/// The label of the first item, which the preview shows when the policy supplies none and one item is dragged.
	/// </param>
	/// <param name="keys">The keys of the items, or <see langword="null"/> when the items are their own keys.</param>
	/// <param name="origin">The collection the items were dragged out of, or <see langword="null"/>.</param>
	/// <param name="originIndexes">
	/// The index of each of <paramref name="items"/> in <paramref name="origin"/>,
	/// or <see langword="null"/> when they are not known. The session keeps them only when the policy drags the items
	/// as found.
	/// </param>
	/// <returns>
	/// What to start the drag of the system with, or <see langword="null"/> when the source has no policy,
	/// no item can be dragged, or the hub holds a drag.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="source"/>, <paramref name="items"/>,
	/// <paramref name="itemType"/> or <paramref name="firstItemLabel"/> is <see langword="null"/>.
	/// </exception>
	public SystemDragRequest? StartDrag(
		object source,
		IReadOnlyList<object> items,
		Type itemType,
		string firstItemLabel,
		IReadOnlyList<object>? keys = null,
		object? origin = null,
		IReadOnlyList<int>? originIndexes = null
	)
	{
		ArgumentNullException.ThrowIfNull(source);
		ArgumentNullException.ThrowIfNull(items);
		ArgumentNullException.ThrowIfNull(itemType);
		ArgumentNullException.ThrowIfNull(firstItemLabel);

		if (_policy is null)
			return null;

		IReadOnlyList<object> dragged = _policy.GetItems(new DragSourceRequest(source, items));

		if (dragged.Count == 0)
			return null;

		TransferEffects allowed = _policy.GetAllowedEffects(dragged);

		if (allowed == TransferEffects.None)
			return null;

		string label =
			_policy.GetDragLabel(dragged)
			?? (dragged.Count == 1 ? firstItemLabel : string.Format(CultureInfo.CurrentCulture, _options.ItemCountFormat, dragged.Count));

		IReadOnlyList<string> files = _policy.GetFilePaths(dragged);

		DragSession session = new(
			SourceId,
			sourceKind: _policy.SourceKind,
			itemType,
			items: [.. dragged],
			keys: keys is not null && ReferenceEquals(dragged, items) ? [.. keys] : [.. dragged],
			allowedEffects: allowed,
			label,
			filePaths: files,
			origin,
			completed: HandleSessionCompleted,
			sourceIndexes: originIndexes is not null && ReferenceEquals(dragged, items) ? [.. originIndexes] : null
		);

		if (!Hub.TryBegin(session))
			return null;

		_session = session;

		return new SystemDragRequest(
			session,
			DescriptorText: DragHub.DescribeSession(session).ToText(),
			FilePaths: files,
			AllowedEffects: allowed,
			label
		);
	}

	/// <summary>Reports that the drag of the operating system ended.</summary>
	/// <param name="effect">The effect the system reported.</param>
	public void HandleDragFinished(TransferEffects effect)
	{
		if (_session is not { } session)
			return;

		_session = null;

		// A target of this process that took the drop completes the session itself, once its work is done; otherwise the drop went to another application.
		if (!session.IsHandled)
			session.Complete(effect == TransferEffects.None ? TransferResult.Canceled() : TransferResult.Reported(effect));

		Hub.Release(session);
		EndWhenCompleted(session);
	}

	// The hub drops the session once the work behind the drop is done, which can be long after the drag of the system ended.
	private void EndWhenCompleted(DragSession session)
	{
		if (session.Completion.IsCompleted)
		{
			Hub.End(session);
		}
		else
		{
			_ = session.Completion.ContinueWith(
				continuationAction: _ => Hub.End(session),
				cancellationToken: CancellationToken.None,
				continuationOptions: TaskContinuationOptions.ExecuteSynchronously,
				scheduler: TaskScheduler.Default
			);
		}
	}

	private void HandleSessionCompleted(DragSession session, TransferResult result)
	{
		try
		{
			_policy?.HandleDragCompleted(session, result);
		}
		catch (Exception exception)
		{
			FaultContainment.Report(_reportFault, exception);
		}
	}
}
