using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.Toolkit.Settings;

/// <summary>Optional behavior of a <see cref="JsonDocumentStore{T}"/>.</summary>
public sealed record JsonDocumentStoreOptions
{
	/// <summary>Gets the options with no dispatcher.</summary>
	public static JsonDocumentStoreOptions Default { get; } = new();

	/// <summary>
	/// The dispatcher that raises <see cref="JsonDocumentStore{T}.Changed"/>, or <see langword="null"/> to raise it on the thread that reloads.
	/// </summary>
	/// <remarks>
	/// A host that reloads from a file watcher passes the dispatcher of its UI, so a handler touches the UI on its own thread.
	/// The store posts the event, so a handler that throws reaches the unhandled-exception path of the dispatcher.
	/// </remarks>
	public IUiDispatcher? Dispatcher { get; init; }
}
