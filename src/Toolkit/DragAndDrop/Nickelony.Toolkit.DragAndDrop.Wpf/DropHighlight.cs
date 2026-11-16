using System.Windows;
using System.Windows.Controls;

namespace Nickelony.Toolkit.DragAndDrop.Wpf;

public sealed partial class DropHighlight : Control
{
	/// <summary>
	/// Identifies the <see cref="CornerRadius"/> dependency property, which this class shares
	/// with <see cref="Border"/>.
	/// </summary>
	public static readonly DependencyProperty CornerRadiusProperty = Border.CornerRadiusProperty.AddOwner(typeof(DropHighlight));

	static DropHighlight()
	{
		DefaultStyleKeyProperty.OverrideMetadata(typeof(DropHighlight), new FrameworkPropertyMetadata(typeof(DropHighlight)));
		IsHitTestVisibleProperty.OverrideMetadata(typeof(DropHighlight), new UIPropertyMetadata(false));
		FocusableProperty.OverrideMetadata(typeof(DropHighlight), new FrameworkPropertyMetadata(false));
	}

	/// <summary>The radius of the corners of the highlight.</summary>
	public CornerRadius CornerRadius
	{
		get => (CornerRadius)GetValue(CornerRadiusProperty);
		set => SetValue(CornerRadiusProperty, value);
	}

	/// <inheritdoc/>
	public override void OnApplyTemplate()
	{
		base.OnApplyTemplate();
		AttachParts();
	}
}
