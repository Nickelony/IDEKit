using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Diagnostics;
using Avalonia.Input;
using Avalonia.Interactivity;
using AvaloniaEdit.Rendering;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;

namespace Nickelony.CodeKit.Editor.Avalonia.CharacterMarks;

/// <summary>
/// Gives the tooltip presenter of the character marks its Avalonia calls: the pointer subscription on a text view
/// and the tooltip.
/// </summary>
/// <remarks>
/// The tooltip is the attached tooltip of the text view, which opens at the pointer and which the theme styles,
/// so a host's tooltip look applies.
/// </remarks>
internal static class CharacterMarkSeam
{
	/// <include file="../../../../../shared/docs/CharacterMarkSeam.xml" path="doc/members/member[@name='SubscribePointer']/*"/>
	internal static IDisposable SubscribePointer(TextView textView, Action<Point> moved, Action left)
	{
		void MovedHandler(object? sender, PointerEventArgs e) => moved(e.GetPosition(textView));
		void LeftHandler(object? sender, PointerEventArgs e) => left();

		textView.AddHandler(
			routedEvent: InputElement.PointerMovedEvent,
			handler: MovedHandler,
			routes: RoutingStrategies.Tunnel | RoutingStrategies.Bubble,
			handledEventsToo: true
		);

		textView.PointerExited += LeftHandler;

		return new ActionSubscription(() =>
		{
			textView.RemoveHandler(InputElement.PointerMovedEvent, MovedHandler);
			textView.PointerExited -= LeftHandler;
		});
	}

	/// <include file="../../../../../shared/docs/CharacterMarkSeam.xml" path="doc/members/member[@name='ShowTooltip']/*"/>
	internal static IDisposable ShowTooltip(TextView textView, string text)
	{
		// The tooltip borrows three properties of the text view, so the host's own tip, placement and delay come back when it closes.
		Action[] restore =
		[
			KeepValue(textView, ToolTip.TipProperty),
			KeepValue(textView, ToolTip.PlacementProperty),
			KeepValue(textView, ToolTip.ShowDelayProperty),
		];

		ToolTip.SetTip(textView, text);
		ToolTip.SetPlacement(textView, PlacementMode.Pointer);
		ToolTip.SetShowDelay(textView, 0);
		ToolTip.SetIsOpen(textView, true);

		return new ActionSubscription(() =>
		{
			ToolTip.SetIsOpen(textView, false);

			foreach (Action put in restore)
				put();
		});
	}

	// A value that a style set comes back through the style, so the restore pins only a value that the host set locally.
	private static Action KeepValue<T>(TextView textView, StyledProperty<T> property)
	{
		Optional<T> local = textView.GetBaseValue(property);

		return local.HasValue && textView.GetDiagnostic(property).Priority == BindingPriority.LocalValue
			? () => textView.SetValue(property, local.Value)
			: () => textView.ClearValue(property);
	}
}
