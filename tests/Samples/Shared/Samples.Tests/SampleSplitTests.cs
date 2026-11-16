using System.IO;
using Nickelony.CodeKit.Documents.Views.Layout;

#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers the second views of a document: the group they sit in while the document is renamed, and the groups
/// a split makes.
/// </summary>
[STATestClass]
public sealed class SampleSplitTests
{
	[TestMethod]
	public async Task RenamingADocumentWithASplit_NeverTakesTheSplitOutOfItsGroup()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane first = await workbench.Tabs.OpenAsync(Path.Combine(directory.Path, "README.md"));
				SamplePane split = (await workbench.Tabs.SplitAsync(first))!;

				EditorGroup splitGroup = workbench.Tabs.TabOf(split)!.Group!;

				var groups = new List<bool>();

				// The panes follow the new path one after the other, and a tab that leaves its group in between can come back blank, because a
				// toolkit may show the content of a tab in one parent only.
				workbench.Tabs.TabsChanged += (_, _) => groups.Add(workbench.Tabs.TabOf(split)?.Group == splitGroup);

				await workbench.Entries.RenameEntryAsync(first.FilePath, "NOTES.md");

				for (int attempt = 0; attempt < 400 && split.FilePath != Path.Combine(directory.Path, "NOTES.md"); attempt++)
					await Task.Delay(25);

				Assert.AreEqual(Path.Combine(directory.Path, "NOTES.md"), split.FilePath);
				Assert.AreEqual(Path.Combine(directory.Path, "NOTES.md"), first.FilePath);
				Assert.IsNotEmpty(groups);
				Assert.IsTrue(groups.All(inItsGroup => inItsGroup), "The split left its group during the rename.");
				Assert.AreSame(splitGroup, workbench.Tabs.TabOf(split)!.Group);
				Assert.AreEqual(Path.Combine(directory.Path, "NOTES.md"), SampleDocuments.PathOf(workbench.Tabs.TabOf(split)!.DocumentUri));
			}
		);
	}
}
