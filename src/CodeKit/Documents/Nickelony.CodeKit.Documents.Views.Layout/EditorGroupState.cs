namespace Nickelony.CodeKit.Documents.Views.Layout;

/// <summary>The tabs of one group in an <see cref="EditorLayoutState"/>.</summary>
public sealed record EditorGroupState
{
	/// <summary>
	/// The <see cref="EditorGroup.Id"/> of the group, which an <see cref="EditorArrangementNode"/>
	/// of the same state names.
	/// </summary>
	public string Id { get; init; } = string.Empty;

	/// <summary>The tabs of the group in strip order.</summary>
	public IReadOnlyList<EditorTabState> Tabs { get; init; } = [];

	/// <summary>
	/// The document of the tab that the group showed, or <see langword="null"/> for the tab used most recently.
	/// </summary>
	public string? ActiveDocument { get; init; }

	/// <summary>
	/// The documents of the group's tabs from the one shown most recently to the one shown least recently,
	/// or <see langword="null"/> for strip order.
	/// </summary>
	public IReadOnlyList<string>? RecentDocuments { get; init; }
}
