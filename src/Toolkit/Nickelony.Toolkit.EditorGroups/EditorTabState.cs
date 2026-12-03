using System.ComponentModel;
using System.Text.Json.Serialization;

namespace Nickelony.Toolkit.EditorGroups;

/// <summary>One tab in an <see cref="EditorGroupState"/>.</summary>
public sealed record EditorTabState
{
	/// <summary>
	/// The text of the <see cref="Nickelony.Toolkit.LocalPaths.DocumentUri"/> of the document that the tab showed.
	/// </summary>
	public string DocumentUri { get; init; } = string.Empty;

	/// <summary>
	/// The former name of <see cref="DocumentUri"/>, which a layout file saved before the rename still holds;
	/// <see cref="EditorLayout.Restore"/> reads it whenever it is present. A save never writes it.
	/// </summary>
	[EditorBrowsable(EditorBrowsableState.Never)]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? Document { get; init; }

	/// <summary>Whether the tab was pinned.</summary>
	public bool IsPinned { get; init; }

	/// <summary>Whether the tab was a preview tab.</summary>
	public bool IsPreview { get; init; }

	// What a restore reads: this tab, with the document of a file saved under the former name, when present, moved to DocumentUri.
	internal EditorTabState FoldLegacy() =>
		Document is { } legacy ? this with { DocumentUri = legacy, Document = null } : this;
}
