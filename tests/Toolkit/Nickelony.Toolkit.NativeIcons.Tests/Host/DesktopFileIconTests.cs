using Nickelony.Toolkit.NativeIcons.Platform;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Covers the lookup of file icons on the real macOS and the real Linux desktop of the machine that runs the test.
/// </summary>
[TestClass]
public sealed class DesktopFileIconTests
{
	private static bool IsVisible(RasterImage image) => image.Pixels.Span.ToArray().Where((value, index) => index % 4 == 3).Any(alpha => alpha > 0);

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	[DataRow(16)]
	[DataRow(32)]
	[DataRow(128)]
	[DataRow(512)]
	public void Get_ADocumentAndAFolderOnMacOS_ReturnIconsOfExactlyTheSizeAsked(int size)
	{
		if (!OperatingSystem.IsMacOS())
			Assert.Inconclusive("NSWorkspace belongs to macOS.");

		using var directory = new TemporaryFolder("icons-mac-desktop-");
		string document = directory.GetFilePath("notes.txt");

		File.WriteAllText(document, "text");

		var service = new FileIconService();

		Assert.IsTrue(service.IsAvailable);

		foreach (string path in new[] { document, directory.Path, "/Applications" })
		{
			FileIconResult result = service.Get(new FileIconRequest { FilePath = path, PixelSize = size });

			Assert.AreEqual(FileIconOutcome.Found, result.Outcome, $"{path}: {result.Message}");
			Assert.AreEqual(size, result.Image!.Width, path);
			Assert.AreEqual(size, result.Image.Height, path);
			Assert.IsTrue(IsVisible(result.Image.Decode()), $"{path} at {size} is blank.");
		}
	}

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	public void Get_ADocumentAndAFolderOnALinuxDesktop_ReturnAnIconWhenTheMachineHasAThemeForThem()
	{
		if (!OperatingSystem.IsLinux())
			Assert.Inconclusive("The icon theme lookup belongs to Linux.");

		using var directory = new TemporaryFolder("icons-linux-desktop-");
		string document = directory.GetFilePath("notes.txt");

		File.WriteAllText(document, "text");

		var service = new FileIconService();
		int found = 0;

		foreach (string path in new[] { document, directory.Path })
		{
			FileIconResult result = service.Get(path, FileIconSizeKind.Large);

			if (result.Outcome == FileIconOutcome.Found)
			{
				Assert.IsTrue(IsVisible(result.Image!.Decode()), $"{path} is blank.");
				found++;
			}
			else
			{
				Assert.IsTrue(result.Outcome is FileIconOutcome.FoundVector or FileIconOutcome.NoIcon, $"{path}: {result.Outcome} {result.Message}");
			}
		}

		if (found == 0)
			Assert.Inconclusive("This machine has no raster icon theme for a document or a folder.");
	}
}
