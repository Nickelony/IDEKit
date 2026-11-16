using System.Windows;
using System.Windows.Controls;

namespace Nickelony.Toolkit.QuickPick.Wpf;

/// <summary>
/// The default row template of a <see cref="QuickPickBox"/>: it picks the layout of the kind of the row it receives,
/// so a row is templated once.
/// </summary>
internal sealed class QuickPickRowTemplate : DataTemplateSelector
{
	/// <summary>
	/// The template of the row of an item, which is also the one of any kind that has no template of its own.
	/// </summary>
	internal DataTemplate? ItemRow { get; set; }

	/// <summary>The template of a separator row.</summary>
	internal DataTemplate? SeparatorRow { get; set; }

	/// <summary>The template of the message row that stands in for an empty list.</summary>
	internal DataTemplate? MessageRow { get; set; }

	/// <inheritdoc/>
	public override DataTemplate? SelectTemplate(object? item, DependencyObject container)
	{
		if (item is not QuickPickRowModel model)
			return null;

		return model.Kind switch
		{
			QuickPickRowKind.Separator => SeparatorRow,
			QuickPickRowKind.Message => MessageRow,
			_ => ItemRow,
		};
	}
}
