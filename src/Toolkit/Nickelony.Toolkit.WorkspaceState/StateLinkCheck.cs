using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.WorkspaceState;

/// <summary>Tells whether a state folder, a state file or a recovery file is a link, which no write goes through.</summary>
/// <remarks>
/// The framework reports a junction whose reparse data the process may not read with no link target, as it does an ordinary
/// entry, so the check goes through <see cref="FileSystemLinkProbe"/>, which counts such an entry as a link.
/// </remarks>
internal static class StateLinkCheck
{
	/// <summary>Determines whether the entry at a path is a link, or cannot be shown to be none.</summary>
	/// <param name="path">The path of a folder or a file, which need not exist.</param>
	/// <returns><see langword="true"/> for a link; <see langword="false"/> for any other entry and for a path that is not there.</returns>
	/// <exception cref="IOException">The attributes of the entry cannot be read.</exception>
	/// <exception cref="UnauthorizedAccessException">The caller may not read the attributes of the entry.</exception>
	internal static bool IsLink(string path)
	{
		FileAttributes attributes;

		try
		{
			attributes = File.GetAttributes(path);
		}
		catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
		{
			return false;
		}

		return FileSystemLinkProbe.IsLink(path, attributes);
	}
}
