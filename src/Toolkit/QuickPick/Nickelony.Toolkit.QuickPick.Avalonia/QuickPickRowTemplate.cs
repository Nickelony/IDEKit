using Avalonia.Controls;
using Avalonia.Controls.Templates;

namespace Nickelony.Toolkit.QuickPick.Avalonia;

/// <summary>
/// The default item template of a <see cref="QuickPickBox"/>: it builds the layout of the kind of the row it receives.
/// </summary>
internal sealed class QuickPickRowTemplate : IDataTemplate
{
	/// <summary>
	/// The template of the row of an item, which is also the one of any kind that has no template of its own.
	/// </summary>
	internal IDataTemplate? ItemRow { get; set; }

	/// <summary>The template of a separator row.</summary>
	internal IDataTemplate? SeparatorRow { get; set; }

	/// <summary>The template of the message row that stands in for an empty list.</summary>
	internal IDataTemplate? MessageRow { get; set; }

	/// <inheritdoc/>
	bool IDataTemplate.Match(object? data) => data is QuickPickRowModel;

	/// <inheritdoc/>
	Control? ITemplate<object?, Control?>.Build(object? param)
	{
		if (param is not QuickPickRowModel model)
			return null;

		IDataTemplate? template = model.Kind switch
		{
			QuickPickRowKind.Separator => SeparatorRow,
			QuickPickRowKind.Message => MessageRow,
			_ => ItemRow,
		};

		return template?.Build(param);
	}
}
