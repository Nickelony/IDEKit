using Dock.Model.Avalonia;
using Dock.Model.Controls;
using Dock.Model.Core;

namespace Nickelony.Toolkit.Docking.Dock.Avalonia;

/// <summary>
/// The factory of the dock, which defers the reconcile of the editor layout while the library executes one drop
/// and requests it when the drop is done.
/// </summary>
/// <remarks>
/// A drop on a pane edge is made of several calls of the library: it moves the document into a new dock and then splits
/// the target with that dock. The events of the first call arrive while the document stands in a dock that is part
/// of no layout yet, so a reconcile there would put the document back and undo the drop. The library reports the whole
/// execution of a drop through <see cref="IDockOperationObserver"/>.
/// </remarks>
internal sealed class EditorDockFactory : Factory, IDockOperationObserver, IDockDropPolicy, IDockWindowClosePolicy
{
	/// <summary>The windows whose owner is closing, which close with it and close no tab.</summary>
	internal HashSet<IDockWindow> OwnerClosing { get; } = [];

	/// <summary>Defers the reconcile until the returned handle is disposed; set once the synchronizer exists.</summary>
	internal Func<IDisposable>? DeferReconcile { get; set; }

	/// <summary>Asks for a reconcile once the library finished a drop; set once the synchronizer exists.</summary>
	internal Action? RequestReconcile { get; set; }

	// Keeps the layout when a window closes because its owner does, so the tabs of the window stay open and the layout saves as it was.
	bool IDockWindowClosePolicy.PreserveLayoutOnHostClose(IDockWindow window) => OwnerClosing.Contains(window);

	// Lets a document drop only on a document dock or a document, which is the editor area, and a panel only reorders inside its own tool dock. The
	// library models a tool as a document too, so the tool is tested first, and a panel that moved would leave the side that the host gave it.
	bool IDockDropPolicy.CanDrop(IDockable source, IDockable target, DockOperation operation)
	{
		if (source is ITool)
		{
			return operation == DockOperation.Fill
				&& source.Owner is { } owner
				&& (ReferenceEquals(target, owner) || ReferenceEquals(target.Owner, owner));
		}

		// The targets at the edges of the whole layout and the tool docks are the library's, and a document dropped there would leave the editor area,
		// which the layout owns.
		return source is not IDocument || target is IDocumentDock || target is IDocument and not ITool;
	}

	IDockOperationScope? IDockOperationObserver.BeginDockOperation(IDockable source, IDockable target, DockOperation operation) =>
		new OperationScope(DeferReconcile?.Invoke(), RequestReconcile);

	private sealed class OperationScope(IDisposable? deferral, Action? requestReconcile) : IDockOperationScope
	{
		private bool _isDisposed;

		void IDockOperationScope.Complete() => requestReconcile?.Invoke();

		void IDisposable.Dispose()
		{
			if (_isDisposed)
				return;

			_isDisposed = true;

			deferral?.Dispose();

			requestReconcile?.Invoke();
		}
	}
}
