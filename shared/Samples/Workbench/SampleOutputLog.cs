using System.Text;
using Nickelony.Toolkit.Subprocess;

namespace Nickelony.Samples;

/// <summary>
/// The text of the Output tab: the log of every command run, and the output of the command line that the settings name.
/// </summary>
/// <remarks>
/// The tab keeps the end of the text, so a long session does not grow the text box without bound.
/// </remarks>
internal sealed class SampleOutputLog
{
	private const int MaxCharacters = 20_000;

	private readonly SampleStatusBar _statusBar;
	private readonly StringBuilder _text = new();

	private readonly SampleProcessRunner _processRunner = new(
		new ProcessRunner(new ProcessRunnerOptions { MaxCapturedCharactersPerStream = 20_000 })
	);

	/// <param name="statusBar">Receives the progress of a run.</param>
	internal SampleOutputLog(SampleStatusBar statusBar) => _statusBar = statusBar;

	/// <summary>Raised with the text of the tab after a line was added.</summary>
	internal event EventHandler<OutputChangedEventArgs>? OutputChanged;

	/// <summary>Adds a line to the text and raises <see cref="OutputChanged"/>.</summary>
	/// <param name="text">The line.</param>
	/// <param name="reveal">Whether the window brings the tab to the front.</param>
	internal void Append(string text, bool reveal)
	{
		_text.AppendLine(text.TrimEnd());

		if (_text.Length > MaxCharacters)
			_text.Remove(0, _text.Length - MaxCharacters);

		OutputChanged?.Invoke(this, new OutputChangedEventArgs(_text.ToString(), reveal));
	}

	/// <summary>Runs a command line in a folder and adds its output to the text.</summary>
	/// <param name="commandLine">The command line of the settings.</param>
	/// <param name="folder">The folder to run in.</param>
	/// <remarks>
	/// The command that calls it is a single-run command, so the runner turns a second call away
	/// while one is under way.
	/// </remarks>
	internal async Task RunAsync(string commandLine, string folder)
	{
		_statusBar.Report($"Running: {commandLine}");

		string output = await _processRunner.RunAsync(commandLine, folder);
		Append(output, reveal: true);

		_statusBar.Report("Run finished");
	}
}
