using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.LogicalTree;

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

	/// <summary>Clicks the link of the quick-fix row, which the link answers as it answers an invoke.</summary>
	/// <param name="content">The content of the popup, which holds the link.</param>
	internal static void ClickRow(object? content) => ActivateRow(content);

	/// <summary>
	/// Presses the pointer on the link of the quick-fix row, which changes nothing in the popup because the link acts on
	/// the release.
	/// </summary>
	/// <param name="content">The content of the popup, which holds the link.</param>
	internal static void PressRow(object? content) => _ = LinkOf(content);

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
