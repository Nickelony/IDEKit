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
/// On Windows the probe reads the reparse tag of an entry that carries the attribute and nothing else, so an entry
/// without it costs no call. A name-surrogate tag, the kind that a symbolic link and a junction carry, makes a link,
/// and any other tag, such as the one of a placeholder, does not.
/// </description>
/// </item>
/// <item>
/// <description>
/// The tag comes from the listing of the folder that holds the entry, so the probe opens neither the entry nor its
/// content, downloads nothing from a provider, and needs no right to read the reparse data of the entry.
/// </description>
/// </item>
/// <item>
/// <description>
/// An entry whose tag cannot be read counts as a link, because a walk skips what it cannot prove safe: a device path,
/// a root and a dot segment, a name that the listing answers with another name, and a name that is not there, which
/// the caller found an entry under a moment ago, so the entry was removed or renamed or Win32 reads the spelling as
/// another name, as it does a trailing dot or space. The path form trusts the spelling it is given. The probe reads no
/// link target on Windows, because the framework reports a junction whose reparse data this process may not read with
/// no link target, as it does an ordinary entry.
/// </description>
/// </item>
/// <item>
/// <description>
/// A Unix-like system has symbolic links only. The probe reads the link target there, and an entry that carries the
/// attribute and whose link target cannot be read counts as a link, because the framework answers no link target
/// for every error.
/// </description>
/// </item>
/// </list>
/// <para>
/// The answer is one moment. An entry that is replaced by a link after the probe has answered is a link that the probe
/// did not see, so a caller that must resist a concurrent change checks the final path of a handle it holds, as
/// <see cref="LocalPath.TryGetFinalPath"/> does.
/// </para>
/// <para>
/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/LocalPathsGuide.md#links">local paths guide</see>
/// covers the walk example and the expose mode of the placeholder compatibility setting, in which a process sees
/// every entry of a synced folder with the attribute.
/// </para>
/// </remarks>
public static class FileSystemLinkProbe
{
	// The bit of a reparse tag that marks a name surrogate, an entry that stands for another named entry, as IsReparseTagNameSurrogate tests.
	private const uint NameSurrogateBit = 0x20000000;

	/// <summary>Determines whether a file or a folder is a link: a symbolic link or a junction.</summary>
	/// <param name="path">The path of the entry.</param>
	/// <param name="attributes">
	/// The attributes of the entry, which the caller read already, so the probe reads no attribute again.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the entry is a link, or when what it is cannot be read;
	/// <see langword="false"/> when it is none, which includes an entry without the reparse-point attribute.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	public static bool IsLink(string path, FileAttributes attributes)
	{
		ArgumentNullException.ThrowIfNull(path);

		if ((attributes & FileAttributes.ReparsePoint) == 0)
			return false;

		if (OperatingSystem.IsWindows())
			return ReparseTagInterop.IsLink(path);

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
	/// <see langword="true"/> when the entry is a link, or when what it is cannot be read;
	/// <see langword="false"/> when it is none, which includes an entry without the reparse-point attribute.
	/// </returns>
	public static bool IsLink(ref FileSystemEntry entry)
	{
		if ((entry.Attributes & FileAttributes.ReparsePoint) == 0)
			return false;

		// The enumeration does not expose the reparse tag of the entry, so the listing is asked for it.
		if (OperatingSystem.IsWindows())
			return ReparseTagInterop.IsListedLink(entry.Directory.ToString(), entry.FileName.ToString());

		return HasLinkTarget(entry.ToFileSystemInfo());
	}

	/// <summary>Determines whether a reparse tag is a name surrogate, the kind that a link carries.</summary>
	/// <param name="tag">The reparse tag.</param>
	/// <returns>
	/// <see langword="true"/> for a symbolic link, a junction and any other tag of a name surrogate;
	/// <see langword="false"/> for the tag of a cloud-sync placeholder, a deduplicated file and any tag that names no other entry.
	/// </returns>
	internal static bool IsNameSurrogateTag(uint tag) => (tag & NameSurrogateBit) != 0;

	private static bool HasLinkTarget(FileSystemInfo info)
	{
		try
		{
			if (info.LinkTarget is not null)
				return true;

			// A Unix-like system answers no link target for every error, so none does not show an ordinary entry. The entry shows it
			// by its own attributes, which a symbolic link keeps there and which no other entry has.
			info.Refresh();

			return info.Attributes != (FileAttributes)(-1) && (info.Attributes & FileAttributes.ReparsePoint) != 0;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The entry cannot be read now, so it cannot be shown to be an ordinary file or folder.
			return true;
		}
	}
}
