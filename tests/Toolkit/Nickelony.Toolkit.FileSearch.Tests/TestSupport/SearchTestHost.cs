namespace Nickelony.Toolkit.FileSearch.Tests;

/// <summary>A folder of files on disk for the search tests, deleted with the host, and a way to run a search over it.</summary>
internal sealed class SearchTestHost : IDisposable
{
	private readonly TemporaryDirectory _folder = new("file-search-");

	/// <summary>The folder that holds the files.</summary>
	public string Root => _folder.Path;

	/// <summary>Gets the full path of a path below the folder, written with slashes.</summary>
	public string PathOf(string relativePath) => System.IO.Path.GetFullPath(System.IO.Path.Combine(Root, relativePath));

	/// <summary>Writes a text file below the folder, creating the folders above it.</summary>
	public string Write(string relativePath, string content)
	{
		string path = PathOf(relativePath);

		Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
		File.WriteAllText(path, content);

		return path;
	}

	/// <summary>Writes the bytes of a file below the folder, creating the folders above it.</summary>
	public string WriteBytes(string relativePath, byte[] content)
	{
		string path = PathOf(relativePath);

		Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
		File.WriteAllBytes(path, content);

		return path;
	}

	/// <summary>Runs a search over the folder and collects what it streams.</summary>
	public async Task<SearchRun> SearchAsync(FileSearchQuery query, FileSearchOptions? options = null, CancellationToken cancellationToken = default)
	{
		var results = new RecordingProgress<FileSearchFileResult>();
		var progress = new RecordingProgress<FileSearchProgress>();

		FileSearchResult summary = await FileSearchOperations.SearchAsync(Root, query, results, options, progress, cancellationToken);

		return new SearchRun(
			[.. results.Items.OrderBy(file => file.Path, StringComparer.Ordinal)],
			summary,
			progress.Items
		);
	}

	public void Dispose() => _folder.Dispose();

	/// <summary>The files a search streamed in path order, its summary and the progress it reported.</summary>
	public sealed record SearchRun(IReadOnlyList<FileSearchFileResult> Files, FileSearchResult Summary, IReadOnlyList<FileSearchProgress> Progress)
	{
		/// <summary>The paths of the files with a match, relative to the folder and written with slashes.</summary>
		public IReadOnlyList<string> RelativePaths(string root) =>
			[.. Files.Select(file => System.IO.Path.GetRelativePath(root, file.Path).Replace('\\', '/'))];
	}
}
