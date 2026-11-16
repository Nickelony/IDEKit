namespace Nickelony.Toolkit.Tasks.Tests;

/// <summary>
/// An <see cref="IProcessRunner"/> that records each request and answers it with a script, which can write lines
/// through the callbacks of the request as a process would.
/// </summary>
internal sealed class ScriptedProcessRunner(Func<ProcessRunRequest, CancellationToken, Task<ProcessRunResult>> script) : IProcessRunner
{
	/// <summary>The requests the runner received, in order.</summary>
	public List<ProcessRunRequest> Requests { get; } = [];

	/// <summary>
	/// Creates a runner whose script writes the lines to standard output and then exits with the code.
	/// </summary>
	public static ScriptedProcessRunner Printing(IEnumerable<string> lines, int exitCode = 0)
	{
		return new ScriptedProcessRunner(
			(request, _) =>
			{
				foreach (string line in lines)
					request.StandardOutputLineReceived?.Invoke(line);

				return Task.FromResult(new ProcessRunResult { Outcome = ProcessRunOutcome.Exited, ExitCode = exitCode });
			}
		);
	}

	public ProcessRunResult Run(ProcessRunRequest request, CancellationToken cancellationToken = default) =>
		RunAsync(request, cancellationToken).GetAwaiter().GetResult();

	public Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken = default)
	{
		Requests.Add(request);
		return script(request, cancellationToken);
	}
}
