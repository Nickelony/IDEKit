using System.Diagnostics.CodeAnalysis;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Threading;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.FuzzyMatching;

namespace Nickelony.Toolkit.QuickPick.Wpf;

/// <summary>Gives the shared quick-pick presenter its WPF calls: the popup, the subscriptions, and the focus.</summary>
/// <remarks>
/// <para>
/// A WPF popup is a topmost window of its own. The popup stays out of the logical tree of the host, and it learns
/// of the deactivation of the host window only through the window's event. The two toolkit packages declare
/// the same members, so the shared presenter reads one set of names.
/// </para>
/// <para>
/// A host that no WPF <see cref="Window"/> owns, such as an <c>ElementHost</c>, has no window
/// to report its deactivation. The loss of the keyboard focus still dismisses the popup there.
/// </para>
/// </remarks>
internal static class QuickPickSeam
{
	private const string HostParameterJustification = "The shared presenter calls this member with one signature in both toolkit packages.";

	/// <include file="../../../../shared/docs/QuickPickSeam.xml" path="doc/members/member[@name='CreatePopup']/*"/>
	/// <remarks>
	/// The theme of the box gives it a margin that holds its shadow, because a transparent popup draws
	/// nothing outside its child.
	/// </remarks>
	internal static Popup CreatePopup(UIElement placementTarget, QuickPickBox box)
	{
		var popup = new Popup
		{
			PlacementTarget = placementTarget,
			Placement = PlacementMode.Custom,
			StaysOpen = false,
			AllowsTransparency = true,
			PopupAnimation = PopupAnimation.None,
			Child = box,
		};

		// The box is centered on the host. WPF adds the offsets of the popup to the point of a custom placement and reports a popup size without the
		// margin of the box, so the callback takes that margin off on both axes, which puts the frame of the box itself at the offset.
		popup.CustomPopupPlacementCallback = (popupSize, targetSize, _) =>
			[
				new CustomPopupPlacement(
					new Point(((targetSize.Width - popupSize.Width) / 2.0) - box.Margin.Left, -box.Margin.Top),
					PopupPrimaryAxis.None
				),
			];

		return popup;
	}

	/// <include file="../../../../shared/docs/QuickPickSeam.xml" path="doc/members/member[@name='SetTopOffset']/*"/>
	internal static void SetTopOffset(Popup popup, double offset) => popup.VerticalOffset = offset;

	/// <include file="../../../../shared/docs/QuickPickSeam.xml" path="doc/members/member[@name='ReleasePopup']/*"/>
	/// <remarks>
	/// A popup without a parent registers with its placement target, which then holds it, so clearing the target
	/// releases that registration.
	/// </remarks>
	internal static void ReleasePopup(Popup popup) => popup.PlacementTarget = null;

	/// <include file="../../../../shared/docs/QuickPickSeam.xml" path="doc/members/member[@name='SetRuns']/*"/>
	internal static void SetRuns(TextBlock textBlock, IReadOnlyList<HighlightRun> runs)
	{
		textBlock.Inlines.Clear();

		foreach ((string text, bool isHighlighted) in runs)
			textBlock.Inlines.Add(isHighlighted ? new Run(text) { FontWeight = FontWeights.Bold } : new Run(text));
	}

	/// <include file="../../../../shared/docs/QuickPickSeam.xml" path="doc/members/member[@name='ScrollIntoView']/*"/>
	internal static void ScrollIntoView(ListBox list, int index)
	{
		if (index >= 0 && index < list.Items.Count)
			list.ScrollIntoView(list.Items[index]);
	}

	/// <include file="../../../../shared/docs/QuickPickSeam.xml" path="doc/members/member[@name='GetWidth']/*"/>
	internal static double GetWidth(UIElement host) => host is FrameworkElement element ? element.ActualWidth : 0.0;

	/// <include file="../../../../shared/docs/QuickPickSeam.xml" path="doc/members/member[@name='FocusInput']/*"/>
	/// <remarks>
	/// The popup window exists once the popup opens, but the keyboard focus can move into it only after its content
	/// is laid out, so the focus is requested at input priority.
	/// </remarks>
	internal static void FocusInput(TextBox input)
	{
		input.Dispatcher.BeginInvoke(
			DispatcherPriority.Input,

			() =>
			{
				if (input.IsVisible)
				{
					input.Focus();
					Keyboard.Focus(input);
				}
			}
		);
	}

	/// <include file="../../../../shared/docs/QuickPickSeam.xml" path="doc/members/member[@name='GetFocusedElement']/*"/>
	[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = HostParameterJustification)]
	internal static object? GetFocusedElement(UIElement host) => Keyboard.FocusedElement;

	/// <include file="../../../../shared/docs/QuickPickSeam.xml" path="doc/members/member[@name='RestoreFocus']/*"/>
	[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = HostParameterJustification)]
	internal static void RestoreFocus(object? element, UIElement host)
	{
		if (element is UIElement { IsVisible: true, IsEnabled: true, Focusable: true } target)
			Keyboard.Focus(target);
	}

	/// <summary>Tells whether the held modifiers ask to open the item to the side, which is Ctrl.</summary>
	/// <param name="modifiers">The modifiers held for the key press or the click.</param>
	/// <returns><see langword="true"/> when Ctrl is held.</returns>
	internal static bool OpenToSide(ModifierKeys modifiers) => modifiers.HasFlag(ModifierKeys.Control);

	/// <include file="../../../../shared/docs/QuickPickSeam.xml" path="doc/members/member[@name='SubscribeInput']/*"/>
	internal static IDisposable SubscribeInput(
		TextBox input,
		ListBox list,
		Func<Key, bool, bool> keyDown,
		Action textChanged,
		Action<int, bool> rowClicked
	)
	{
		void KeyHandler(object sender, KeyEventArgs e)
		{
			if (keyDown(e.Key, OpenToSide(e.KeyboardDevice.Modifiers)))
				e.Handled = true;
		}

		void TextHandler(object sender, TextChangedEventArgs e) => textChanged();

		// A press on a row is handled so the list does not select it, and its release accepts the item.
		void PressHandler(object sender, MouseButtonEventArgs e)
		{
			if (RowContainerOf(list, e.OriginalSource) is not null)
				e.Handled = true;
		}

		void ReleaseHandler(object sender, MouseButtonEventArgs e)
		{
			if (RowContainerOf(list, e.OriginalSource) is { } container)
			{
				e.Handled = true;
				rowClicked(list.ItemContainerGenerator.IndexFromContainer(container), OpenToSide(Keyboard.Modifiers));
			}
		}

		input.PreviewKeyDown += KeyHandler;
		input.TextChanged += TextHandler;
		list.PreviewMouseLeftButtonDown += PressHandler;
		list.PreviewMouseLeftButtonUp += ReleaseHandler;

		return new ActionSubscription(() =>
		{
			input.PreviewKeyDown -= KeyHandler;
			input.TextChanged -= TextHandler;
			list.PreviewMouseLeftButtonDown -= PressHandler;
			list.PreviewMouseLeftButtonUp -= ReleaseHandler;
		});
	}

	/// <include file="../../../../shared/docs/QuickPickSeam.xml" path="doc/members/member[@name='SubscribeDismissal']/*"/>
	/// <remarks>
	/// The keyboard focus leaving the popup dismisses it too, which covers a click on another control of the host.
	/// The subscription starts before the focus enters the popup, and a focus that never entered raises nothing.
	/// </remarks>
	internal static IDisposable SubscribeDismissal(UIElement host, Popup popup, Action dismiss)
	{
		var window = Window.GetWindow(host);
		UIElement? frame = popup.Child;

		void ClosedHandler(object? sender, EventArgs e) => dismiss();

		void FocusHandler(object sender, DependencyPropertyChangedEventArgs e)
		{
			if (e.NewValue is false)
				dismiss();
		}

		popup.Closed += ClosedHandler;

		if (window is not null)
			window.Deactivated += ClosedHandler;

		if (frame is not null)
			frame.IsKeyboardFocusWithinChanged += FocusHandler;

		return new ActionSubscription(() =>
		{
			popup.Closed -= ClosedHandler;

			if (window is not null)
				window.Deactivated -= ClosedHandler;

			if (frame is not null)
				frame.IsKeyboardFocusWithinChanged -= FocusHandler;
		});
	}

	private static ListBoxItem? RowContainerOf(ListBox list, object originalSource) =>
		originalSource is DependencyObject source ? ItemsControl.ContainerFromElement(list, source) as ListBoxItem : null;
}
