using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.QuickPick;

/// <summary>Describes one open tab of a host to the quick-pick modes that list files and tabs.</summary>
/// <remarks>
/// Two tabs can show one document, such as the views of a split, and then they share the <see cref="DocumentUri"/>
/// and differ in the title and the <see cref="Tag"/>.
/// </remarks>
public sealed record OpenTabDescriptor
{
	/// <summary>
	/// The icon key of an item whose document has unsaved changes, which a host maps to an image, such as a dot.
	/// </summary>
	public static string UnsavedIconKey => "unsaved";

	/// <param name="title">The text of the tab, which a mode that lists tabs shows as the label.</param>
	/// <param name="documentUri">
	/// The URI of the document the tab shows: the <c>file</c> URI of its file, or, for a document without a file,
	/// a URI of another scheme. A mode that lists files lists the tabs of <c>file</c> URIs only.
	/// </param>
	/// <param name="isUnsaved">Whether the document has changes that are not saved.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="title"/> or <paramref name="documentUri"/> is <see langword="null"/>.
	/// </exception>
	public OpenTabDescriptor(string title, DocumentUri documentUri, bool isUnsaved)
	{
		ArgumentNullException.ThrowIfNull(title);
		ArgumentNullException.ThrowIfNull(documentUri);

		Title = title;
		DocumentUri = documentUri;
		IsUnsaved = isUnsaved;
	}

	/// <summary>The text of the tab, which a mode that lists tabs shows as the label.</summary>
	public string Title { get; }

	/// <summary>The URI of the document the tab shows.</summary>
	/// <remarks>
	/// The folder that a list shows comes from its <see cref="LocalPaths.DocumentUri.LocalPath"/>, so a document
	/// without a file shows none.
	/// </remarks>
	public DocumentUri DocumentUri { get; }

	/// <summary>Whether the document has changes that are not saved.</summary>
	public bool IsUnsaved { get; }

	/// <summary>
	/// An object the host attaches to find the tab again when the user picks it; the quick pick never reads it.
	/// </summary>
	public object? Tag { get; init; }
}
