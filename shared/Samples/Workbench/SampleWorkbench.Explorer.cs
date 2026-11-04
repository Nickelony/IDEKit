using System.IO;
using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.Samples;

// The file and folder operations of the explorer, which go through the document store so that the open tabs follow.
internal sealed partial class SampleWorkbench
{
	/// <summary>Creates an empty file in a folder and opens it.</summary>
	internal async Task CreateFileAsync(string folder, string name)
	{
		string path = Path.Combine(folder, name.Trim());

		if (File.Exists(path) || Directory.Exists(path))
		{
			Report($"{name} already exists");
			return;
		}

		// The store opens a missing file as a new document, and the save writes it.
		SamplePane pane = await OpenAsync(path);
		await SaveAsync(pane);
		Explorer.Refresh();
	}

	/// <summary>Creates a folder.</summary>
	internal void CreateFolder(string folder, string name)
	{
		Directory.CreateDirectory(Path.Combine(folder, name.Trim()));
		Explorer.Refresh();
	}

	/// <summary>Renames a file or a folder through the store, and the tabs of every document it renames follow it.</summary>
	internal async Task RenameEntryAsync(string path, string newName)
	{
		string newPath = Path.Combine(Path.GetDirectoryName(path) ?? Files.Root, newName.Trim());
		string outcome = Directory.Exists(path) ? await _documents.RenameFolderAsync(path, newPath) : await _documents.RenameFileAsync(path, newPath);

		Explorer.Refresh();
		Report($"Rename of {Path.GetFileName(path)}: {outcome}");
	}

	/// <summary>Moves a file or a folder into the trash through the store, and closes the tabs of every document it removes.</summary>
	internal async Task DeleteEntryAsync(string path)
	{
		string outcome = Directory.Exists(path) ? await _documents.DeleteFolderAsync(path) : await _documents.DeleteFileAsync(path);

		if (outcome == "Deleted")
		{
			// The coordinator closed and detached the view of every document the delete removed, so a tab whose view is not tracked has nothing to show.
			foreach (SamplePane pane in _panes.Where(pane => !_documents.IsViewAttached(pane.View)).ToList())
				RemovePane(pane);

			foreach (MarkdownPreviewView preview in _previews.Where(preview => !_documents.IsViewAttached(preview)).ToList())
				ClosePreview(preview);
		}

		Explorer.Refresh();
		Report($"Delete of {Path.GetFileName(path)}: {outcome}");
	}

	private static string TrashRootOf(SampleFiles files) =>
		Path.Combine(Path.GetDirectoryName(files.Root) ?? files.Root, $"{Path.GetFileName(files.Root)}.Trash");

	private string ActiveFolder() => ActivePane is { } pane ? Path.GetDirectoryName(pane.FilePath) ?? Files.Root : Files.Root;
}
