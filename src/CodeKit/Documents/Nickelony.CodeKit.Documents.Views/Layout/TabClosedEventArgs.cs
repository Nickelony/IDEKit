namespace Nickelony.CodeKit.Documents.Views.Layout;

/// <summary>Carries a tab that left the layout.</summary>
public sealed class TabClosedEventArgs : EventArgs
{
	internal TabClosedEventArgs(EditorTab tab, bool isLastTabOfDocument)
	{
		Tab = tab;
		IsLastTabOfDocument = isLastTabOfDocument;
	}

	/// <summary>The tab that closed, whose <see cref="EditorTab.Tag"/> the host disposes or detaches.</summary>
	public EditorTab Tab { get; }

	/// <summary>
	/// Whether no other tab of any group shows the document of <see cref="Tab"/>, so the host may release the document.
	/// </summary>
	public bool IsLastTabOfDocument { get; }
}
