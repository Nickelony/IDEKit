using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.FileEnumeration.Tests;

/// <summary>A folder of files on disk for the walk tests, deleted with the host.</summary>
internal sealed class FolderTestHost : IDisposable
{
	private readonly TemporaryFolder _folder = new("file-enumeration-");

	public static LocalPathComparisonPolicy PathComparison { get; } = LocalPathComparisonPolicy.ForCurrentPlatform;

	/// <summary>The folder that holds the files.</summary>
	public string Root => _folder.Path;

	/// <summary>Gets the full path of a path below the folder, written with slashes.</summary>
	public string PathOf(string relativePath) => System.IO.Path.GetFullPath(System.IO.Path.Combine(Root, relativePath));

	/// <summary>Writes a file below the folder, creating the folders above it.</summary>
	public string Write(string relativePath, string content = "text")
	{
		string path = PathOf(relativePath);

		System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
		File.WriteAllText(path, content);

		return path;
	}

	public void Dispose() => _folder.Dispose();
}
