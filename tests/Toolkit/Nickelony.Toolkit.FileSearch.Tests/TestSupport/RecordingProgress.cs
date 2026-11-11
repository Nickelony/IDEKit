namespace Nickelony.Toolkit.FileSearch.Tests;

/// <summary>Records each report on the thread that makes it, which <see cref="Progress{T}"/> would post to a captured context.</summary>
internal sealed class RecordingProgress<T> : IProgress<T>
{
	private readonly List<T> _items = [];
	private readonly Action<T>? _onReport;

	/// <param name="onReport">Runs after each report is recorded, such as a cancellation, or <see langword="null"/> for none.</param>
	public RecordingProgress(Action<T>? onReport = null) => _onReport = onReport;

	/// <summary>The reports so far, in order.</summary>
	public IReadOnlyList<T> Items
	{
		get
		{
			lock (_items)
				return [.. _items];
		}
	}

	public void Report(T value)
	{
		lock (_items)
			_items.Add(value);

		_onReport?.Invoke(value);
	}
}
