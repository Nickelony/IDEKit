using Nickelony.Toolkit.Subprocess;

namespace Nickelony.Toolkit.FileAssociation.Tests;

/// <summary>
/// Answers each tool run from a script and records the runs, so the Linux platform runs without the tools.
/// </summary>
internal sealed class ScriptedProcessRunner : IProcessRunner
{
	private readonly List<string> _commandLines = [];

	private readonly Dictionary<string, ProcessRunResult> _answers = new(StringComparer.Ordinal);
	private readonly Dictionary<string, ProcessRunResult> _prefixAnswers = new(StringComparer.Ordinal);

	/// <summary>The runs so far, each as the tool name and its arguments joined by a space.</summary>
	internal IReadOnlyList<string> CommandLines => _commandLines;

	/// <summary>Scripts the answer to one command line; every other run exits with code 0 and no output.</summary>
	internal void Answer(string commandLine, int exitCode, string standardOutput = "")
	{
		_answers[commandLine] = new ProcessRunResult
		{
			Outcome = ProcessRunOutcome.Exited,
			ExitCode = exitCode,
			StandardOutput = standardOutput,
		};
	}

	/// <summary>Scripts a tool that is not installed.</summary>
	internal void Missing(string commandLine)
	{
		_answers[commandLine] = new ProcessRunResult
		{
			Outcome = ProcessRunOutcome.NoProcessHandle,
			Exception = new FileNotFoundException("The tool is not installed."),
		};
	}

	/// <summary>
	/// Scripts the answer to every command line that starts with a prefix, for a run whose last argument
	/// is a random path.
	/// </summary>
	internal void AnswerAny(string prefix, int exitCode, string standardOutput = "")
	{
		_prefixAnswers[prefix] = new ProcessRunResult
		{
			Outcome = ProcessRunOutcome.Exited,
			ExitCode = exitCode,
			StandardOutput = standardOutput,
		};
	}

	/// <summary>Scripts a tool that is not installed, for every command line that starts with a prefix.</summary>
	internal void MissingAny(string prefix)
	{
		_prefixAnswers[prefix] = new ProcessRunResult
		{
			Outcome = ProcessRunOutcome.NoProcessHandle,
			Exception = new FileNotFoundException("The tool is not installed."),
		};
	}

	public ProcessRunResult Run(ProcessRunRequest request, CancellationToken cancellationToken = default)
	{
		string commandLine = string.Join(' ', [request.FileName, .. request.ArgumentList]);

		_commandLines.Add(commandLine);

		if (_answers.TryGetValue(commandLine, out ProcessRunResult? answer))
			return answer;

		foreach ((string prefix, ProcessRunResult prefixAnswer) in _prefixAnswers)
		{
			if (commandLine.StartsWith(prefix, StringComparison.Ordinal))
				return prefixAnswer;
		}

		return new ProcessRunResult
		{
			Outcome = ProcessRunOutcome.Exited,
			ExitCode = 0,
			StandardOutput = string.Empty,
		};
	}

	public Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult(Run(request, cancellationToken));
}
