using System.Runtime.InteropServices;

namespace Nickelony.Testing;

/// <summary>
/// Switches the test process to the expose mode of the placeholder compatibility setting and offers the synced folder
/// that the tests read, until it is disposed.
/// </summary>
/// <remarks>
/// <para>
/// A cloud-sync provider such as OneDrive keeps the files of a folder on demand. A process in the default
/// mode sees each placeholder as an ordinary file, and a process in the expose mode, as Windows PowerShell runs,
/// sees every file and folder of the synced folder with the reparse-point attribute. The environment variable
/// <see cref="FolderVariable"/> names the folder, and a test is inconclusive without it.
/// </para>
/// <para>
/// The host reads metadata only: it enumerates entries and their attributes, and offers no way
/// to open a file, because opening a file that the provider keeps online only downloads it. A test that reads
/// the folder through a library of the repository chooses a folder whose files that library never opens,
/// as <see cref="FindOnlineOnlyFolder"/> does for the content of a file.
/// </para>
/// </remarks>
internal sealed class SyncedFolderTestHost : IDisposable
{
	/// <summary>The name of the environment variable that holds the path of the synced folder.</summary>
	public const string FolderVariable = "NICKELONY_SYNCED_FOLDER";

	// PHCM_EXPOSE_PLACEHOLDERS of the placeholder compatibility modes.
	private const sbyte ExposeMode = 2;

	// FILE_ATTRIBUTE_RECALL_ON_OPEN and FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS, which the FileAttributes enum does not name.
	private const FileAttributes OnlineOnlyAttributes = FileAttributes.Offline | (FileAttributes)0x00040000 | (FileAttributes)0x00400000;

	private static readonly EnumerationOptions s_everything = new()
	{
		AttributesToSkip = 0,
		IgnoreInaccessible = true,
		RecurseSubdirectories = true,
		ReturnSpecialDirectories = false,
	};

	private readonly sbyte _previousMode;

	private SyncedFolderTestHost(string root, sbyte previousMode)
	{
		Root = root;
		_previousMode = previousMode;
	}

	/// <summary>The full path of the synced folder.</summary>
	public string Root { get; }

	/// <summary>
	/// Switches the process to the expose mode and opens the synced folder, or ends the test as inconclusive
	/// when it cannot.
	/// </summary>
	/// <returns>The host, whose disposal restores the mode that the process had.</returns>
	public static SyncedFolderTestHost Enter()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("The placeholder compatibility mode exists on Windows only.");

		string? folder = Environment.GetEnvironmentVariable(FolderVariable);

		if (string.IsNullOrWhiteSpace(folder))
			Assert.Inconclusive($"Set {FolderVariable} to a folder that a cloud-sync provider keeps on demand.");

		if (!Directory.Exists(folder))
			Assert.Inconclusive($"The folder that {FolderVariable} names does not exist.");

		sbyte previous;

		try
		{
			previous = RtlSetProcessPlaceholderCompatibilityMode(ExposeMode);
		}
		catch (Exception exception) when (exception is EntryPointNotFoundException or DllNotFoundException)
		{
			Assert.Inconclusive("This version of Windows has no placeholder compatibility mode.");
			throw;
		}

		var host = new SyncedFolderTestHost(Path.GetFullPath(folder), previous);

		if (RtlQueryProcessPlaceholderCompatibilityMode() != ExposeMode)
		{
			host.Dispose();
			Assert.Inconclusive("The process cannot switch to the expose mode.");
		}

		if (!host.ListEntries(host.Root).Any(entry => entry.Attributes.HasFlag(FileAttributes.ReparsePoint)))
		{
			host.Dispose();

			Assert.Inconclusive(
				$"No entry of the folder that {FolderVariable} names carries the reparse-point attribute, so it is no synced folder."
			);
		}

		return host;
	}

	/// <summary>Tells whether the attributes of a file mark it as online only.</summary>
	/// <param name="attributes">The attributes of the file.</param>
	/// <returns>
	/// <see langword="true"/> when opening the file would download it; otherwise, <see langword="false"/>.
	/// </returns>
	public static bool IsOnlineOnly(FileAttributes attributes) => (attributes & OnlineOnlyAttributes) != 0;

	/// <summary>Lists every entry below a folder with its attributes, from the directory metadata alone.</summary>
	/// <param name="folder">The folder to list.</param>
	/// <returns>The full path and the attributes of every file and folder below the folder.</returns>
	public IReadOnlyList<(string Path, FileAttributes Attributes)> ListEntries(string folder) =>
		[.. Directory.EnumerateFileSystemEntries(folder, "*", s_everything).Select(path => (path, File.GetAttributes(path)))];

	/// <summary>Lists the files below a folder, from the directory metadata alone.</summary>
	/// <param name="folder">The folder to list.</param>
	/// <returns>The full paths of the files below the folder.</returns>
	public IReadOnlyList<string> ListFiles(string folder) =>
		[.. ListEntries(folder).Where(entry => !entry.Attributes.HasFlag(FileAttributes.Directory)).Select(entry => entry.Path)];

	/// <summary>
	/// Finds the shallowest folder below the root whose files are all online only, so a reader of its files that opens
	/// them downloads them.
	/// </summary>
	/// <returns>
	/// The full path of the folder, or <see langword="null"/> when no folder below the root holds files
	/// and only online-only ones.
	/// </returns>
	public string? FindOnlineOnlyFolder()
	{
		IEnumerable<string> folders = ListEntries(Root)
			.Where(entry => entry.Attributes.HasFlag(FileAttributes.Directory))
			.Select(entry => entry.Path)
			.OrderBy(path => path.Count(character => character == Path.DirectorySeparatorChar));

		foreach (string folder in folders)
		{
			IReadOnlyList<(string Path, FileAttributes Attributes)> files =
			[
				.. ListEntries(folder).Where(entry => !entry.Attributes.HasFlag(FileAttributes.Directory)),
			];

			if (files.Count > 0 && files.All(entry => IsOnlineOnly(entry.Attributes)))
				return folder;
		}

		return null;
	}

	public void Dispose() => _ = RtlSetProcessPlaceholderCompatibilityMode(_previousMode);

	[DllImport("ntdll.dll")]
	private static extern sbyte RtlSetProcessPlaceholderCompatibilityMode(sbyte mode);

	[DllImport("ntdll.dll")]
	private static extern sbyte RtlQueryProcessPlaceholderCompatibilityMode();
}
