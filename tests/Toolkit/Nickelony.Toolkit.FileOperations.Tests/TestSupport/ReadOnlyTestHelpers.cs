namespace Nickelony.Toolkit.FileOperations.Tests;

/// <summary>
/// Marks files read-only for a test and clears the mark again, so the temporary folder of the test can go.
/// </summary>
internal static class ReadOnlyTestHelpers
{
	public static void Create(string path, string content)
	{
		File.WriteAllText(path, content);
		File.SetAttributes(path, FileAttributes.ReadOnly);
	}

	public static void ClearBelow(string folder)
	{
		if (!Directory.Exists(folder))
			return;

		foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
			File.SetAttributes(file, FileAttributes.Normal);
	}
}
