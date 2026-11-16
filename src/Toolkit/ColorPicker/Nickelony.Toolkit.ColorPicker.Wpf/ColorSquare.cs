using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.Toolkit.ColorPicker.Wpf;

public sealed partial class ColorSquare : Control
{
	/// <summary>Identifies the <see cref="Color"/> dependency property.</summary>
	public static readonly DependencyProperty ColorProperty = DependencyProperty.Register(
		name: nameof(Color),
		propertyType: typeof(HsvColor),
		ownerType: typeof(ColorSquare),

		typeMetadata: new FrameworkPropertyMetadata(
			defaultValue: new HsvColor(Hue: 0.0, Saturation: 1.0, Value: 1.0),
			flags: FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
			propertyChangedCallback: (sender, _) => ((ColorSquare)sender).HandleColorChanged()
		)
	);

	private static readonly DependencyPropertyKey s_isDraggingPropertyKey = DependencyProperty.RegisterReadOnly(
		name: nameof(IsDragging),
		propertyType: typeof(bool),
		ownerType: typeof(ColorSquare),
		typeMetadata: new FrameworkPropertyMetadata(false)
	);

	/// <summary>Identifies the <see cref="IsDragging"/> dependency property.</summary>
	public static readonly DependencyProperty IsDraggingProperty = s_isDraggingPropertyKey.DependencyProperty;

	static ColorSquare()
	{
		DefaultStyleKeyProperty.OverrideMetadata(typeof(ColorSquare), new FrameworkPropertyMetadata(typeof(ColorSquare)));
		FocusableProperty.OverrideMetadata(typeof(ColorSquare), new FrameworkPropertyMetadata(true));
	}

	/// <summary>
	/// The color that the square edits: a press or a key changes its saturation and its value and keeps the hue,
	/// which tints the surface.
	/// </summary>
	public HsvColor Color
	{
		get => (HsvColor)GetValue(ColorProperty);
		set => SetValue(ColorProperty, value);
	}

	/// <summary>Whether a pointer drag on the surface is in progress.</summary>
	public bool IsDragging => (bool)GetValue(IsDraggingProperty);

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new ColorSquareAutomationPeer(this);

	/// <inheritdoc/>
	public override void OnApplyTemplate()
	{
		base.OnApplyTemplate();
		AttachParts(GetTemplateChild(SurfacePartName) as Panel, GetTemplateChild(ThumbPartName) as FrameworkElement);
	}

	/// <inheritdoc/>
	protected override void OnKeyDown(KeyEventArgs e)
	{
		base.OnKeyDown(e);

		if (HandleKey(e.Key, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)))
			e.Handled = true;
	}

	private void SetIsDragging(bool value) => SetValue(s_isDraggingPropertyKey, value);
}
