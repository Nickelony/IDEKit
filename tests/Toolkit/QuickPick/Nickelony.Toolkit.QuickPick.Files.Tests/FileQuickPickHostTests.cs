using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.QuickPick;

namespace Nickelony.Toolkit.QuickPick.Files.Tests;

/// <summary>
/// Covers a host that takes the file list and no CodeKit package: the provider lists and opens a real file through the quick-pick contract,
/// and no assembly of the process belongs to a CodeKit package.
/// </summary>
/// <remarks>
/// This project references no CodeKit package, which <c>ProjectReferenceGuardTests</c> keeps, so a CodeKit assembly in the process means
/// that the file list reached one.
/// </remarks>
[TestClass]
public sealed class FileQuickPickHostTests
{
	[TestMethod]
	public void ListAndAccept_ARealFolderWithTheDefaultWatchers_RunsWithNoCodeKitAssemblyLoaded()
	{
		using var folder = new TemporaryDirectory("quickpick-files-host-");

		string file = Path.Combine(folder.Path, "notes.txt");

		File.WriteAllText(file, "text");

		List<string> opened = [];

		using var provider = new FileQuickPickProvider(
			[folder.Path],
			LocalPathComparisonPolicy.ForCurrentPlatform,

			openFileAsync: (request, _) =>
			{
				opened.Add(request.DocumentId);
				return Task.CompletedTask;
			}
		);

		using var host = new QuickPickTestHost(provider);

		host.Open();

		Assert.AreSequenceEqual(["--file results--", "notes.txt"], host.RowTexts);

		Assert.IsTrue(host.Accept());
		Assert.AreSequenceEqual([file], opened);

		string[] loaded = [.. AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetName().Name!).Order(StringComparer.Ordinal)];

		Assert.Contains("Nickelony.Toolkit.QuickPick.Files", loaded, "The file list is not loaded, so the check proves nothing.");

		string[] codeKit = [.. loaded.Where(name => name.StartsWith("Nickelony.CodeKit", StringComparison.Ordinal))];

		Assert.IsEmpty(codeKit, "The file list loaded a CodeKit assembly: " + string.Join(", ", codeKit));
	}
}
