using Nickelony.Toolkit.Subprocess;

namespace Nickelony.CodeKit.Editor.Tasks.Tests;

/// <summary>
/// An <see cref="IProcessRunner"/> that answers a run with the lines that the next script prints, as a tool
/// that finished would.
/// </summary>
internal sealed class ScriptedProcessRunner : IProcessRunner
{
	private readonly Queue<string[]> _outputs = new();

	/// <summary>Queues the lines that the next run prints.</summary>
	public void Print(params string[] lines) => _outputs.Enqueue(lines);

	public ProcessRunResult Run(ProcessRunRequest request, CancellationToken cancellationToken = default) =>
		RunAsync(request, cancellationToken).GetAwaiter().GetResult();

	public Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken = default)
	{
		foreach (string line in _outputs.Dequeue())
			request.StandardOutputLineReceived?.Invoke(line);

		return Task.FromResult(new ProcessRunResult { Outcome = ProcessRunOutcome.Exited, ExitCode = 1 });
	}
}
