using System.Windows;
using System.Windows.Controls;

namespace Nickelony.Toolkit.DragAndDrop.Wpf;

public sealed partial class DropLine : Control
{
	/// <summary>Identifies the <see cref="Thickness"/> dependency property.</summary>
	public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(
		name: nameof(Thickness),
		propertyType: typeof(double),
		ownerType: typeof(DropLine),
		typeMetadata: new FrameworkPropertyMetadata(DefaultThickness, FrameworkPropertyMetadataOptions.AffectsMeasure),
		validateValueCallback: value => value is double number && IsFiniteNonNegative(number)
	);

	static DropLine()
	{
		DefaultStyleKeyProperty.OverrideMetadata(typeof(DropLine), new FrameworkPropertyMetadata(typeof(DropLine)));
		IsHitTestVisibleProperty.OverrideMetadata(typeof(DropLine), new UIPropertyMetadata(false));
		FocusableProperty.OverrideMetadata(typeof(DropLine), new FrameworkPropertyMetadata(false));
	}

	/// <summary>
	/// The height of the line in device-independent pixels, which the default theme
	/// reads from <see cref="DragAndDropResourceKeys.DropLineThickness"/>; defaults to <c>2</c>.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is negative or not finite.</exception>
	public double Thickness
	{
		get => (double)GetValue(ThicknessProperty);
		set => SetValue(ThicknessProperty, value);
	}

	/// <inheritdoc/>
	public override void OnApplyTemplate()
	{
		base.OnApplyTemplate();
		AttachParts();
	}
}
