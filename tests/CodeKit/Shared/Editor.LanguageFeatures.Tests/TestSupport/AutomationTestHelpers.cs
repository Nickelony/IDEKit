#if AVALONIA
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Element = Avalonia.Controls.Control;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using Element = System.Windows.UIElement;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Reads the name, the role and the children of an element through the automation API of the engine, as a screen
/// reader does.
/// </summary>
internal static class AutomationTestHelpers
{
	/// <summary>Creates the automation peer of an element.</summary>
	internal static AutomationPeer PeerOf(Element element) =>
#if AVALONIA
		ControlAutomationPeer.CreatePeerForElement(element);
#else
		UIElementAutomationPeer.CreatePeerForElement(element);
#endif

	/// <summary>Reads the name that a screen reader announces for an element.</summary>
	internal static string NameOf(Element element) => PeerOf(element).GetName();

	/// <summary>
	/// Reads the role that a screen reader announces for an element, as the name of its control type.
	/// </summary>
	internal static string RoleOf(Element element) => PeerOf(element).GetAutomationControlType().ToString();

	/// <summary>Reads the names of the descendants of a peer that have a role, in tree order.</summary>
	internal static string[] NamesWithRole(AutomationPeer root, string role)
	{
		List<string> names = [];

		void Collect(AutomationPeer peer)
		{
			foreach (AutomationPeer child in ChildrenOf(peer))
			{
				if (child.GetAutomationControlType().ToString() == role)
					names.Add(child.GetName());

				Collect(child);
			}
		}

		Collect(root);

		return [.. names];
	}

	/// <summary>Reads the non-empty names of every descendant of a peer, in tree order.</summary>
	internal static string[] NamesBelow(AutomationPeer root)
	{
		List<string> names = [];

		void Collect(AutomationPeer peer)
		{
			foreach (AutomationPeer child in ChildrenOf(peer))
			{
				if (child.GetName() is { Length: > 0 } name)
					names.Add(name);

				Collect(child);
			}
		}

		Collect(root);

		return [.. names];
	}

	/// <summary>Reads the names of the children of a list that report themselves as selected.</summary>
	internal static string[] SelectedChildNames(AutomationPeer list)
	{
#if AVALONIA
		return [.. ((ISelectionProvider)list).GetSelection().Select(item => item.GetName())];
#else
		Assert.IsInstanceOfType<ISelectionProvider>(list.GetPattern(PatternInterface.Selection));

		return
		[
			.. ChildrenOf(list)
				.Where(child => child.GetPattern(PatternInterface.SelectionItem) is ISelectionItemProvider { IsSelected: true })
				.Select(child => child.GetName()),
		];
#endif // AVALONIA
	}

	private static IReadOnlyList<AutomationPeer> ChildrenOf(AutomationPeer peer) =>
#if AVALONIA
		peer.GetChildren();
#else
		peer.GetChildren() ?? [];
#endif
}
