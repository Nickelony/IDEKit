namespace Nickelony.CodeKit.Editor.Bookmarks;

/// <summary>Adds or removes the bookmark that a click on a bookmark margin asks for.</summary>
/// <remarks>
/// A render-only host implements <see cref="ToggleBookmark"/> as a no-op.
/// </remarks>
public interface IBookmarkToggler
{
	/// <summary>Adds or removes the bookmark on the line containing the specified offset.</summary>
	/// <param name="documentOffset">
	/// The zero-based document offset that locates the line. Values outside the document are clamped.
	/// </param>
	void ToggleBookmark(int documentOffset);
}
