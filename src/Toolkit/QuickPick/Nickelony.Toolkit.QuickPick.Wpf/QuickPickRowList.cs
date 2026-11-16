using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Nickelony.Toolkit.QuickPick.Wpf;

/// <summary>
/// The list of the default template of a <see cref="QuickPickBox"/>, which tells automation that a group heading
/// and a message are text and not items that a client can select.
/// </summary>
internal sealed class QuickPickRowList : ListBox
{
	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new RowListAutomationPeer(this);

	private sealed class RowListAutomationPeer(QuickPickRowList owner) : ListBoxAutomationPeer(owner)
	{
		protected override ItemAutomationPeer CreateItemAutomationPeer(object item)
		{
			return item is QuickPickRowModel { Kind: not QuickPickRowKind.Item }
				? new TextRowAutomationPeer(item, this)
				: base.CreateItemAutomationPeer(item);
		}
	}

	private sealed class TextRowAutomationPeer(object item, ListBoxAutomationPeer list) : ListBoxItemAutomationPeer(item, list)
	{
		public override object? GetPattern(PatternInterface patternInterface) =>
			patternInterface == PatternInterface.SelectionItem ? null : base.GetPattern(patternInterface);

		protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
	}
}
