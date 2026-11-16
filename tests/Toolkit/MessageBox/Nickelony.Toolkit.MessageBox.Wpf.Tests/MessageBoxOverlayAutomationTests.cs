using System.Windows.Automation;
using System.Windows.Automation.Peers;

namespace Nickelony.Toolkit.MessageBox.Wpf.Tests;

[STATestClass]
public sealed class MessageBoxOverlayAutomationTests
{
	[TestMethod]
	public void TheOverlay_IsADialogWithTheCaptionAsItsName_AndNoEnglishControlTypeOfItsOwn()
	{
		MessageBoxOverlay overlay = new() { Caption = "Delete" };

		AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(overlay);

		Assert.IsTrue(peer.IsDialog());
		Assert.AreEqual("Delete", peer.GetName());
		Assert.AreEqual(AutomationControlType.Window, peer.GetAutomationControlType());
		Assert.AreNotEqual("dialog", peer.GetLocalizedControlType());
	}
}
