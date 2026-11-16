using Nickelony.Toolkit.Subprocess;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Answers each tool run from a script and records the runs, so the Linux code runs on every platform
/// without the tools.
/// </summary>
internal sealed class ScriptedProcessRunner : IProcessRunner
{
	private readonly List<string> _commandLines = [];
	private readonly Dictionary<string, ProcessRunResult> _answers = new(StringComparer.Ordinal);

	/// <summary>The runs so far, each as the tool name and its arguments joined by a space.</summary>
	internal IReadOnlyList<string> CommandLines => _commandLines;

	/// <summary>Scripts the answer to one command line; every other run reports a missing tool.</summary>
	internal void Answer(string commandLine, int exitCode, string standardOutput = "")
	{
		_answers[commandLine] = new ProcessRunResult
		{
			Outcome = ProcessRunOutcome.Exited,
			ExitCode = exitCode,
			StandardOutput = standardOutput,
		};
	}

	/// <summary>Scripts a tool that is installed and succeeds with no output, for one command line.</summary>
	internal void Succeed(string commandLine) => Answer(commandLine, 0);

	public ProcessRunResult Run(ProcessRunRequest request, CancellationToken cancellationToken = default)
	{
		string commandLine = string.Join(' ', [request.FileName, .. request.ArgumentList]);

		_commandLines.Add(commandLine);

		return _answers.TryGetValue(commandLine, out ProcessRunResult? answer)
			? answer
			: new ProcessRunResult
			{
				Outcome = ProcessRunOutcome.NoProcessHandle,
				Exception = new FileNotFoundException("The tool is not installed."),
			};
	}

	public Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult(Run(request, cancellationToken));
}
