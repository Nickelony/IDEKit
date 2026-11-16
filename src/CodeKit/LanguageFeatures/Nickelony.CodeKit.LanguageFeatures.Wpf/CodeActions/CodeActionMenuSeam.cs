using System.Diagnostics.CodeAnalysis;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.CodeActions;

/// <summary>Applies placement, visibility, and focus handling to a code-action menu through the WPF members.</summary>
/// <remarks>
/// The menu model is the one spot where the engines disagree on shape. WPF places a context menu at a relative point
/// and closes it through the <c>StaysOpen</c> flag, while Avalonia anchors a top-left point through the shared popup
/// properties and light-dismisses it.
/// </remarks>
internal static class CodeActionMenuSeam
{
	/// <include file="../../../../../shared/docs/CodeActionMenuSeam.xml" path="doc/members/member[@name='ApplyStyle']/*"/>
	/// <remarks>
	/// A style of this assembly never reaches a platform type by itself, so the menu takes the keyed style
	/// by resource reference.
	/// </remarks>
	internal static void ApplyStyle(ContextMenu menu) =>
		menu.SetResourceReference(FrameworkElement.StyleProperty, LanguageFeaturesResourceKeys.CodeActionPresenterMenuStyle);

	/// <include file="../../../../../shared/docs/CodeActionMenuSeam.xml" path="doc/members/member[@name='ApplyPlacement']/*"/>
	internal static void ApplyPlacement(ContextMenu menu, UIElement placementTarget, Point anchor)
	{
		menu.PlacementTarget = placementTarget;
		menu.Placement = PlacementMode.RelativePoint;
		menu.HorizontalOffset = anchor.X;
		menu.VerticalOffset = anchor.Y;
		menu.StaysOpen = false;
	}

	/// <summary>Opens the menu.</summary>
	/// <param name="menu">The menu to open.</param>
	/// <param name="placementTarget">
	/// The element the menu is placed against; the WPF menu is already positioned, so the argument is unused.
	/// </param>
	/// <remarks>
	/// Placement must already be applied by <see cref="ApplyPlacement"/>.
	/// </remarks>
	[SuppressMessage(
		"Style",
		"IDE0060:Remove unused parameter",
		Justification = "The shared presenter calls the seam with one signature, and the Avalonia twin uses the parameter."
	)]
	internal static void Open(ContextMenu menu, UIElement placementTarget) => menu.IsOpen = true;

	/// <include file="../../../../../shared/docs/CodeActionMenuSeam.xml" path="doc/members/member[@name='FocusFirstItem']/*"/>
	/// <remarks>
	/// The WPF context menu focuses its first item when it opens, so the member has nothing to do.
	/// </remarks>
	[SuppressMessage(
		"Style",
		"IDE0060:Remove unused parameter",
		Justification = "The shared presenter calls the seam with one signature, and the Avalonia twin uses the parameter."
	)]
	internal static void FocusFirstItem(ContextMenu menu) { }

	/// <include file="../../../../../shared/docs/CodeActionMenuSeam.xml" path="doc/members/member[@name='GetCurrentItem']/*"/>
	/// <remarks>
	/// The focused item is the one the keyboard moved to, and the highlighted one is the one the pointer is over.
	/// </remarks>
	[SuppressMessage(
		"Style",
		"IDE0060:Remove unused parameter",
		Justification = "The shared presenter calls the seam with one signature, and the Avalonia twin uses the parameter."
	)]
	internal static MenuItem? GetCurrentItem(ContextMenu menu, IReadOnlyList<MenuItem> items)
	{
		foreach (MenuItem item in items)
		{
			if (item.IsKeyboardFocusWithin)
				return item;
		}

		foreach (MenuItem item in items)
		{
			if (item.IsHighlighted)
				return item;
		}

		return null;
	}

	/// <include file="../../../../../shared/docs/CodeActionMenuSeam.xml" path="doc/members/member[@name='FocusItem']/*"/>
	/// <remarks>
	/// An item that the menu received in the same call has no container in the visual
	/// tree until the menu lays out, so the menu lays out first and the focus is retried once the dispatcher is loaded
	/// when the item still refuses it.
	/// </remarks>
	internal static void FocusItem(ContextMenu menu, MenuItem item)
	{
		menu.UpdateLayout();

		if (item.Focus())
			return;

		Action focusWhenLoaded = () =>
		{
			if (menu.IsOpen)
				_ = item.Focus();
		};

		_ = menu.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, focusWhenLoaded);
	}

	/// <include file="../../../../../shared/docs/CodeActionMenuSeam.xml" path="doc/members/member[@name='Close']/*"/>
	internal static void Close(ContextMenu menu) => menu.IsOpen = false;

	/// <summary>Returns the element that currently holds keyboard focus, if any.</summary>
	/// <param name="textArea">
	/// The text area the menu belongs to; the WPF focus source is process-wide, so the argument is unused.
	/// </param>
	/// <returns>The focused element, or <see langword="null"/> when nothing is focused.</returns>
	[SuppressMessage(
		"Style",
		"IDE0060:Remove unused parameter",
		Justification = "The shared presenter calls the seam with one signature, and the Avalonia twin uses the parameter."
	)]
	internal static IInputElement? GetFocusedElement(TextArea textArea) => Keyboard.FocusedElement;

	/// <include file="../../../../../shared/docs/CodeActionMenuSeam.xml" path="doc/members/member[@name='CanOpenMenu']/*"/>
	internal static bool CanOpenMenu(TextArea textArea) => PresentationSource.FromVisual(textArea) is not null;

	/// <include file="../../../../../shared/docs/CodeActionMenuSeam.xml" path="doc/members/member[@name='TryTranslatePoint']/*"/>
	internal static bool TryTranslatePoint(UIElement source, Point point, UIElement target, out Point translated)
	{
		translated = source.TranslatePoint(point, target);
		return true;
	}

	/// <include file="../../../../../shared/docs/CodeActionMenuSeam.xml" path="doc/members/member[@name='GetTextViewOrigin']/*"/>
	internal static Point GetTextViewOrigin(TextArea textArea) => textArea.TextView.TranslatePoint(new Point(0.0, 0.0), textArea);

	/// <include file="../../../../../shared/docs/CodeActionMenuSeam.xml" path="doc/members/member[@name='TryFocus']/*"/>
	internal static bool TryFocus(object? element)
	{
		if (element is UIElement uiElement && uiElement.IsVisible && uiElement.IsEnabled && uiElement.Focusable)
			return ReferenceEquals(Keyboard.Focus(uiElement), uiElement);

		return false;
	}
}
