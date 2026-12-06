#if AVALONIA
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Nickelony.Toolkit.Modal.Avalonia;

namespace Nickelony.Toolkit.MessageBox.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Automation.Peers;
using Nickelony.Toolkit.Modal.Wpf;

namespace Nickelony.Toolkit.MessageBox.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies what the content of a message box tells assistive technology, from one source for both toolkits: a pane that is
/// named by its message, and that holds the peers of its buttons and of the input of a prompt.
/// </summary>
[STATestClass]
public sealed class MessageBoxContentAutomationTests
{
	[TestMethod]
	public void TheBox_IsAPaneNamedByItsMessage_ThatHoldsItsButtons()
	{
		Window owner = MessageBoxPresenterTestHelpers.ShowOwner();

		try
		{
			_ = MessageBoxPresenterTestHelpers.PresentAsync(
				owner,
				MessageBoxPresentationOptions.Default with
				{
					Modal = ModalOptions.Default with { Presentation = ModalPresentationMode.Overlay },
				},
				MessageBoxButtonFactory.Create(MessageBoxButtons.YesNo, MessageBoxDefaultButton.Button1),
				out MessageBoxContent content,
				message: "Delete the file?"
			);

#if AVALONIA
			AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(content);
#else
			AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(content);
#endif // AVALONIA

			Assert.AreEqual(AutomationControlType.Pane, peer.GetAutomationControlType());
			Assert.AreEqual(nameof(MessageBoxContent), peer.GetClassName());
			Assert.AreEqual("Delete the file?", peer.GetName());

			string[] names = [.. Descendants(peer).Select(descendant => descendant.GetName())];

			Assert.IsTrue(names.Contains("Yes"), "The Yes button is reachable under the box.");
			Assert.IsTrue(names.Contains("No"), "The No button is reachable under the box.");
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void ThePrompt_HoldsThePeerOfItsTextField_UnderTheBox()
	{
		Window owner = MessageBoxPresenterTestHelpers.ShowOwner();

		try
		{
			_ = MessageBoxPresenterTestHelpers.PresentPromptAsync(
				owner,
				MessageBoxPresentationOptions.Default with
				{
					Modal = ModalOptions.Default with { Presentation = ModalPresentationMode.Overlay },
				},
				MessageBoxPromptOptions.Default,
				out MessageBoxContent content
			);

#if AVALONIA
			AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(content);
#else
			AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(content);
#endif // AVALONIA

			Assert.AreEqual(AutomationControlType.Pane, peer.GetAutomationControlType());
			Assert.IsTrue(
				Descendants(peer).Any(descendant => descendant.GetAutomationControlType() == AutomationControlType.Edit),
				"The text field of the prompt is reachable under the box."
			);
		}
		finally
		{
			owner.Close();
		}
	}

	private static IEnumerable<AutomationPeer> Descendants(AutomationPeer peer)
	{
		foreach (AutomationPeer child in peer.GetChildren() ?? [])
		{
			yield return child;

			foreach (AutomationPeer descendant in Descendants(child))
				yield return descendant;
		}
	}
}
