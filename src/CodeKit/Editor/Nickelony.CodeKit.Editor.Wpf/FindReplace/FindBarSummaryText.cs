using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Nickelony.CodeKit.Editor.Wpf.FindReplace;

/// <summary>
/// The text block of the default template that shows the match counter of the find bar, which automation lists as text
/// while the counter holds a message.
/// </summary>
/// <remarks>
/// A text block of a template is raw to automation, and the counter is empty until a search ran, so the peer joins
/// the control and content views only while the block says something.
/// </remarks>
internal sealed class FindBarSummaryText : TextBlock
{
	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new FindBarSummaryTextAutomationPeer(this);

	private sealed class FindBarSummaryTextAutomationPeer(FindBarSummaryText owner) : TextBlockAutomationPeer(owner)
	{
		protected override bool IsControlElementCore() => HasText();

		protected override bool IsContentElementCore() => HasText();

		private bool HasText() => !string.IsNullOrWhiteSpace(owner.Text);
	}
}
