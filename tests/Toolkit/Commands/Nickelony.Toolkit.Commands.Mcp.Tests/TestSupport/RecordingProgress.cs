using ModelContextProtocol;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

/// <summary>Collects the progress notifications a client receives, without a synchronization context to reorder them.</summary>
internal sealed class RecordingProgress : IProgress<ProgressNotificationValue>
{
	private readonly List<ProgressNotificationValue> _values = [];

	public void Report(ProgressNotificationValue value)
	{
		lock (_values)
			_values.Add(value);
	}

	/// <summary>Waits until the client has received at least a number of notifications.</summary>
	public async Task<IReadOnlyList<ProgressNotificationValue>> WaitForAsync(int count, TimeSpan timeout)
	{
		using var cancellation = new CancellationTokenSource(timeout);

		while (true)
		{
			lock (_values)
			{
				if (_values.Count >= count)
					return [.. _values];
			}

			await Task.Delay(5, cancellation.Token);
		}
	}
}
