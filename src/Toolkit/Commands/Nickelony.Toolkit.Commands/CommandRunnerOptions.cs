namespace Nickelony.Toolkit.Commands;

/// <summary>Configures how a <see cref="CommandRunner"/> reaches the host: the thread that runs handlers and the undo step of a run.</summary>
public sealed record CommandRunnerOptions
{
	/// <summary>The dispatcher of the thread that runs handlers, or <see langword="null"/> to run them on the calling thread.</summary>
	/// <remarks>
	/// With a dispatcher, a handler starts on the dispatcher thread whichever thread calls the runner, so a bridge may call from any thread. The
	/// handler continues wherever its own awaits resume, and the answer is serialized on the dispatcher thread. The arguments are bound on the
	/// calling thread. A dispatcher that refuses the work, as one does while it shuts down, ends the run as
	/// <see cref="CommandRunOutcome.Unavailable"/>.
	/// </remarks>
	public IUiDispatcher? Dispatcher { get; init; }

	/// <summary>Opens the undo step of a run, or <see langword="null"/> when the host keeps no undo history.</summary>
	/// <remarks>
	/// <para>
	/// The runner calls it with the descriptor the request named, which for a preset is the preset, before it starts the handler of an
	/// <see cref="CommandKind.Action"/> or <see cref="CommandKind.Interactive"/> command. It never calls it for a <see cref="CommandKind.Query"/>,
	/// or for a run that ends before its handler starts. A function that returns <see langword="null"/> opts that command out. A function that
	/// throws fails the run, and the handler does not start.
	/// </para>
	/// <para>
	/// The runner disposes the returned scope once, after the handler ends, whatever the outcome: changes made before a failure or a cancellation
	/// belong to the step, so the user can undo them. With a dispatcher, the function and the disposal both run on its thread. A scope
	/// that throws from <see cref="IDisposable.Dispose"/> turns the run into <see cref="CommandRunOutcome.Failed"/>, because the step cannot be trusted.
	/// </para>
	/// <para>
	/// The runner holds no queue, so overlapping runs open overlapping scopes, and without a dispatcher the function may be called from several
	/// threads at once.
	/// </para>
	/// </remarks>
	public Func<CommandDescriptor, IDisposable?>? UndoScopeFactory { get; init; }

	/// <summary>The options with every member at its default: no dispatcher and no undo history.</summary>
	public static CommandRunnerOptions Default { get; } = new();
}
