using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Lsp.Client.Tests;

/// <summary>Provides the file URIs that client tests use as fixtures.</summary>
internal static class TestUris
{
	/// <summary>
	/// Returns the file URI of <paramref name="fileName"/> directly inside <see cref="TestPaths.Root"/>.
	/// </summary>
	/// <param name="fileName">The file name, for example <c>test.ext</c>.</param>
	/// <returns>The URI that <see cref="FileUriConversion.FromPath"/> builds for the file.</returns>
	internal static string FileUri(string fileName) => FileUriConversion.FromPath(Path.Combine(TestPaths.Root, fileName));
}
