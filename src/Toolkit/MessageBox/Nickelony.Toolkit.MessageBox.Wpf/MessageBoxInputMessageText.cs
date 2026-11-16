using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Nickelony.Toolkit.MessageBox.Wpf;

/// <summary>
/// The text block of the default template that shows the message of the check of the input, which automation lists
/// as text while the block holds a message.
/// </summary>
/// <remarks>
/// A text block of a template is raw to automation, and the block also holds a blank line while the check
/// accepts the input, so the peer joins the control and content views only for a message that says something.
/// </remarks>
internal sealed class MessageBoxInputMessageText : TextBlock
{
	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new MessageBoxInputMessageTextAutomationPeer(this);

	private sealed class MessageBoxInputMessageTextAutomationPeer(MessageBoxInputMessageText owner) : TextBlockAutomationPeer(owner)
	{
		protected override bool IsControlElementCore() => HasMessage();

		protected override bool IsContentElementCore() => HasMessage();

		private bool HasMessage() => !string.IsNullOrWhiteSpace(owner.Text);
	}
}
