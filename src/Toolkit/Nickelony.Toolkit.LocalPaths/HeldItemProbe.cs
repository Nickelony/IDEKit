using System.Runtime.Versioning;

namespace Nickelony.Toolkit.LocalPaths;

/// <summary>
/// Tells before a move, a delete or a creation whether the system would refuse it, because another program uses the item or
/// this process may not change the folder that it leaves or goes to.
/// </summary>
/// <remarks>
/// <para>
/// A run of several steps cannot take back the steps before one that fails, so it asks first. The probe changes nothing and
/// reads no content, so it downloads nothing from a cloud provider.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// On Windows the probe opens the item for a delete, and each item below a folder, but no target of a link. A program that
/// keeps an item open without sharing it for a delete holds it. A scanner holds a file for a moment only, so the probe asks
/// again for a fraction of a second before it answers. For a free path it asks whether this process may add an item to the
/// folder.
/// </description>
/// </item>
/// <item>
/// <description>
/// A Unix-like system lets a move and a delete take an open file away, so the probe asks only whether this process may
/// change the folder of the item.
/// </description>
/// </item>
/// </list>
/// <para>
/// The answer is one moment, and no answer proves that the change will work: a delete meets a read-only file that the probe
/// does not name, and a program can open the item right after.
/// </para>
/// </remarks>
public static class HeldItemProbe
{
	private const int MaxAttempts = 5;
	private static readonly TimeSpan s_retryDelay = TimeSpan.FromMilliseconds(50);

	/// <summary>
	/// Finds an item that keeps a file or a folder from being moved or deleted now, or from coming to a free path.
	/// </summary>
	/// <param name="path">The file or the folder, or the free path that one will go to.</param>
	/// <returns>
	/// The path of the first item that is held, which is <paramref name="path"/> or an item below it, or
	/// <see langword="null"/> when the probe finds none. A free path below a folder that does not exist is not held.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	/// <remarks>The call reads the disk and blocks, a folder with every item below it on Windows.</remarks>
	public static string? FindHeldItem(string path)
	{
		ArgumentNullException.ThrowIfNull(path);

		string? folder = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(path));

		if (!OperatingSystem.IsWindows())
			return folder is { Length: > 0 } && !HeldItemInterop.CanChangeFolder(folder) ? path : null;

		if (File.Exists(path) || Directory.Exists(path))
			return FindHeldOnWindows(path);

		return folder is not null && !HeldItemInterop.CanAddTo(folder) ? path : null;
	}

	[SupportedOSPlatform("windows")]
	private static string? FindHeldOnWindows(string path)
	{
		for (int attempt = 1; HeldItemInterop.IsHeld(path, out bool canPass); attempt++)
		{
			if (!canPass || attempt == MaxAttempts)
				return path;

			Thread.Sleep(s_retryDelay);
		}

		try
		{
			FileAttributes attributes = File.GetAttributes(path);

			if ((attributes & FileAttributes.Directory) == 0 || FileSystemLinkProbe.IsLink(path, attributes))
				return null;

			foreach (string child in Directory.EnumerateFileSystemEntries(path))
			{
				if (FindHeldOnWindows(child) is { } held)
					return held;
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// What cannot be listed is left to the change itself, which names the reason.
		}

		return null;
	}
}
