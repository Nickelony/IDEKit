namespace Nickelony.Toolkit.Commands.Tests;

/// <summary>
/// Records the reports of a handler in the order they arrive, without a synchronization context to reorder them.
/// </summary>
internal sealed class RecordingCommandProgress : IProgress<CommandProgress>
{
	private readonly List<CommandProgress> _reports = [];

	public IReadOnlyList<CommandProgress> Reports
	{
		get
		{
			lock (_reports)
				return [.. _reports];
		}
	}

	public void Report(CommandProgress value)
	{
		lock (_reports)
			_reports.Add(value);
	}
}
