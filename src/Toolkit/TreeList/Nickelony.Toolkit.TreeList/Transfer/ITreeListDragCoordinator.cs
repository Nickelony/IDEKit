namespace Nickelony.Toolkit.TreeList;

/// <summary>The part of a drag coordinator that an adapter drives, with no item or key type.</summary>
/// <remarks>
/// <para>
/// The adapter
/// owns the pointer, the threshold and the system calls. The coordinator owns the meaning: which rows may drag,
/// where a drop lands, which effect it has and what the tree does next. For a drag out, the adapter reports
/// the press with <see cref="HandlePress"/>, asks <see cref="StartDrag"/> once the pointer passes the threshold,
/// starts the drag of the system with the request it got, and reports the end with <see cref="HandleDragFinished"/>.
/// For a drag in, it reads the payload with the hub, hands every pointer position to <see cref="HandleDragOver"/>,
/// and returns the single effect it got to the system.
/// </para>
/// <para>
/// Every member belongs to the UI thread. The host owns the coordinator and disposes it after the view of the tree
/// stops using it; <see cref="HandleDragOver"/> and <see cref="HandleDrop"/> throw
/// <see cref="ObjectDisposedException"/> once it was disposed, so a view that outlives it fails where the host can find the mistake.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members, so an implementation keeps compiling.
/// </para>
/// </remarks>
public interface ITreeListDragCoordinator
{
	/// <summary>Raised after <see cref="State"/> changed.</summary>
	event EventHandler? StateChanged;

	/// <summary>The hub that holds the drag in progress.</summary>
	DragHub Hub { get; }

	/// <summary>What the pointer is doing over the tree during a drag in.</summary>
	DropState State { get; }

	/// <summary>Reports the press of the primary pointer button on a row.</summary>
	/// <param name="rowIndex">The index of the row.</param>
	/// <param name="modifiers">The modifier keys held down.</param>
	void HandlePress(int rowIndex, InputModifiers modifiers);

	/// <summary>Reports the release of the button after a press that started no drag.</summary>
	/// <param name="rowIndex">The index of the row under the pointer.</param>
	/// <param name="modifiers">The modifier keys held down.</param>
	void HandleRelease(int rowIndex, InputModifiers modifiers);

	/// <summary>Creates the session of a drag out of the selected rows.</summary>
	/// <returns>
	/// What to start the drag of the system with, or <see langword="null"/> when nothing can be dragged.
	/// </returns>
	SystemDragRequest? StartDrag();

	/// <summary>Reports that the drag of the operating system ended.</summary>
	/// <param name="effect">The effect the system reported.</param>
	void HandleDragFinished(TransferEffects effect);

	/// <summary>
	/// Reports the pointer over the tree during a drag in, and returns the effect that a drop would have.
	/// </summary>
	/// <param name="payload">What the drag carries.</param>
	/// <param name="hit">Where the pointer is over the list.</param>
	/// <param name="modifiers">The modifier keys held down.</param>
	/// <param name="allowedEffects">The effects the operating system allows.</param>
	/// <param name="pointerY">The vertical position of the pointer in the viewport.</param>
	/// <param name="viewportHeight">The height of the viewport.</param>
	/// <returns>
	/// The single effect to hand back to the system; <see cref="TransferEffects.None"/> when a drop would be refused.
	/// </returns>
	/// <exception cref="ObjectDisposedException">The coordinator was disposed.</exception>
	TransferEffects HandleDragOver(
		DragPayload payload,
		DropHit hit,
		InputModifiers modifiers,
		TransferEffects allowedEffects,
		double pointerY,
		double viewportHeight
	);

	/// <summary>Reports that the hover of a drag over the tree ended.</summary>
	/// <remarks>
	/// <para>
	/// The view calls it when the pointer left the tree and no over of the tree followed at once, so a leave between two
	/// children of the tree never reaches it, and a real leave reaches it a dispatcher turn later than the system's leave.
	/// It is also called when a drag that the view started ends, when the view is disposed, and once more after a drop on the
	/// tree.
	/// </para>
	/// <para>
	/// An implementation is idempotent: a call with no hover to end changes nothing.
	/// </para>
	/// </remarks>
	void HandleDragLeave();

	/// <summary>Reports a drop on the tree.</summary>
	/// <param name="payload">What the drag carries.</param>
	/// <param name="hit">Where the pointer is over the list.</param>
	/// <param name="modifiers">The modifier keys held down.</param>
	/// <param name="allowedEffects">The effects the operating system allows.</param>
	/// <param name="pointerY">
	/// The vertical position of the pointer in the viewport, which the request of the policy carries.
	/// </param>
	/// <exception cref="ObjectDisposedException">The coordinator was disposed.</exception>
	DropResult HandleDrop(DragPayload payload, DropHit hit, InputModifiers modifiers, TransferEffects allowedEffects, double pointerY = 0.0);

	/// <summary>
	/// Advances the timers of a drag in; the adapter calls it from the frame timer that also scrolls the list.
	/// </summary>
	void Tick();
}
