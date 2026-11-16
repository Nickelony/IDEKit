using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;

namespace Nickelony.CodeKit.Editor.Wpf.CharacterMarks;

/// <summary>
/// Gives the tooltip presenter of the character marks its WPF calls: the pointer subscription on a text view
/// and the tooltip.
/// </summary>
/// <remarks>
/// The tooltip is a <see cref="ToolTip"/> that opens at the pointer, which the platform styles, so a host's tooltip
/// look applies.
/// </remarks>
internal static class CharacterMarkSeam
{
	/// <include file="../../../../../shared/docs/CharacterMarkSeam.xml" path="doc/members/member[@name='SubscribePointer']/*"/>
	internal static IDisposable SubscribePointer(TextView textView, Action<Point> moved, Action left)
	{
		void MovedHandler(object sender, MouseEventArgs e) => moved(e.GetPosition(textView));
		void LeftHandler(object sender, MouseEventArgs e) => left();

		var movedRoutedHandler = new MouseEventHandler(MovedHandler);

		textView.AddHandler(UIElement.PreviewMouseMoveEvent, movedRoutedHandler, handledEventsToo: true);
		textView.MouseLeave += LeftHandler;

		return new ActionSubscription(() =>
		{
			textView.RemoveHandler(UIElement.PreviewMouseMoveEvent, movedRoutedHandler);
			textView.MouseLeave -= LeftHandler;
		});
	}

	/// <include file="../../../../../shared/docs/CharacterMarkSeam.xml" path="doc/members/member[@name='ShowTooltip']/*"/>
	internal static IDisposable ShowTooltip(TextView textView, string text)
	{
		var tooltip = new ToolTip
		{
			Content = text,
			PlacementTarget = textView,
			Placement = PlacementMode.Mouse,
			IsOpen = true,
		};

		return new ActionSubscription(() => tooltip.IsOpen = false);
	}
}
