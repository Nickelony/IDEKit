using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.CodeKit.Documents.Views;

/// <summary>
/// Represents a document view whose members run on a dispatcher of its own, such as a view in a window on another UI
/// thread than the coordinator's.
/// </summary>
/// <remarks>
/// <para>
/// The coordinator starts every call to the view, and reads its <see cref="IDocumentView.DocumentKey"/>,
/// <see cref="IDocumentView.HasPendingEdits"/> and <see cref="IDocumentView.HasConflict"/>,
/// on <see cref="Dispatcher"/> when that dispatcher does not own the thread that runs the coordinator's own step,
/// and treats the call as one that completes later. A view that implements only <see cref="IDocumentView"/>,
/// or whose dispatcher owns the thread of the coordinator's step, is called there directly.
/// </para>
/// <para>
/// <see cref="IDocumentView.ViewId"/>, <see cref="Dispatcher"/> and the accessors
/// of <see cref="IDocumentView.ApplyRequested"/>
/// are read and called on any thread, so they must not depend on the thread. The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsLifecycleGuide.md#views-on-their-own-dispatcher">document views lifecycle guide</see>
/// states what stays closed across dispatchers.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members, so a view that the host wrote keeps compiling.
/// </para>
/// </remarks>
public interface IDocumentDispatcherView : IDocumentView
{
	/// <summary>
	/// The dispatcher of the thread that owns the view, which must not change while the view is registered.
	/// </summary>
	IUiDispatcher Dispatcher { get; }
}
