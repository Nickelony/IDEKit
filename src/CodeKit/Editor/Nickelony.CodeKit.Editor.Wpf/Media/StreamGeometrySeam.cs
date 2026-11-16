using System.Windows;
using System.Windows.Media;

namespace Nickelony.CodeKit.Editor.Wpf.Media;

/// <summary>Gives the shared drawing code its WPF stream-geometry calls.</summary>
/// <remarks>
/// The shared drawing code is binding source, and the stream-geometry context is the spot where the engines
/// disagree on shape: WPF takes the closed and smooth-join flags on the figure and line calls, completes the figure
/// when the context is disposed, and freezes a finished geometry.
/// </remarks>
internal static class StreamGeometrySeam
{
	/// <include file="../../../../../shared/docs/StreamGeometrySeam.xml" path="doc/members/member[@name='Freeze']/*"/>
	internal static void Freeze(StreamGeometry geometry) => geometry.Freeze();

	/// <include file="../../../../../shared/docs/StreamGeometrySeam.xml" path="doc/members/member[@name='BeginFigure']/*"/>
	internal static void BeginFigure(StreamGeometryContext context, Point start) => context.BeginFigure(start, false, false);

	/// <include file="../../../../../shared/docs/StreamGeometrySeam.xml" path="doc/members/member[@name='LineTo']/*"/>
	internal static void LineTo(StreamGeometryContext context, Point point) => context.LineTo(point, true, false);

	/// <include file="../../../../../shared/docs/StreamGeometrySeam.xml" path="doc/members/member[@name='EndFigure']/*"/>
	/// <remarks>
	/// Does nothing, because the figure completes when the context is disposed.
	/// </remarks>
	internal static void EndFigure(StreamGeometryContext context) => _ = context;
}
