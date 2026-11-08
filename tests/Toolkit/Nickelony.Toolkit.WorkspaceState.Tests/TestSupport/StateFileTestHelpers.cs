namespace Nickelony.Toolkit.WorkspaceState.Tests;

/// <summary>Makes the state files that a test of the read bound needs.</summary>
internal static class StateFileTestHelpers
{
	/// <summary>The length of an oversized file: one byte past the bound.</summary>
	internal const long OversizedByteCount = StateFileReader.MaxStateFileBytes + 1;

	/// <summary>Creates a file past the bound, and its folder when missing, by extending an empty file without writing that many bytes.</summary>
	internal static void CreateOversized(string filePath)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);

		using var stream = new FileStream(path: filePath, mode: FileMode.Create, access: FileAccess.Write, share: FileShare.None);
		stream.SetLength(OversizedByteCount);
	}
}
