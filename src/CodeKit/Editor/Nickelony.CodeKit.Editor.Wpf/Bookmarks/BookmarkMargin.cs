using System.Windows;
using System.Windows.Media;
using Nickelony.CodeKit.Editor.Wpf.LineStatus;

namespace Nickelony.CodeKit.Editor.Wpf.Bookmarks;

/// <include file="../../../../../shared/docs/BookmarkMargin.xml" path="doc/members/member[@name='BookmarkMargin.Class']/*"/>
public partial class BookmarkMargin : LineStatusIconMarginBase
{
	static BookmarkMargin()
	{
		IconGeometryProperty.OverrideMetadata(
			typeof(BookmarkMargin),
			new FrameworkPropertyMetadata(DefaultIconGeometry, FrameworkPropertyMetadataOptions.AffectsRender)
		);
	}

	/// <include file="../../../../../shared/docs/BookmarkMargin.xml" path="doc/members/member[@name='DefaultIconGeometry']/*"/>
	public static Geometry DefaultIconGeometry { get; } = CreateIconGeometry();

	private static StreamGeometry CreateIconGeometry()
	{
		var geometry = new StreamGeometry();

		using (StreamGeometryContext context = geometry.Open())
		{
			Point[] outline = GetIconOutline();

			context.BeginFigure(outline[0], true, true);

			foreach (Point vertex in outline.AsSpan(1))
				context.LineTo(vertex, true, false);
		}

		geometry.Freeze();
		return geometry;
	}
}
