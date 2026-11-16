using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>
/// A <see cref="GatedDocumentView"/> that belongs to a dispatcher of its own, as a view in a window on another UI
/// thread does.
/// </summary>
/// <remarks>
/// <see cref="GatedDocumentView.Touches"/> records the thread of each member the coordinator read or started, so a test
/// shows that the coordinator touched the view only on the thread of its dispatcher.
/// </remarks>
internal sealed class GatedWindowView(string viewId, IUiDispatcher dispatcher) : GatedDocumentView(viewId), IDocumentDispatcherView
{
	public IUiDispatcher Dispatcher { get; } = dispatcher;
}
