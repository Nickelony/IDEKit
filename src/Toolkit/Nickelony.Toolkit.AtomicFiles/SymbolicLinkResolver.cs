namespace Nickelony.Toolkit.AtomicFiles;

/// <summary>Finds the file that a symbolic link finally points at.</summary>
/// <remarks>
/// The resolver is the one place that decides which file a link names, so a write through a link and a read
/// of that link agree.
/// </remarks>
public static class SymbolicLinkResolver
{
	/// <summary>Returns the file that the symbolic link at <paramref name="path"/> finally points at.</summary>
	/// <param name="path">The path to resolve; it need not exist.</param>
	/// <returns>
	/// <paramref name="path"/> when it is not a link; otherwise, the full path of the final target,
	/// which may not exist.
	/// </returns>
	/// <exception cref="ArgumentException"><paramref name="path"/> is blank.</exception>
	/// <exception cref="IOException">The links form a loop, or a link in the chain cannot be read.</exception>
	/// <exception cref="UnauthorizedAccessException">The caller may not read a link in the chain.</exception>
	public static string Resolve(string path)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);

		// The probe of the link target comes first, because resolving the final target of a path that does not exist throws.
		FileInfo info = new(path);
		return info.LinkTarget is null ? path : info.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? path;
	}
}
