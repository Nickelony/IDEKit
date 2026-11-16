using System.Windows;
using System.Windows.Controls;

namespace Nickelony.Toolkit.DragAndDrop.Wpf;

public sealed partial class DragPreview : ContentControl
{
	/// <summary>
	/// Identifies the <see cref="CornerRadius"/> dependency property, which this class shares
	/// with <see cref="Border"/>.
	/// </summary>
	public static readonly DependencyProperty CornerRadiusProperty = Border.CornerRadiusProperty.AddOwner(typeof(DragPreview));

	static DragPreview()
	{
		DefaultStyleKeyProperty.OverrideMetadata(typeof(DragPreview), new FrameworkPropertyMetadata(typeof(DragPreview)));
		IsHitTestVisibleProperty.OverrideMetadata(typeof(DragPreview), new UIPropertyMetadata(false));
		FocusableProperty.OverrideMetadata(typeof(DragPreview), new FrameworkPropertyMetadata(false));
	}

	/// <summary>The radius of the corners of the preview.</summary>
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
