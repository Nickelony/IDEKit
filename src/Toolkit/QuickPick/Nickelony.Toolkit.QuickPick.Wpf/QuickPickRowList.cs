using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Nickelony.Toolkit.QuickPick.Wpf;

/// <summary>
/// The list of rows of a <see cref="QuickPickBox"/>, which tells automation that a group heading and a message are text
/// and not items that a client can select.
/// </summary>
/// <remarks>
/// The list has a default style of its own, so the implicit <see cref="ListBox"/> style of a host theme does not reach it.
/// A host that wants another look for the rows restyles this type: a <see cref="Style"/> or a
/// <see cref="ControlTemplate"/> for <c>QuickPickRowList</c> replaces the default, and the colors of the rows come from
/// <see cref="QuickPickResourceKeys"/>.
/// </remarks>
public sealed class QuickPickRowList : ListBox
{
	static QuickPickRowList() =>
		DefaultStyleKeyProperty.OverrideMetadata(typeof(QuickPickRowList), new FrameworkPropertyMetadata(typeof(QuickPickRowList)));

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
