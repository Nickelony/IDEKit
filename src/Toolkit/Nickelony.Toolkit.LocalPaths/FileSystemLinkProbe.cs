using System.IO.Enumeration;

namespace Nickelony.Toolkit.LocalPaths;

/// <summary>
/// Tells a link that a walk must not follow from the other entries that carry the reparse-point attribute.
/// </summary>
/// <remarks>
/// <para>
/// A symbolic link and a junction have a link target and can loop or lead out of the root,
/// so a walk skips them. Windows also sets the reparse-point attribute on entries that have no link target,
/// such as a cloud-sync placeholder and a deduplicated file, so the attribute alone cannot tell the two apart.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// The probe reads the link target of an entry that carries the attribute and nothing else, so an entry
/// without it costs no call.
/// </description>
/// </item>
/// <item>
/// <description>
/// Reading the link target opens the entry itself and never its content, so it downloads nothing from a provider.
/// </description>
/// </item>
/// <item>
/// <description>
/// An entry whose link target cannot be read counts as a link, because a walk skips what it cannot prove safe.
/// </description>
/// </item>
/// </list>
/// <para>
/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/LocalPathsGuide.md#links">local paths guide</see>
/// covers the walk example and the expose mode of the placeholder compatibility setting, in which a process sees
/// every entry of a synced folder with the attribute.
/// </para>
/// </remarks>
public static class FileSystemLinkProbe
{
	/// <summary>Determines whether a file or a folder is a link: a symbolic link or a junction.</summary>
	/// <param name="path">The path of the entry.</param>
	/// <param name="attributes">
	/// The attributes of the entry, which the caller read already, so the probe reads no attribute again.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the entry has a link target, or its link target cannot be read;
	/// <see langword="false"/> when it has none, which includes an entry without the reparse-point attribute.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	public static bool IsLink(string path, FileAttributes attributes)
	{
		ArgumentNullException.ThrowIfNull(path);

		if ((attributes & FileAttributes.ReparsePoint) == 0)
			return false;

		FileSystemInfo info = (attributes & FileAttributes.Directory) != 0 ? new DirectoryInfo(path) : new FileInfo(path);

		return HasLinkTarget(info);
	}

	/// <summary>
	/// Determines whether the entry that an enumeration reached is a link: a symbolic link or a junction.
	/// </summary>
	/// <param name="entry">
	/// The entry, as a predicate of a <see cref="FileSystemEnumerable{TResult}"/> receives it.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the entry has a link target, or its link target cannot be read;
	/// <see langword="false"/> when it has none, which includes an entry without the reparse-point attribute.
	/// </returns>
	public static bool IsLink(ref FileSystemEntry entry)
	{
		if ((entry.Attributes & FileAttributes.ReparsePoint) == 0)
			return false;

		return HasLinkTarget(entry.ToFileSystemInfo());
	}

	private static bool HasLinkTarget(FileSystemInfo info)
	{
		try
		{
			return info.LinkTarget is not null;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The reparse data cannot be read now, so the entry cannot be shown to be an ordinary file or folder.
			return true;
		}
	}
}
