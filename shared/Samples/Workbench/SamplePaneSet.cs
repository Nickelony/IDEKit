using System.Collections;
using System.IO;

namespace Nickelony.Samples;

/// <summary>The open editor panes, in the order they opened, with the lookups that read them.</summary>
/// <remarks>
/// The tabs add and remove the panes. The language servers and the project check read the set, so neither of them needs the tabs,
/// which depend on both.
/// </remarks>
internal sealed class SamplePaneSet : IReadOnlyList<SamplePane>
{
	private readonly List<SamplePane> _panes = [];

	public int Count => _panes.Count;

	public SamplePane this[int index] => _panes[index];

	public IEnumerator<SamplePane> GetEnumerator() => _panes.GetEnumerator();

	IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

	/// <summary>Returns the pane that shows a file, or <see langword="null"/> when no tab does.</summary>
	internal SamplePane? Find(string documentId) => _panes.FirstOrDefault(pane => SampleDocuments.PathComparer.Equals(pane.FilePath, documentId));

	/// <summary>Returns every pane that shows a file.</summary>
	internal IEnumerable<SamplePane> Showing(string path) => _panes.Where(pane => SampleDocuments.PathComparer.Equals(pane.FilePath, path));

	// A tab shows its editor text, which can be ahead of the file; a file without a tab is read from disk.
	internal string? ReadText(string path)
	{
		if (Find(path) is { } pane)
			return pane.Editor.Text;

		try
		{
			return File.Exists(path) ? File.ReadAllText(path) : null;
		}
		catch (IOException)
		{
			return null;
		}
	}

	// An editor allows its text only on the UI thread, which the project check's hook runs on, so the check reads the text of each open
	// editor of a covered file from here and the files on disk by itself.
	internal Dictionary<string, string> CaptureEditorTexts()
	{
		var texts = new Dictionary<string, string>(SampleDocuments.PathComparer);

		foreach (SamplePane pane in _panes.Where(pane => SampleProjectDiagnostics.Covers(pane.FilePath)))
			texts.TryAdd(pane.FilePath, pane.Editor.Text);

		return texts;
	}

	internal void Add(SamplePane pane) => _panes.Add(pane);

	internal void InsertAfter(SamplePane existing, SamplePane pane) => _panes.Insert(_panes.IndexOf(existing) + 1, pane);

	internal int IndexOf(SamplePane pane) => _panes.IndexOf(pane);

	internal void RemoveAt(int index) => _panes.RemoveAt(index);
}
