using Nickelony.Toolkit.TreeList;

#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// A clipboard in memory that stands in for the one of the system, so a test of the explorer leaves the clipboard
/// of the machine alone.
/// </summary>
internal sealed class FakeFileClipboard : IFileClipboard
{
	public FileClipboardSnapshot? Content { get; private set; }

	public Task SetAsync(FileClipboardSnapshot snapshot, CancellationToken cancellationToken)
	{
		Content = snapshot;
		return Task.CompletedTask;
	}

	public Task<FileClipboardSnapshot?> GetAsync(CancellationToken cancellationToken) => Task.FromResult(Content);

	public Task ClearAsync(CancellationToken cancellationToken)
	{
		Content = null;
		return Task.CompletedTask;
	}
}
