namespace Nickelony.Toolkit.FileSearch.Tests;

/// <summary>
/// A folder of files on disk for the search tests, deleted with the host, and a way to run a search over it.
/// </summary>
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
		FileSearchHandle search = FileSearchOperations.StartSearch(Root, query, options, cancellationToken);
		return await CollectAsync(search);
	}

	/// <summary>Enumerates the files of a search to the end and awaits its summary.</summary>
	public static async Task<SearchRun> CollectAsync(FileSearchHandle search)
	{
		List<FileSearchFileResult> files = [];

		await foreach (FileSearchFileResult file in search.Files)
			files.Add(file);

		FileSearchResult summary = await search.Completion;

		return new SearchRun([.. files.OrderBy(file => file.FilePath, StringComparer.Ordinal)], summary);
	}

	public void Dispose() => _folder.Dispose();

	/// <summary>The files a search streamed in path order and its summary.</summary>
	public sealed record SearchRun(IReadOnlyList<FileSearchFileResult> Files, FileSearchResult Summary)
	{
		/// <summary>The paths of the files with a match, relative to the folder and written with slashes.</summary>
		public IReadOnlyList<string> RelativePaths(string root) =>
			[.. Files.Select(file => System.IO.Path.GetRelativePath(root, file.FilePath).Replace('\\', '/'))];
	}
}
