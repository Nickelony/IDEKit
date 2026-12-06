using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.FuzzyMatching;

namespace Nickelony.Toolkit.QuickPick.Avalonia;

/// <summary>
/// Gives the shared quick-pick presenter its Avalonia calls: the popup, the subscriptions, and the focus.
/// </summary>
/// <remarks>
/// An Avalonia popup outside the logical tree takes no control themes, so the box would render as an empty frame;
/// the popup therefore takes the host as its logical parent. The two toolkit packages declare the same members,
/// so the shared presenter reads one set of names.
/// </remarks>
internal static class QuickPickSeam
{
	private const string HostParameterJustification = "The shared presenter calls this member with one signature in both toolkit packages.";

	/// <include file="../../../../shared/docs/QuickPickSeam.xml" path="doc/members/member[@name='CreatePopup']/*"/>
	internal static Popup CreatePopup(Control placementTarget, QuickPickBox box)
	{
		var popup = new Popup
		{
			PlacementTarget = placementTarget,
			Placement = PlacementMode.AnchorAndGravity,
			PlacementAnchor = PopupAnchor.Top,
			PlacementGravity = PopupGravity.Bottom,
			IsLightDismissEnabled = true,
			Child = box,
		};

		((ISetLogicalParent)popup).SetParent(placementTarget);
		return popup;
	}

	/// <include file="../../../../shared/docs/QuickPickSeam.xml" path="doc/members/member[@name='SetTopOffset']/*"/>
	internal static void SetTopOffset(Popup popup, double offset) => popup.VerticalOffset = offset;

	/// <include file="../../../../shared/docs/QuickPickSeam.xml" path="doc/members/member[@name='ReleasePopup']/*"/>
	internal static void ReleasePopup(Popup popup)
	{
		((ISetLogicalParent)popup).SetParent(null);
		popup.PlacementTarget = null;
	}

	/// <include file="../../../../shared/docs/QuickPickSeam.xml" path="doc/members/member[@name='SetRuns']/*"/>
	internal static void SetRuns(TextBlock textBlock, IReadOnlyList<HighlightRun> runs)
	{
		List<Inline> inlines = [];

		foreach ((string text, bool isHighlighted) in runs)
			inlines.Add(isHighlighted ? new Run(text) { FontWeight = FontWeight.Bold } : new Run(text));

		textBlock.Inlines = [.. inlines];
	}

	/// <include file="../../../../shared/docs/QuickPickSeam.xml" path="doc/members/member[@name='ScrollIntoView']/*"/>
	internal static void ScrollIntoView(ListBox list, int index) => list.ScrollIntoView(index);

	/// <include file="../../../../shared/docs/QuickPickSeam.xml" path="doc/members/member[@name='GetWidth']/*"/>
	internal static double GetWidth(Control host) => host.Bounds.Width;

	/// <include file="../../../../shared/docs/QuickPickSeam.xml" path="doc/members/member[@name='FocusInput']/*"/>
	/// <remarks>
	/// The popup content is laid out after the popup opens, so the focus is requested once the layout has run.
	/// </remarks>
	internal static void FocusInput(TextBox input)
	{
		Dispatcher.UIThread.Post(
			() =>
			{
				if (input.IsEffectivelyVisible)
					input.Focus();
			},

			DispatcherPriority.Loaded
		);
	}

	/// <include file="../../../../shared/docs/QuickPickSeam.xml" path="doc/members/member[@name='GetFocusedElement']/*"/>
	internal static object? GetFocusedElement(Control host) => TopLevel.GetTopLevel(host)?.FocusManager?.GetFocusedElement();

	/// <include file="../../../../shared/docs/QuickPickSeam.xml" path="doc/members/member[@name='RestoreFocus']/*"/>
	[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = HostParameterJustification)]
	internal static void RestoreFocus(object? element, Control host)
	{
		if (element is InputElement { IsVisible: true, IsEffectivelyEnabled: true, Focusable: true } target)
			target.Focus();
	}

	/// <summary>
	/// Tells whether the held modifiers ask to open the item to the side: Cmd on macOS, and Ctrl on any other system.
	/// </summary>
	/// <param name="modifiers">The modifiers held for the key press or the click.</param>
	/// <param name="isMacOS">Whether the host runs on macOS.</param>
	/// <returns><see langword="true"/> when the modifier of the system is held.</returns>
	internal static bool OpenToSide(KeyModifiers modifiers, bool isMacOS) => modifiers.HasFlag(isMacOS ? KeyModifiers.Meta : KeyModifiers.Control);

	/// <include file="../../../../shared/docs/QuickPickSeam.xml" path="doc/members/member[@name='SubscribeInput']/*"/>
	internal static IDisposable SubscribeInput(
		TextBox input,
		ListBox list,
		Func<Key, bool, bool> keyDown,
		Action textChanged,
		Action<int, bool> rowClicked
	)
	{
		void KeyHandler(object? sender, KeyEventArgs e)
		{
			if (keyDown(e.Key, OpenToSide(e.KeyModifiers, OperatingSystem.IsMacOS())))
				e.Handled = true;
		}

		void TextHandler(object? sender, TextChangedEventArgs e) => textChanged();

		// A press on a row is handled so the list neither selects the row nor takes the focus from the input, and its release accepts the item.
		void PressHandler(object? sender, PointerPressedEventArgs e)
		{
			if (RowContainerOf(e.Source) is not null)
				e.Handled = true;
		}

		void ReleaseHandler(object? sender, PointerReleasedEventArgs e)
		{
			if (e.InitialPressMouseButton == MouseButton.Left && RowContainerOf(e.Source) is { } container)
			{
				e.Handled = true;
				rowClicked(list.IndexFromContainer(container), OpenToSide(e.KeyModifiers, OperatingSystem.IsMacOS()));
			}
		}

		input.AddHandler(InputElement.KeyDownEvent, KeyHandler, RoutingStrategies.Tunnel);
		input.TextChanged += TextHandler;

		list.AddHandler(InputElement.PointerPressedEvent, PressHandler, RoutingStrategies.Tunnel);
		list.AddHandler(InputElement.PointerReleasedEvent, ReleaseHandler, RoutingStrategies.Tunnel);

		return new ActionSubscription(() =>
		{
			input.RemoveHandler(InputElement.KeyDownEvent, KeyHandler);
			input.TextChanged -= TextHandler;

			list.RemoveHandler(InputElement.PointerPressedEvent, PressHandler);
			list.RemoveHandler(InputElement.PointerReleasedEvent, ReleaseHandler);
		});
	}

	/// <include file="../../../../shared/docs/QuickPickSeam.xml" path="doc/members/member[@name='SubscribeDismissal']/*"/>
	/// <remarks>
	/// The keyboard focus leaving the popup dismisses it too, which covers a click on another control of the host.
	/// The subscription starts before the focus enters the popup, and a focus that never entered raises nothing.
	/// </remarks>
	internal static IDisposable SubscribeDismissal(Control host, Popup popup, Action dismiss)
	{
		var window = TopLevel.GetTopLevel(host) as WindowBase;
		Control? frame = popup.Child;

		void ClosedHandler(object? sender, EventArgs e) => dismiss();

		void FocusHandler(object? sender, AvaloniaPropertyChangedEventArgs e)
		{
			if (e.Property == InputElement.IsKeyboardFocusWithinProperty && e.NewValue is false)
				dismiss();
		}

		popup.Closed += ClosedHandler;

		if (window is not null)
			window.Deactivated += ClosedHandler;

		if (frame is not null)
			frame.PropertyChanged += FocusHandler;

		return new ActionSubscription(() =>
		{
			popup.Closed -= ClosedHandler;

			if (window is not null)
				window.Deactivated -= ClosedHandler;

			if (frame is not null)
				frame.PropertyChanged -= FocusHandler;
		});
	}

	private static ListBoxItem? RowContainerOf(object? source) =>
		source is Visual visual ? visual.GetSelfAndVisualAncestors().OfType<ListBoxItem>().FirstOrDefault() : null;
}
