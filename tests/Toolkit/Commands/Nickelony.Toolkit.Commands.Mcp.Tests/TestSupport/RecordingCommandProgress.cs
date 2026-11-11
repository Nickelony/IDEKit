namespace Nickelony.Toolkit.Commands.Mcp.Tests;

/// <summary>Collects the reports a command or the approval gate makes.</summary>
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

	/// <summary>Waits until at least a number of reports have arrived.</summary>
	public async Task WaitForAsync(int count, TimeSpan timeout)
	{
		using var cancellation = new CancellationTokenSource(timeout);

		while (Count < count)
			await Task.Delay(5, cancellation.Token);
	}
}
