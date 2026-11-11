namespace Nickelony.Samples;

/// <summary>
/// Hands each report to a callback on the thread that reports it, where <see cref="Progress{T}"/> would post it to a captured context.
/// </summary>
/// <typeparam name="T">The type of the report.</typeparam>
/// <param name="report">Receives each report.</param>
internal sealed class QueueProgress<T>(Action<T> report) : IProgress<T>
{
	public void Report(T value) => report(value);
}
