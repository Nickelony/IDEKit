namespace Nickelony.Toolkit.TreeList.Files.Tests;

/// <summary>
/// A clipboard in memory that plays the part of the system clipboard, shared by the tree and by whatever a test puts
/// on it as another application.
/// </summary>
internal sealed class FakeFileClipboard : IFileClipboard
{
	public FileClipboardSnapshot? Content { get; set; }

	/// <summary>
	/// Whether the clipboard keeps the cut flag; a system such as macOS keeps none, and hands a cut back as a copy.
	/// </summary>
	public bool CarriesCutFlag { get; init; } = true;

	public int ClearCount { get; private set; }

	public Task SetAsync(FileClipboardSnapshot snapshot, CancellationToken cancellationToken)
	{
		Content = CarriesCutFlag ? snapshot : snapshot with { IsCut = false };
		return Task.CompletedTask;
	}

	public Task<FileClipboardSnapshot?> GetAsync(CancellationToken cancellationToken) => Task.FromResult(Content);

	public Task ClearAsync(CancellationToken cancellationToken)
	{
		Content = null;
		ClearCount++;

		return Task.CompletedTask;
	}
}
