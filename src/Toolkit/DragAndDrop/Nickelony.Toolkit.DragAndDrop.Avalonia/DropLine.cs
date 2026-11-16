using Avalonia;
using Avalonia.Controls.Primitives;
using Nickelony.Toolkit.Theming.Avalonia;

namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

public sealed partial class DropLine : TemplatedControl
{
	/// <summary>Identifies the <see cref="Thickness"/> styled property.</summary>
	public static readonly StyledProperty<double> ThicknessProperty = AvaloniaProperty.Register<DropLine, double>(
		nameof(Thickness),
		DefaultThickness,
		validate: IsFiniteNonNegative
	);

	static DropLine()
	{
		IsHitTestVisibleProperty.OverrideDefaultValue<DropLine>(false);
		AffectsMeasure<DropLine>(ThicknessProperty);
	}

	/// <summary>
	/// The height of the line, which the default theme reads
	/// from <see cref="DragAndDropResourceKeys.DropLineThickness"/>.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is negative or not finite.</exception>
	public double Thickness
	{
		get => GetValue(ThicknessProperty);
		set => SetValue(ThicknessProperty, value);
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
