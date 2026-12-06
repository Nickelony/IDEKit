namespace Nickelony.CodeKit.Editor.Bookmarks;

/// <summary>Adds or removes the bookmark that a click on a bookmark margin asks for.</summary>
/// <remarks>
/// A render-only host implements <see cref="ToggleBookmark"/> as a no-op.
/// Members added after 1.0 arrive as default interface members, so an implementation keeps compiling.
/// </remarks>
public interface IBookmarkToggler
{
	/// <summary>Adds or removes the bookmark on the line containing the specified offset.</summary>
	/// <param name="offset">
	/// The zero-based document offset that locates the line. Values outside the document are clamped.
	/// </param>
	void ToggleBookmark(int offset);
}
