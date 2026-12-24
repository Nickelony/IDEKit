using System.Runtime.Versioning;

namespace Nickelony.Toolkit.LocalPaths;

/// <summary>
/// Tells before a move or a delete whether the system would refuse it, because another program uses the item or this process
/// may not take it from its folder.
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
/// again for a fraction of a second before it answers.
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

	/// <summary>Finds an item that keeps a file or a folder from being moved or deleted now.</summary>
	/// <param name="path">The file or the folder.</param>
	/// <returns>
	/// The path of the first item that is held, which is <paramref name="path"/> or an item below it, or
	/// <see langword="null"/> when the probe finds none or nothing is at the path.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	/// <remarks>The call reads the disk and blocks, a folder with every item below it on Windows.</remarks>
	public static string? FindHeldItem(string path)
	{
		ArgumentNullException.ThrowIfNull(path);

		if (OperatingSystem.IsWindows())
			return FindHeldOnWindows(path);

		if (!File.Exists(path) && !Directory.Exists(path))
			return null;

		return Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(path)) is { Length: > 0 } folder && !HeldItemInterop.CanChangeFolder(folder)
			? path
			: null;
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
