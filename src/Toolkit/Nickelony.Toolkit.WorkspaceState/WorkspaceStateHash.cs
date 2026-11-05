using System.Security.Cryptography;
using System.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.WorkspaceState;

/// <summary>Names the folder of a workspace in the application data of the user by a hash of the root folder of the workspace.</summary>
/// <remarks>
/// The name is the first 16 bytes of the SHA-256 hash of the UTF-8 bytes of the normalized root folder path, written as 32 lowercase
/// hexadecimal characters. SHA-256 is defined by a standard, so the name is the same in every process, run and .NET version, which
/// <see cref="string.GetHashCode()"/> is not. Sixteen bytes keep the name short enough for a folder and make a collision between two roots
/// impossible in practice. Where the policy ignores case, the path is upper-cased with the invariant culture first, the way
/// <see cref="StringComparison.OrdinalIgnoreCase"/> compares, so the spellings <c>C:\Maps</c> and <c>c:\maps</c> name one folder.
/// </remarks>
internal static class WorkspaceStateHash
{
	private const int HashBytes = 16;

	/// <summary>Computes the folder name of a workspace.</summary>
	/// <param name="normalizedRootFolderPath">The normalized root folder, which has no trailing separator.</param>
	/// <param name="comparison">The policy that decides whether casing separates two roots.</param>
	internal static string Compute(string normalizedRootFolderPath, LocalPathComparisonPolicy comparison)
	{
		string folded = comparison.IgnoreCase ? normalizedRootFolderPath.ToUpperInvariant() : normalizedRootFolderPath;

		Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
		SHA256.HashData(Encoding.UTF8.GetBytes(folded), hash);

		return Convert.ToHexString(hash[..HashBytes]).ToLowerInvariant();
	}
}
