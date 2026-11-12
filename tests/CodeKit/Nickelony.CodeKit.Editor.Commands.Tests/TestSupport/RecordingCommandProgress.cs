using Nickelony.Toolkit.Commands;

namespace Nickelony.CodeKit.Editor.Commands.Tests;

/// <summary>Collects the reports a command makes while it runs.</summary>
internal sealed class RecordingCommandProgress : IProgress<CommandProgress>
{
	private readonly List<CommandProgress> _reports = [];

	public int Count
	{
		get
		{
			lock (_reports)
				return _reports.Count;
		}
	}

	public IReadOnlyList<string> Messages
	{
		get
		{
			lock (_reports)
				return [.. _reports.Select(report => report.Message ?? string.Empty)];
		}
	}

	public void Report(CommandProgress value)
	{
		lock (_reports)
			_reports.Add(value);
	}
}
