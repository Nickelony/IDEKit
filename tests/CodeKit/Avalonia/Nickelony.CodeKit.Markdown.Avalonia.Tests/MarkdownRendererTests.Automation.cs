using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using static Nickelony.CodeKit.Markdown.Avalonia.Tests.MarkdownRendererTestHelpers;

namespace Nickelony.CodeKit.Markdown.Avalonia.Tests;

public sealed partial class MarkdownRendererTests
{
	[TestMethod]
	public void CreateContent_Link_IsAHyperlinkNamedByItsText()
	{
		MarkdownLinkElement link = GetLinkElement(MarkdownRenderer.CreateContent("[docs page](https://example.com)"));

		AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(link);

		Assert.AreEqual(AutomationControlType.Hyperlink, peer.GetAutomationControlType());
		Assert.AreEqual("docs page", peer.GetName());
	}

	[TestMethod]
	public void CreateContent_LinkWithEmphasisAndCode_IsNamedByTheWholeText()
	{
		MarkdownLinkElement link = GetLinkElement(MarkdownRenderer.CreateContent("[the **bold** and _italic_ `code` link](https://example.com)"));

		Assert.AreEqual("the bold and italic code link", ControlAutomationPeer.CreatePeerForElement(link).GetName());
	}

	[TestMethod]
	public void CreateContent_LinkWithAnAutomationName_IsNamedByIt()
	{
		MarkdownLinkElement link = GetLinkElement(MarkdownRenderer.CreateContent("[docs](https://example.com)"));

		AutomationProperties.SetName(link, "Open the documentation");

		Assert.AreEqual("Open the documentation", ControlAutomationPeer.CreatePeerForElement(link).GetName());
	}

	[TestMethod]
	public void CreateContent_LinkWithAnUnsupportedTarget_IsStillAHyperlink()
	{
		MarkdownLinkElement link = GetLinkElement(MarkdownRenderer.CreateContent("[mail](mailto:someone@example.com)"));

		AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(link);

		Assert.AreEqual(AutomationControlType.Hyperlink, peer.GetAutomationControlType());
		Assert.AreEqual("mail", peer.GetName());
	}

	[TestMethod]
	public void CreateContent_Link_OpensWhenAssistiveTechnologyInvokesIt()
	{
		Uri? openedUri = null;

		var options = new MarkdownRenderOptions
		{
			OpenHyperlink = uri =>
			{
				openedUri = uri;
				return true;
			},
		};

		MarkdownLinkElement link = GetLinkElement(MarkdownRenderer.CreateContent("[docs](https://example.com)", null, options));

		var invokable = (IInvokeProvider)ControlAutomationPeer.CreatePeerForElement(link);

		invokable.Invoke();

		Assert.AreEqual("https://example.com/", openedUri?.AbsoluteUri);
	}

	[TestMethod]
	public void CreateContent_LinkWithAnUnsupportedTarget_DoesNothingWhenInvoked()
	{
		bool openerCalled = false;

		var options = new MarkdownRenderOptions
		{
			OpenHyperlink = _ =>
			{
				openerCalled = true;
				return true;
			},
		};

		MarkdownLinkElement link = GetLinkElement(MarkdownRenderer.CreateContent("[mail](mailto:someone@example.com)", null, options));

		((IInvokeProvider)ControlAutomationPeer.CreatePeerForElement(link)).Invoke();

		Assert.IsFalse(openerCalled);
	}
}
