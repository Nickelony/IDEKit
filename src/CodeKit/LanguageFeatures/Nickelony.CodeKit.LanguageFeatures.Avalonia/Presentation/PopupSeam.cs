using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using AvaloniaEdit.Editing;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia;

/// <summary>
/// Gives the shared feature popup its Avalonia calls: the popup chrome, its placement and the events that close it.
/// </summary>
/// <remarks>
/// <para>
/// An Avalonia popup outside the logical tree takes no control themes, so a code block of the content,
/// which is an editor, would render as an empty frame; the popup therefore takes the text area as its logical parent.
/// Its window is opaque, so the frame draws no shadow that would need a transparent margin. The toolkit closes
/// the popup by itself when the text area leaves the visual tree, which the shared presenter counts as a close
/// on its own.
/// </para>
/// <para>
/// A text area that sits in a popup of its own has a popup root as its top level, which is never active, so the window
/// that counts is the one that hosts the popup chain.
/// </para>
/// </remarks>
internal static class PopupSeam
{
	/// <include file="../../../../../shared/docs/PopupSeam.xml" path="doc/members/member[@name='CreatePopup']/*"/>
	internal static Popup CreatePopup(TextArea textArea, Control frame)
	{
		var popup = new Popup
		{
			PlacementTarget = textArea,
			Placement = PlacementMode.BottomEdgeAlignedLeft,
			IsLightDismissEnabled = false,
			Child = frame,
		};

		((ISetLogicalParent)popup).SetParent(textArea);
		return popup;
	}

	/// <include file="../../../../../shared/docs/PopupSeam.xml" path="doc/members/member[@name='ReleasePopup']/*"/>
	internal static void ReleasePopup(Popup popup)
	{
		((ISetLogicalParent)popup).SetParent(null);
		popup.PlacementTarget = null;
	}

	/// <include file="../../../../../shared/docs/PopupSeam.xml" path="doc/members/member[@name='SetAnchor']/*"/>
	/// <remarks>
	/// Avalonia opens a popup at the top left corner of its target when the anchor shares no area with the target.
	/// An anchor on the bottom edge of the text area, such as the last line of a document scrolled to its end,
	/// would therefore open the popup over the text instead of below the line. The anchor moves to the nearest place
	/// inside the text area, which leaves the popup at the edge it belongs to, also when the line scrolls out of view.
	/// </remarks>
	internal static void SetAnchor(Popup popup, Rect anchor) =>
		popup.PlacementRect = popup.PlacementTarget is { } target ? KeepInside(anchor, target.Bounds.Size) : anchor;

	/// <include file="../../../../../shared/docs/PopupSeam.xml" path="doc/members/member[@name='IsWindowInactive']/*"/>
	internal static bool IsWindowInactive(TextArea textArea) => OwningWindow(textArea) is { IsActive: false };

	/// <include file="../../../../../shared/docs/PopupSeam.xml" path="doc/members/member[@name='SubscribePointerPress']/*"/>
	/// <remarks>
	/// The press is read in the tunnel stage, before the text area moves its caret, so a popup that closes on it never
	/// sees the caret move that the press causes.
	/// </remarks>
	internal static IDisposable SubscribePointerPress(TextArea textArea, Visual popupContent, Action pressed)
	{
		void PressHandler(object? sender, PointerPressedEventArgs e)
		{
			if (!IsInside(popupContent, e.Source))
				pressed();
		}

		textArea.AddHandler(InputElement.PointerPressedEvent, PressHandler, RoutingStrategies.Tunnel, handledEventsToo: true);

		return new ActionSubscription(() => textArea.RemoveHandler(InputElement.PointerPressedEvent, PressHandler));
	}

	/// <include file="../../../../../shared/docs/PopupSeam.xml" path="doc/members/member[@name='SubscribeClosing']/*"/>
	internal static IDisposable SubscribeClosing(TextArea textArea, Action close)
	{
		WindowBase? window = OwningWindow(textArea);

		void KeyHandler(object? sender, KeyEventArgs e)
		{
			if (e.Key != Key.Escape || e.Handled)
				return;

			e.Handled = true;
			close();
		}

		void FocusHandler(object? sender, AvaloniaPropertyChangedEventArgs e)
		{
			if (e.Property == InputElement.IsKeyboardFocusWithinProperty && e.NewValue is false)
				close();
		}

		void DeactivatedHandler(object? sender, EventArgs e) => close();

		textArea.AddHandler(InputElement.KeyDownEvent, KeyHandler, RoutingStrategies.Tunnel);
		textArea.PropertyChanged += FocusHandler;

		if (window is not null)
			window.Deactivated += DeactivatedHandler;

		return new ActionSubscription(() =>
		{
			textArea.RemoveHandler(InputElement.KeyDownEvent, KeyHandler);
			textArea.PropertyChanged -= FocusHandler;

			if (window is not null)
				window.Deactivated -= DeactivatedHandler;
		});
	}

	// A press in a popup can route to the text area it belongs to, so the source is walked up to the content of the popup.
	private static bool IsInside(Visual container, object? source)
	{
		for (var current = source as Visual; current is not null; current = current.GetVisualParent())
		{
			if (ReferenceEquals(current, container))
				return true;
		}

		return false;
	}

	private static Rect KeepInside(Rect anchor, Size bounds)
	{
		double x = Math.Clamp(anchor.X, 0.0, Math.Max(0.0, bounds.Width - anchor.Width));
		double y = Math.Clamp(anchor.Y, 0.0, Math.Max(0.0, bounds.Height - anchor.Height));

		return new Rect(x, y, width: anchor.Width, height: anchor.Height);
	}

	// The window whose activation counts for the text area: its own top level, or, for a text area inside a popup, the top level that hosts
	// the popup, followed up the chain of nested popups.
	internal static WindowBase? OwningWindow(TextArea textArea)
	{
		var topLevel = TopLevel.GetTopLevel(textArea);

		// A popup root takes the popup that opened it as its logical parent, and that popup sits in the tree of the top level that hosts it.
		while (topLevel is PopupRoot { Parent: Visual popup } && TopLevel.GetTopLevel(popup) is { } hostTopLevel && hostTopLevel != topLevel)
			topLevel = hostTopLevel;

		return topLevel as WindowBase;
	}
}
