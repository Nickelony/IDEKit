using System.IO;
using System.IO.Compression;

namespace Nickelony.Samples;

/// <summary>Turns the path of a LuaLS archive into the path of its executable, extracting the archive once.</summary>
/// <remarks>
/// The archive extracts outside the folder of the sample files, because the server indexes
/// its workspace folder and would otherwise read its own scripts. A stamp file records which archive the folder holds,
/// so a changed archive extracts again. The stamp cannot show that the folder is whole, because a cleanup of the user's
/// data can remove files of it while the stamp stays, and a server that lacks one script rejects every request
/// that needs it. So each call also restores the files that the archive holds and the folder lacks or holds
/// at another size, and leaves every other file alone.
/// </remarks>
internal static class LuaServerArchive
{
	/// <summary>The default folder an archive extracts into, in the application data folder of the user.</summary>
	/// <remarks>
	/// The folder is private to the user, because the sample runs the executable it finds there and trusts
	/// the stamp beside it. A shared temporary folder would let another local user plant both.
	/// </remarks>
	internal static string DefaultExtractionFolderPath { get; } =
		Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nickelony.Samples.LuaLS");

	/// <summary>Returns the executable of an archive, or the path itself when it names no archive.</summary>
	/// <param name="path">The path of a <c>.zip</c> archive or of a server executable.</param>
	/// <param name="extractionFolderPath">The folder the archive extracts into.</param>
	/// <exception cref="FileNotFoundException">The archive holds no <c>lua-language-server</c> executable.</exception>
	/// <exception cref="IOException">An entry of the archive names a file outside the extraction folder.</exception>
	internal static string Resolve(string path, string extractionFolderPath)
	{
		if (!path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
			return path;

		var archive = new FileInfo(path);

		string stamp = Path.Combine(extractionFolderPath, ".extracted");
		string version = $"{archive.FullName}|{archive.Length}|{archive.LastWriteTimeUtc.Ticks}";

		if (!File.Exists(stamp) || File.ReadAllText(stamp) != version)
		{
			if (Directory.Exists(extractionFolderPath))
				Directory.Delete(extractionFolderPath, recursive: true);

			ZipFile.ExtractToDirectory(archive.FullName, extractionFolderPath);
			File.WriteAllText(stamp, version);
		}
		else
		{
			RestoreMissingFiles(archive.FullName, extractionFolderPath);
		}

		string name = OperatingSystem.IsWindows() ? "lua-language-server.exe" : "lua-language-server";

		return Directory.EnumerateFiles(extractionFolderPath, name, SearchOption.AllDirectories).FirstOrDefault()
			?? throw new FileNotFoundException($"The archive holds no {name}.", path);
	}

	private static void RestoreMissingFiles(string archivePath, string extractionFolderPath)
	{
		using ZipArchive archive = ZipFile.OpenRead(archivePath);

		string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(extractionFolderPath));

		foreach (ZipArchiveEntry entry in archive.Entries)
		{
			// An entry without a name is a folder, which exists once a file below it does.
			if (entry.Name.Length == 0)
				continue;

			string target = Path.GetFullPath(Path.Combine(root, entry.FullName));

			if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
				throw new IOException($"The archive entry {entry.FullName} names a file outside the extraction folder.");

			var file = new FileInfo(target);

			if (file.Exists && file.Length == entry.Length)
				continue;

			file.Directory?.Create();
			entry.ExtractToFile(target, overwrite: true);
		}
	}
}
