namespace Nickelony.CodeKit.Documents.Views.Layout;

/// <summary>One tab in an <see cref="EditorGroupState"/>.</summary>
public sealed record EditorTabState
{
	/// <summary>
	/// The text of the <see cref="Nickelony.Toolkit.LocalPaths.DocumentUri"/> of the document that the tab showed.
	/// </summary>
	public string Document { get; init; } = string.Empty;

	/// <summary>Whether the tab was pinned.</summary>
	public bool IsPinned { get; init; }

	/// <summary>Whether the tab was a preview tab.</summary>
	public bool IsPreview { get; init; }
}
