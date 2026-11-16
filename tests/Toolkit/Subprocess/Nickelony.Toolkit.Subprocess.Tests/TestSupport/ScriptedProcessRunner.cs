namespace Nickelony.Toolkit.Subprocess.Tests;

/// <summary>
/// An <see cref="IProcessRunner"/> that records each request and answers it with a script, so a test can stand
/// in for a process, including the files the process would write.
/// </summary>
internal sealed class ScriptedProcessRunner(Func<ProcessRunRequest, ProcessRunResult> script) : IProcessRunner
{
	/// <summary>The requests the runner received, in order.</summary>
	public List<ProcessRunRequest> Requests { get; } = [];

	public ProcessRunResult Run(ProcessRunRequest request, CancellationToken cancellationToken = default)
	{
		Requests.Add(request);
		return script(request);
	}

	public Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult(Run(request, cancellationToken));
}
