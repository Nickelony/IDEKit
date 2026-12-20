namespace Nickelony.Toolkit.Commands.Tests;

/// <summary>
/// A document of text values with an undo step that is ambient in the async flow, as the group of
/// <c>Nickelony.Toolkit.Undo</c> is, so a test proves that the runs of a batch reach the step that the runner opened.
/// </summary>
/// <remarks>
/// A change made while a step is open joins it, and one made outside any step is kept as a step of its own.
/// <see cref="Log"/> holds <c>open {title}</c>, <c>keep {title}</c>, <c>revert {title}</c> and <c>dispose {title}</c>.
/// </remarks>
internal sealed class RecordingBatchDocument
{
	private readonly object _sync = new();
	private readonly AsyncLocal<Step?> _ambient = new();
	private readonly List<string> _values = [];
	private readonly List<string> _log = [];
	private readonly List<string> _keptSteps = [];

	/// <summary>Whether the factory returns <see langword="null"/>, as a host does that cannot open a step.</summary>
	public bool OpensNothing { get; set; }

	/// <summary>The exception the factory throws, or <see langword="null"/> to open a step.</summary>
	public Exception? FailureOnOpen { get; set; }

	/// <summary>The exception a revert throws, or <see langword="null"/> to undo the changes.</summary>
	public Exception? FailureOnRevert { get; set; }

	/// <summary>The thread that opened the last step.</summary>
	public int OpenedOnThread { get; private set; }

	/// <summary>The thread that reverted the last step, or 0.</summary>
	public int RevertedOnThread { get; private set; }

	/// <summary>The thread that disposed the last step, or 0.</summary>
	public int DisposedOnThread { get; private set; }

	public IReadOnlyList<string> Values
	{
		get
		{
			lock (_sync)
				return [.. _values];
		}
	}

	public IReadOnlyList<string> Log
	{
		get
		{
			lock (_sync)
				return [.. _log];
		}
	}

	/// <summary>The steps the user could undo, by title, oldest first.</summary>
	public IReadOnlyList<string> KeptSteps
	{
		get
		{
			lock (_sync)
				return [.. _keptSteps];
		}
	}

	/// <summary>The function to give <see cref="CommandRunnerOptions.BeginBatchUndo"/>.</summary>
	public Func<string, ICommandUndoHandle?> Factory => Open;

	/// <summary>
	/// Creates <c>doc.add</c>, an action that adds its value and answers the count, waiting a turn first when asked.
	/// </summary>
	public CommandDescriptor CreateAdd() =>
		CommandDescriptor
			.Create<AddArguments, int>(
				"doc.add",
				CommandKind.Action,

				async (arguments, _, cancellationToken) =>
				{
					if (arguments.Yield)
						await Task.Yield();

					cancellationToken.ThrowIfCancellationRequested();

					return Add(arguments.Value);
				}
			)
			.WithTitle("Add value");

	/// <summary>Creates <c>doc.count</c>, a query that answers the number of values.</summary>
	public CommandDescriptor CreateCount() =>
		CommandDescriptor.Create<int>("doc.count", CommandKind.Query, (_, _) => Task.FromResult(Values.Count)).WithTitle("Count values");

	/// <summary>Adds a value and records its inverse in the open step, or keeps it as a step of its own.</summary>
	public int Add(string value)
	{
		Step? step = _ambient.Value;

		lock (_sync)
		{
			_values.Add(value);

			if (step is { IsOpen: true })
				step.Inverses.Add(() => _values.RemoveAt(_values.LastIndexOf(value)));
			else
				_keptSteps.Add(value);

			return _values.Count;
		}
	}

	private Step? Open(string title)
	{
		if (FailureOnOpen is { } failure)
			throw failure;

		if (OpensNothing)
			return null;

		var step = new Step(this, title);

		_ambient.Value = step;
		OpenedOnThread = Environment.CurrentManagedThreadId;
		Note($"open {title}");

		return step;
	}

	private void Note(string entry)
	{
		lock (_sync)
			_log.Add(entry);
	}

	public sealed record AddArguments([property: System.ComponentModel.Description("The value to add.")] string Value, bool Yield = false);

	private sealed class Step(RecordingBatchDocument owner, string title) : ICommandUndoHandle
	{
		public List<Action> Inverses { get; } = [];

		public bool IsOpen { get; private set; } = true;

		public ValueTask RevertAsync(CancellationToken cancellationToken)
		{
			owner.RevertedOnThread = Environment.CurrentManagedThreadId;
			owner.Note($"revert {title}");

			IsOpen = false;

			if (owner.FailureOnRevert is { } failure)
				throw failure;

			lock (owner._sync)
			{
				for (int index = Inverses.Count - 1; index >= 0; index--)
					Inverses[index]();
			}

			return ValueTask.CompletedTask;
		}

		public void Dispose()
		{
			owner.DisposedOnThread = Environment.CurrentManagedThreadId;
			owner.Note($"dispose {title}");

			if (!IsOpen)
				return;

			IsOpen = false;

			lock (owner._sync)
				owner._keptSteps.Add(title);

			owner.Note($"keep {title}");
		}
	}
}
