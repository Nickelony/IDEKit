using Avalonia.Controls;

namespace Nickelony.Toolkit.QuickPick.Avalonia;

/// <summary>The list of rows of a <see cref="QuickPickBox"/>.</summary>
/// <remarks>
/// The list has a control theme of its own, so the <see cref="ListBox"/> theme of a host does not reach it. A host that wants
/// another look for the rows adds a control theme keyed by this type, and the colors of the rows come from
/// <see cref="QuickPickResourceKeys"/>.
/// </remarks>
public sealed class QuickPickRowList : ListBox
{
	/// <inheritdoc/>
	protected override Type StyleKeyOverride => typeof(QuickPickRowList);
}
