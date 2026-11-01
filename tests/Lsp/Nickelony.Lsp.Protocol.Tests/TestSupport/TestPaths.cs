namespace Nickelony.Lsp.Protocol.Tests;

/// <summary>Provides the synthetic absolute paths that protocol tests use as fixtures.</summary>
/// <remarks>
/// Each path sits in the temporary folder, so it is fully qualified on every platform. A fixture is a deterministic path string, not a directory;
/// nothing here touches the file system.
/// </remarks>
internal static class TestPaths
{
	/// <summary>The synthetic workspace root, whose folder name is <c>Workspace</c>.</summary>
	internal static string Root { get; } = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "ProtocolTestFixture", "Workspace"));

	/// <summary>Returns the path of <paramref name="fileName"/> inside the synthetic <c>Scripts</c> folder of <see cref="Root"/>.</summary>
	/// <param name="fileName">The file name, for example <c>first.ext</c>.</param>
	/// <returns>An absolute path below <see cref="Root"/>.</returns>
	internal static string Script(string fileName) => Path.Combine(Root, "Scripts", fileName);
}
