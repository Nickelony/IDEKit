using System.IO;
using Nickelony.Toolkit.Undo;

#if AVALONIA
namespace Nickelony.CodeKit.Documents.Views.Avalonia.Tests;

#else
namespace Nickelony.CodeKit.Documents.Views.Wpf.Tests;

#endif // AVALONIA

/// <summary>Covers what the history says about the file when a person types while the file is written.</summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class EditorUndoSavedPointTests
{
	public required TestContext TestContext { get; set; }

	/// <param name="isMerged">Whether the typing during the write extends the step of the typing before it.</param>
	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task TypingDuringASave_IsUnsaved(bool isMerged)
	{
		using var directory = new TemporaryFolder("undo-saved-");
		string path = Path.Combine(directory.Path, "a.txt");

		File.WriteAllText(path, "text ");

		await using EditorUndoTestHost host = new();

		EditorUndoTestHost.Pane pane = await host.OpenFileAsync(
			path,
			new EditorUndoRecorderOptions { TypingMergeWindow = isMerged ? TimeSpan.FromMinutes(1) : TimeSpan.Zero }
		);

		pane.Editor.Document.Insert(5, "a");
		host.Files.DuringWrite = () => pane.Editor.Document.Insert(6, "b");

		await host.SaveAsync(pane);

		Assert.AreEqual("text ab", pane.Editor.Text);
		Assert.AreEqual("text a", File.ReadAllText(path));
		Assert.IsTrue(pane.History.IsDirty, "The file does not hold what was typed meanwhile.");

		_ = await host.Histories.UndoAsync(pane.History, TestContext.CancellationToken);

		if (isMerged)
			Assert.IsTrue(pane.History.IsDirty, "One undo takes both characters back, and the file holds one.");

		await host.SaveAsync(pane);
		Assert.AreEqual(pane.Editor.Text, File.ReadAllText(path));
	}

	[TestMethod]
	public async Task ASaveThatNobodyInterrupts_IsTheSavedPoint()
	{
		using var directory = new TemporaryFolder("undo-saved-");
		string path = Path.Combine(directory.Path, "a.txt");

		File.WriteAllText(path, "text ");

		await using EditorUndoTestHost host = new();
		EditorUndoTestHost.Pane pane = await host.OpenFileAsync(path);

		pane.Editor.Document.Insert(5, "a");
		await host.SaveAsync(pane);

		Assert.IsFalse(pane.History.IsDirty);

		pane.Editor.Document.Insert(6, "b");
		Assert.IsTrue(pane.History.IsDirty);

		_ = await host.Histories.UndoAsync(pane.History, TestContext.CancellationToken);

		Assert.AreEqual("text a", pane.Editor.Text);
		Assert.IsFalse(pane.History.IsDirty);
	}
}
