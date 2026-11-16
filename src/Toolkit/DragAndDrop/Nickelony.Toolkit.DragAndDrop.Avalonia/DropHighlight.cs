using Avalonia;
using Avalonia.Controls.Primitives;
using Nickelony.Toolkit.Theming.Avalonia;

namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

public sealed partial class DropHighlight : TemplatedControl
{
	static DropHighlight() => IsHitTestVisibleProperty.OverrideDefaultValue<DropHighlight>(false);

	/// <inheritdoc/>
	protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
	{
		base.OnApplyTemplate(e);
		AttachParts();
	}

	/// <inheritdoc/>
	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		MissingTemplateReporter.ReportIfMissing(this, DragAndDropResourceKeys.ThemeUri);
	}
}
