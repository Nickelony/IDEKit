using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.Commands;

/// <summary>
/// A catalog whose commands come and go while a host runs, such as the commands of scripts or plugins, and that says
/// so when they do.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// <see cref="Register"/> adds a batch of commands and returns the handle that removes exactly that batch,
/// so a contributor that disposes its handle leaves the commands of every other contributor in place.
/// </description>
/// </item>
/// <item>
/// <description>
/// The catalog applies the id and former-id rules of <see cref="CommandCatalog"/>, so a registration that would make
/// a command ambiguous throws and changes nothing.
/// </description>
/// </item>
/// <item>
/// <description>
/// Any thread can register, dispose a handle, or read <see cref="Descriptors"/> or a command.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="Descriptors"/> is a snapshot that never changes after a caller got it, and each change swaps
/// in a new one.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="CommandsChanged"/> is raised after the new list is visible, outside the lock, on the thread
/// that made the change. Two threads that change the catalog at once can raise their events in either order,
/// so a subscriber that needs the current state reads <see cref="Descriptors"/> rather than accumulating the ids.
/// </description>
/// </item>
/// <item>
/// <description>
/// A subscriber that throws changes nothing: the later subscribers still run, and the change still returns its handle.
/// The exception goes to the fault report of the constructor.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class MutableCommandCatalog : INotifyingCommandCatalog
{
	private readonly object _gate = new();
	private readonly Action<Exception>? _reportFault;

	private volatile CommandCatalogSnapshot _snapshot = new([], "descriptors");

	/// <param name="reportFault">
	/// Receives the exception of a <see cref="CommandsChanged"/> subscriber that threw,
	/// on the thread that made the change, or <see langword="null"/> to report it nowhere. An exception of the function
	/// itself is dropped.
	/// </param>
	public MutableCommandCatalog(Action<Exception>? reportFault = null) => _reportFault = reportFault;

	/// <inheritdoc/>
	public event EventHandler<CommandsChangedEventArgs>? CommandsChanged;

	/// <inheritdoc/>
	public IReadOnlyList<CommandDescriptor> Descriptors => _snapshot.Descriptors;

	/// <summary>Adds commands to the end of the catalog.</summary>
	/// <param name="descriptors">
	/// The commands to add, which the catalog copies. An empty list changes nothing and raises no event.
	/// </param>
	/// <param name="contributor">
	/// The id of the contributor that adds the commands,
	/// which <see cref="CommandsChangedEventArgs.Contributor"/> reports for this registration and its removal,
	/// or <see langword="null"/> for none. A contributor prefixes the ids of its commands with its own id,
	/// as the commands guide explains.
	/// </param>
	/// <returns>A handle whose disposal removes exactly these commands. Disposing it again does nothing.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="descriptors"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="descriptors"/> contains a <see langword="null"/> entry, a command whose id
	/// is the id of a command in the catalog or in the list, or a command whose former id is the id or a former id
	/// of another command; or <paramref name="contributor"/> is empty or whitespace-only.
	/// </exception>
	public IDisposable Register(IEnumerable<CommandDescriptor> descriptors, string? contributor = null)
	{
		ArgumentNullException.ThrowIfNull(descriptors);

		if (contributor is not null)
			ArgumentException.ThrowIfNullOrWhiteSpace(contributor);

		CommandDescriptor[] added = [.. descriptors];

		if (added.Length == 0)
			return new Subscription(this, [], contributor);

		lock (_gate)
		{
			// The snapshot validates the combined list, so a clash with the catalog or inside the batch throws before the catalog changes.
			_snapshot = new CommandCatalogSnapshot([.. _snapshot.Descriptors, .. added], nameof(descriptors));
		}

		RaiseCommandsChanged(added.Select(descriptor => descriptor.Id), removedIds: [], contributor);

		return new Subscription(this, added, contributor);
	}

	/// <inheritdoc/>
	public bool TryGetDescriptor(string id, [NotNullWhen(true)] out CommandDescriptor? descriptor)
	{
		ArgumentNullException.ThrowIfNull(id);
		return _snapshot.TryGetDescriptor(id, out descriptor);
	}

	private void Remove(CommandDescriptor[] removed, string? contributor)
	{
		lock (_gate)
			_snapshot = new CommandCatalogSnapshot([.. _snapshot.Descriptors.Where(descriptor => !removed.Contains(descriptor))], "descriptors");

		RaiseCommandsChanged(addedIds: [], removed.Select(descriptor => descriptor.Id), contributor);
	}

	private void RaiseCommandsChanged(IEnumerable<string> addedIds, IEnumerable<string> removedIds, string? contributor)
	{
		if (CommandsChanged is not { } subscribers)
			return;

		var args = new CommandsChangedEventArgs(addedIds: [.. addedIds], removedIds: [.. removedIds], replacedIds: [], contributor);

		foreach (Delegate subscriber in subscribers.GetInvocationList())
		{
			var handler = (EventHandler<CommandsChangedEventArgs>)subscriber;
			CallbackContainment.TryRun(() => handler(this, args), ReportFault);
		}
	}

	private void ReportFault(Exception exception)
	{
		if (_reportFault is not { } reportFault)
			return;

		try
		{
			reportFault(exception);
		}
		catch (Exception)
		{
			// A reporter that throws has nowhere left to report to, and a fault of a subscriber must not reach the thread that changed the catalog.
		}
	}

	private sealed class Subscription(MutableCommandCatalog catalog, CommandDescriptor[] descriptors, string? contributor) : IDisposable
	{
		private int _isDisposed;

		public void Dispose()
		{
			if (Interlocked.Exchange(ref _isDisposed, 1) == 0 && descriptors.Length > 0)
				catalog.Remove(descriptors, contributor);
		}
	}
}
