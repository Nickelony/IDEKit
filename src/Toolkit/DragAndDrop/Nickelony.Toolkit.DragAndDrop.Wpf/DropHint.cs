using System.Windows;
using System.Windows.Controls;

namespace Nickelony.Toolkit.DragAndDrop.Wpf;

public sealed partial class DropHint : Control
{
	/// <summary>Identifies the <see cref="Text"/> dependency property.</summary>
	public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
		name: nameof(Text),
		propertyType: typeof(string),
		ownerType: typeof(DropHint),
		typeMetadata: new FrameworkPropertyMetadata(string.Empty)
	);

	/// <summary>Identifies the <see cref="DropEffect"/> dependency property.</summary>
	public static readonly DependencyProperty DropEffectProperty = DependencyProperty.Register(
		name: nameof(DropEffect),
		propertyType: typeof(TransferEffects),
		ownerType: typeof(DropHint),
		typeMetadata: new FrameworkPropertyMetadata(TransferEffects.None),
		validateValueCallback: value => value is TransferEffects effects && IsDropEffect(effects)
	);

	/// <summary>
	/// Identifies the <see cref="CornerRadius"/> dependency property, which this class shares
	/// with <see cref="Border"/>.
	/// </summary>
	public static readonly DependencyProperty CornerRadiusProperty = Border.CornerRadiusProperty.AddOwner(typeof(DropHint));

	static DropHint()
	{
		DefaultStyleKeyProperty.OverrideMetadata(typeof(DropHint), new FrameworkPropertyMetadata(typeof(DropHint)));
		IsHitTestVisibleProperty.OverrideMetadata(typeof(DropHint), new UIPropertyMetadata(false));
		FocusableProperty.OverrideMetadata(typeof(DropHint), new FrameworkPropertyMetadata(false));
	}

	/// <summary>The text of the hint; a <see langword="null"/> value sets an empty string.</summary>
	public string Text
	{
		get => (string)GetValue(TextProperty);
		set => SetValue(TextProperty, value ?? string.Empty);
	}

	/// <summary>
	/// The effect that a drop at the pointer would have, which a template can trigger on; the host sets it.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value holds a flag that is not a transfer effect.</exception>
	public TransferEffects DropEffect
	{
		get => (TransferEffects)GetValue(DropEffectProperty);
		set => SetValue(DropEffectProperty, value);
	}

	/// <summary>The radius of the corners of the hint.</summary>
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
