using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Metadata;
using Nickelony.Toolkit.Theming.Avalonia;

namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

public sealed partial class DragPreview : TemplatedControl
{
	/// <summary>Identifies the <see cref="Content"/> styled property.</summary>
	public static readonly StyledProperty<object?> ContentProperty = AvaloniaProperty.Register<DragPreview, object?>(nameof(Content));

	/// <summary>Identifies the <see cref="ContentTemplate"/> styled property.</summary>
	public static readonly StyledProperty<IDataTemplate?> ContentTemplateProperty = AvaloniaProperty.Register<DragPreview, IDataTemplate?>(
		nameof(ContentTemplate)
	);

	static DragPreview() => IsHitTestVisibleProperty.OverrideDefaultValue<DragPreview>(false);

	/// <summary>What the preview shows, a <see cref="DragPreviewModel"/> for the default template.</summary>
	[Content]
	public object? Content
	{
		get => GetValue(ContentProperty);
		set => SetValue(ContentProperty, value);
	}

	/// <summary>
	/// The template that draws <see cref="Content"/>; the default theme sets one that draws the label
	/// of a <see cref="DragPreviewModel"/>.
	/// </summary>
	public IDataTemplate? ContentTemplate
	{
		get => GetValue(ContentTemplateProperty);
		set => SetValue(ContentTemplateProperty, value);
	}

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
