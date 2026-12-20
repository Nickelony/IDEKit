namespace Nickelony.Toolkit.Commands.Mcp.Tests;

/// <summary>
/// A document of text values whose batch step records what each run added, so a test sees what a batch kept and what
/// it took back.
/// </summary>
internal sealed class RecordingMcpBatchDocument
{
	private readonly object _sync = new();
	private readonly List<string> _values = [];
	private readonly List<string> _keptSteps = [];
	// The values that the open step holds, which the runner owns through its handle.
	private List<string>? _openAdded;

	public sealed record AddArguments([property: System.ComponentModel.Description("The value to add.")] string Value);

	public sealed record Count(int Values);

	/// <summary>
	/// The reason with which the revert of a step refuses, after it kept the step, or <see langword="null"/> to take
	/// the step back.
	/// </summary>
	public string? RevertRefusal { get; init; }

	/// <summary>
	/// The number of the oldest values of a step that its revert leaves in the document and reports as incomplete, as
	/// when a failed undo dropped them from the history; 0 takes the whole step back.
	/// </summary>
	public int DroppedOnRevert { get; init; }

	/// <summary>The exception that the opening of a step throws, or <see langword="null"/>.</summary>
	public Exception? FailureOnOpen { get; init; }

	/// <summary>The values of the document, in the order they were added.</summary>
	public IReadOnlyList<string> Values
	{
		get
		{
			lock (_sync)
				return [.. _values];
		}
	}

	/// <summary>The titles of the steps that a batch kept.</summary>
	public IReadOnlyList<string> KeptSteps
	{
		get
		{
			lock (_sync)
				return [.. _keptSteps];
		}
	}

	/// <summary>
	/// The options of a runner that runs batches in this document; the group of a run joins the step of the batch, so it
	/// records nothing of its own.
	/// </summary>
	public CommandRunnerOptions Options() => new() { BeginBatchUndo = Begin, BeginUndoGroup = _ => new RunGroup() };

	public IReadOnlyList<CommandDescriptor> Commands()
	{
		CommandDescriptor add = CommandDescriptor
			.Create<AddArguments, Count>(
				"doc.add",
				CommandKind.Action,

				(arguments, _, _) =>
				{
					lock (_sync)
					{
						_values.Add(arguments.Value);
						_openAdded?.Add(arguments.Value);

						return Task.FromResult(new Count(_values.Count));
					}
				}
			)
			.WithTitle("Add value")
			.WithDescription("Adds a value to the document.");

		return
		[
			add,
			CommandDescriptor.Preset("doc.addA", add, new AddArguments("a")).WithTitle("Add a"),

			CommandDescriptor
				.Create<Count>(
					"doc.count",
					CommandKind.Query,

					(_, _) =>
					{
						lock (_sync)
							return Task.FromResult(new Count(_values.Count));
					}
				)
				.WithTitle("Count values"),

			CommandDescriptor.CreateWithoutResult(
				"doc.locked",
				CommandKind.Action,
				(_, _) => throw new CommandUnavailableException("The document is locked.")
			),

			CommandDescriptor.CreateWithoutResult("doc.ask", CommandKind.Interactive, (_, _) => Task.CompletedTask),
		];
	}

	private Step Begin(string title)
	{
		if (FailureOnOpen is { } failure)
			throw failure;

		var step = new Step(this, title);

		lock (_sync)
			_openAdded = step.Added;

		return step;
	}

	private sealed class RunGroup : IDisposable
	{
		public void Dispose()
		{
		}
	}

	private sealed class Step(RecordingMcpBatchDocument document, string title) : ICommandUndoHandle
	{
		private bool _ended;

		public List<string> Added { get; } = [];

		public ValueTask RevertAsync(CancellationToken cancellationToken)
		{
			if (document.RevertRefusal is { } reason)
			{
				Dispose();
				throw new CommandUndoRefusedException(reason);
			}

			int dropped = Math.Min(document.DroppedOnRevert, Added.Count);

			lock (document._sync)
			{
				for (int index = Added.Count - 1; index >= dropped; index--)
					document._values.RemoveAt(document._values.LastIndexOf(Added[index]));

				End();
			}

			if (dropped == 0)
				return ValueTask.CompletedTask;

			throw new CommandUndoIncompleteException(
				dropped < Added.Count
					? $"Part of \"{title}\" could not be taken back, because a history was cleared. The rest was taken back."
					: $"\"{title}\" could not be taken back, because a history was cleared."
			);
		}

		public void Dispose()
		{
			lock (document._sync)
			{
				if (_ended)
					return;

				document._keptSteps.Add(title);
				End();
			}
		}

		private void End()
		{
			_ended = true;
			document._openAdded = null;
		}
	}
}
