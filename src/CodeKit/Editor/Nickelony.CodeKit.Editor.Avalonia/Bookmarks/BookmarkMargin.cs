using Avalonia;
using Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.LineStatus;

namespace Nickelony.CodeKit.Editor.Avalonia.Bookmarks;

/// <include file="../../../../../shared/docs/BookmarkMargin.xml" path="doc/members/member[@name='BookmarkMargin.Class']/*"/>
public partial class BookmarkMargin : LineStatusIconMarginBase
{
	private static readonly Geometry s_defaultIconGeometry = CreateIconGeometry();

	static BookmarkMargin() => IconGeometryProperty.OverrideDefaultValue<BookmarkMargin>(s_defaultIconGeometry);

	/// <include file="../../../../../shared/docs/BookmarkMargin.xml" path="doc/members/member[@name='DefaultIconGeometry']/*"/>
	/// <remarks>
	/// Avalonia cannot freeze a geometry, so the member returns a copy and the shared default cannot be mutated
	/// in place.
	/// </remarks>
	public static Geometry DefaultIconGeometry => s_defaultIconGeometry.Clone();

	private static StreamGeometry CreateIconGeometry()
	{
		var geometry = new StreamGeometry();

		using (StreamGeometryContext context = geometry.Open())
		{
			Point[] outline = GetIconOutline();

			context.BeginFigure(outline[0], true);

			foreach (Point vertex in outline.AsSpan(1))
				context.LineTo(vertex, true);

			context.EndFigure(true);
		}

		return geometry;
	}
}
