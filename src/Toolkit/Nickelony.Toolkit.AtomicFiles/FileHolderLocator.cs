using System.Diagnostics;

namespace Nickelony.Toolkit.AtomicFiles;

/// <summary>A process that holds a file or a folder open.</summary>
/// <param name="ProcessId">The identifier of the process.</param>
/// <param name="Name">The name of the process, or <c>process {id}</c> when Windows does not give one.</param>
public sealed record FileHolder(int ProcessId, string Name);

/// <summary>
/// Names the processes that hold a file or a folder, to say who refused when a move or a delete is refused.
/// </summary>
/// <remarks>
/// <para>
/// Windows refuses to move or delete a file that another process holds open without delete sharing, and a folder
/// that a process works in or has a file open in. The refusal names no process, so the locator asks Windows afterwards.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// The locator only reads, so a host calls it once a move or a delete failed and shows the answer to the user,
/// who closes the program.
/// </description>
/// </item>
/// <item>
/// <description>
/// The locator is Windows-only: the answer is empty on every other platform, where a delete of a held file succeeds,
/// and wherever Windows does not say.
/// </description>
/// </item>
/// <item>
/// <description>
/// The answer combines the processes that hold the path itself, which includes a folder
/// a process works in, with the processes that hold a file inside a folder. Windows lists those for files
/// and never for folders, so a folder is asked about its first <see cref="MaxFilesAsked"/> files.
/// </description>
/// </item>
/// <item><description>A process of the caller is listed only when it holds a file inside the path.</description></item>
/// </list>
/// </remarks>
public static class FileHolderLocator
{
	// The Restart Manager answers a hundred files in about 25 ms and three thousand in about a second, so a folder is asked about a bounded number.
	private const int MaxFiles = 200;

	/// <summary>The most files of a folder whose holders the locator asks for.</summary>
	public static int MaxFilesAsked => MaxFiles;

	/// <summary>Finds the processes that hold a file or a folder open.</summary>
	/// <param name="path">The path of a file or a folder.</param>
	/// <returns>
	/// The processes in the order of their identifiers, without repeats; empty when nothing holds the path,
	/// when the path does not exist, and off Windows.
	/// </returns>
	/// <exception cref="ArgumentException"><paramref name="path"/> is blank.</exception>
	public static IReadOnlyList<FileHolder> Find(string path)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);

		if (!OperatingSystem.IsWindows())
			return [];

		SortedDictionary<int, string> holders = [];

		foreach (int processId in FileHolderInterop.ProcessesHoldingPath(path))
			holders[processId] = NameOf(processId);

		foreach ((int processId, string name) in FileHolderInterop.ProcessesHoldingFiles(FilesToAsk(path)))
			holders[processId] = name.Length > 0 ? name : NameOf(processId);

		return [.. holders.Select(pair => new FileHolder(pair.Key, pair.Value))];
	}

	// The file itself, or the files below a folder in the order the file system lists them, up to the bound.
	private static string[] FilesToAsk(string path)
	{
		if (File.Exists(path))
			return [Path.GetFullPath(path)];

		if (!Directory.Exists(path))
			return [];

		try
		{
			return
			[
				.. Directory
					.EnumerateFiles(path, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
					.Take(MaxFiles),
			];
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// A folder that cannot be listed has no file to ask about, and the path itself was asked already.
			return [];
		}
	}

	private static string NameOf(int processId)
	{
		try
		{
			using var process = Process.GetProcessById(processId);
			return process.ProcessName;
		}
		catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
		{
			// The process ended since it was listed, or Windows does not let the caller read it.
			return $"process {processId}";
		}
	}
}
