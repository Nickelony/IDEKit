using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

/// <summary>
/// Provides the Avalonia half of the helpers that the shared hover tests use to read and activate the quick-fix row.
/// </summary>
internal static class HoverQuickFixTestHelpers
{
	/// <summary>
	/// Reads the text that the popup announces for its content, which includes the row once it joined.
	/// </summary>
	/// <param name="content">The content of the popup.</param>
	/// <returns>The text of the content.</returns>
	internal static string TextOf(object? content) => AutomationText.Of(content);

	/// <summary>Activates the link of the quick-fix row the way assistive technology invokes it.</summary>
	/// <param name="content">The content of the popup, which holds the link.</param>
	internal static void ActivateRow(object? content)
	{
		(
			(IInvokeProvider)
				ControlAutomationPeer.CreatePeerForElement(FindLink(content) ?? throw new InvalidOperationException("The content holds no link."))
		).Invoke();
	}

	/// <summary>
	/// Clicks the link of the quick-fix row with the pointer of the headless platform: the press and the release over its
	/// center.
	/// </summary>
	/// <param name="content">The content of the popup, which holds the link.</param>
	/// <remarks>
	/// A link that left its window, such as one whose popup already closed, has no place to click, so the helper invokes
	/// it the way assistive technology does, which is what a second click on a closed popup does.
	/// </remarks>
	internal static void ClickRow(object? content)
	{
		if (TryPlacePointer(content, out TopLevel? topLevel, out Point point))
		{
			topLevel.MouseDown(point, MouseButton.Left);
			topLevel.MouseUp(point, MouseButton.Left);
		}
		else
		{
			ActivateRow(content);
		}
	}

	/// <summary>Presses the pointer on the link of the quick-fix row and leaves it down.</summary>
	/// <param name="content">The content of the popup, which holds the link.</param>
	internal static void PressRow(object? content)
	{
		if (!TryPlacePointer(content, out TopLevel? topLevel, out Point point))
			throw new InvalidOperationException("The link is not in a window.");

		topLevel.MouseDown(point, MouseButton.Left);
	}

	/// <summary>Returns whether the link of the quick-fix row can take the keyboard focus.</summary>
	/// <param name="content">The content of the popup, which holds the link.</param>
	/// <returns><see langword="true"/> when the link is focusable; otherwise, <see langword="false"/>.</returns>
	internal static bool IsRowFocusable(object? content) => LinkOf(content).Focusable;

	// The popup lays out on the render tick of the headless platform, and the hit test of the press needs that layout.
	private static bool TryPlacePointer(object? content, [NotNullWhen(true)] out TopLevel? topLevel, out Point point)
	{
		TextBlock link = LinkOf(content);

		Dispatcher.UIThread.RunJobs();
		AvaloniaHeadlessPlatform.ForceRenderTimerTick();
		Dispatcher.UIThread.RunJobs();

		topLevel = TopLevel.GetTopLevel(link);
		point = default;

		if (topLevel is null || link.TranslatePoint(new Point(link.Bounds.Width / 2.0, link.Bounds.Height / 2.0), topLevel) is not { } center)
			return false;

		point = center;

		return true;
	}

	/// <summary>Returns the role that the link of the quick-fix row has for assistive technology.</summary>
	/// <param name="content">The content of the popup, which holds the link.</param>
	/// <returns>The role.</returns>
	internal static AutomationControlType LinkRoleOf(object? content)
	{
		return ControlAutomationPeer
			.CreatePeerForElement(FindLink(content) ?? throw new InvalidOperationException("The content holds no link."))
			.GetAutomationControlType();
	}

	/// <summary>Returns the link of the quick-fix row.</summary>
	/// <param name="content">The content of the popup, which holds the link.</param>
	/// <returns>The link.</returns>
	internal static TextBlock LinkOf(object? content) => FindLink(content) ?? throw new InvalidOperationException("The content holds no link.");

	private static TextBlock? FindLink(object? node)
	{
		if (node is TextBlock { Text: "Quick Fix..." } link)
			return link;

		if (node is ILogical logical)
		{
			foreach (ILogical child in logical.LogicalChildren)
			{
				if (FindLink(child) is { } found)
					return found;
			}
		}

		return null;
	}
}
