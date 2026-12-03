using System.Security.Cryptography;
using System.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.WorkspaceState;

/// <summary>
/// Names the folder of a workspace in the application data of the user by a hash of the root folder of the workspace.
/// </summary>
/// <remarks>
/// The format is the one that the
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/WorkspaceStateGuide.md#choose-the-place">workspace state guide</see>
/// gives, so every host that shares the folder computes the same name.
/// </remarks>
internal static class WorkspaceStateHash
{
	private const int HashBytes = 16;

	/// <summary>Computes the folder name of a workspace.</summary>
	/// <param name="normalizedRootFolderPath">The normalized root folder, which has no trailing separator.</param>
	/// <param name="pathComparison">The policy that decides whether casing separates two roots.</param>
	internal static string Compute(string normalizedRootFolderPath, LocalPathComparisonPolicy pathComparison)
	{
		string folded = pathComparison.IgnoreCase ? normalizedRootFolderPath.ToUpperInvariant() : normalizedRootFolderPath;

		Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
		SHA256.HashData(Encoding.UTF8.GetBytes(folded), hash);

		return Convert.ToHexString(hash[..HashBytes]).ToLowerInvariant();
	}
}
