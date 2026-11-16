namespace Nickelony.Toolkit.Commands.Tests;

/// <summary>
/// An undo history that records each scope the runner opens and closes, with the thread and the position in the shared
/// event log.
/// </summary>
/// <remarks>
/// <see cref="Log"/> holds one entry per event, such as <c>open rooms.rotate</c> and <c>close rooms.rotate</c>,
/// and a test appends its own entries with <see cref="Note"/> to prove the order between the scope and the handler.
/// </remarks>
internal sealed class RecordingUndoHistory
{
	private readonly object _sync = new();
	private readonly List<string> _log = [];
	private readonly List<Scope> _scopes = [];

	/// <summary>Whether the factory returns <see langword="null"/>, as a host does that opts a command out.</summary>
	public bool OptsOut { get; set; }

	/// <summary>
	/// The exception the factory throws instead of opening a scope, or <see langword="null"/> to open one.
	/// </summary>
	public Exception? FailureOnOpen { get; set; }

	/// <summary>
	/// The exception a scope throws when it is disposed, or <see langword="null"/> for a quiet disposal.
	/// </summary>
	public Exception? FailureOnClose { get; set; }

	public IReadOnlyList<string> Log
	{
		get
		{
			lock (_sync)
				return [.. _log];
		}
	}

	public IReadOnlyList<Scope> Scopes
	{
		get
		{
			lock (_sync)
				return [.. _scopes];
		}
	}

	/// <summary>The function to give <see cref="CommandRunnerOptions.UndoGroupFactory"/>.</summary>
	public Func<CommandDescriptor, IDisposable?> Factory => Open;

	public void Note(string entry)
	{
		lock (_sync)
			_log.Add(entry);
	}

	private IDisposable? Open(CommandDescriptor descriptor)
	{
		if (FailureOnOpen is not null)
			throw FailureOnOpen;

		if (OptsOut)
			return null;

		var scope = new Scope(this, descriptor.Id, Environment.CurrentManagedThreadId);

		lock (_sync)
		{
			_scopes.Add(scope);
			_log.Add($"open {descriptor.Id}");
		}

		return scope;
	}

	public sealed class Scope(RecordingUndoHistory owner, string commandId, int openedOnThread) : IDisposable
	{
		private int _disposals;

		public string CommandId => commandId;

		public int OpenedOnThread => openedOnThread;

		public int ClosedOnThread { get; private set; }

		public int Disposals => Volatile.Read(ref _disposals);

		public void Dispose()
		{
			ClosedOnThread = Environment.CurrentManagedThreadId;

			Interlocked.Increment(ref _disposals);
			owner.Note($"close {commandId}");

			if (owner.FailureOnClose is { } failure)
				throw failure;
		}
	}
}
