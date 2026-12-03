using System.ComponentModel;
using System.Text.Json.Serialization;

namespace Nickelony.Toolkit.EditorGroups;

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
	public string? ActiveDocumentUri { get; init; }

	/// <summary>
	/// The documents of the group's tabs from the one shown most recently to the one shown least recently,
	/// or <see langword="null"/> for strip order.
	/// </summary>
	public IReadOnlyList<string>? RecentDocumentUris { get; init; }

	/// <summary>
	/// The former name of <see cref="ActiveDocumentUri"/>, which a layout file saved before the rename still holds;
	/// <see cref="EditorLayout.Restore"/> reads it whenever it is present.
	/// A save never writes it.
	/// </summary>
	[EditorBrowsable(EditorBrowsableState.Never)]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? ActiveDocument { get; init; }

	/// <summary>
	/// The former name of <see cref="RecentDocumentUris"/>, which a layout file saved before the rename still holds;
	/// <see cref="EditorLayout.Restore"/> reads it whenever it is present.
	/// A save never writes it.
	/// </summary>
	[EditorBrowsable(EditorBrowsableState.Never)]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public IReadOnlyList<string>? RecentDocuments { get; init; }

	// What a restore reads: the one that a file saved under the former name holds, or else the document that the group showed.
	internal string? ReadActiveDocumentUri() => ActiveDocument ?? ActiveDocumentUri;

	// What a restore reads: the ones that a file saved under the former name holds, or else the documents by recent use.
	internal IReadOnlyList<string>? ReadRecentDocumentUris() => RecentDocuments ?? RecentDocumentUris;
}
