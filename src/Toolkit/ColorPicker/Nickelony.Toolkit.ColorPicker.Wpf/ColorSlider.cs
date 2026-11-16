using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.Toolkit.ColorPicker.Wpf;

public sealed partial class ColorSlider : Control
{
	/// <summary>Identifies the <see cref="Color"/> dependency property.</summary>
	public static readonly DependencyProperty ColorProperty = DependencyProperty.Register(
		name: nameof(Color),
		propertyType: typeof(HsvColor),
		ownerType: typeof(ColorSlider),

		typeMetadata: new FrameworkPropertyMetadata(
			defaultValue: new HsvColor(Hue: 0.0, Saturation: 1.0, Value: 1.0),
			flags: FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
			propertyChangedCallback: (sender, _) => ((ColorSlider)sender).HandleColorChanged()
		)
	);

	/// <summary>Identifies the <see cref="Channel"/> dependency property.</summary>
	public static readonly DependencyProperty ChannelProperty = DependencyProperty.Register(
		name: nameof(Channel),
		propertyType: typeof(ColorChannel),
		ownerType: typeof(ColorSlider),
		typeMetadata: new FrameworkPropertyMetadata(ColorChannel.Hue, (sender, _) => ((ColorSlider)sender).HandleChannelChanged()),
		validateValueCallback: value => Enum.IsDefined((ColorChannel)value)
	);

	private static readonly DependencyPropertyKey s_isDraggingPropertyKey = DependencyProperty.RegisterReadOnly(
		name: nameof(IsDragging),
		propertyType: typeof(bool),
		ownerType: typeof(ColorSlider),
		typeMetadata: new FrameworkPropertyMetadata(false)
	);

	/// <summary>Identifies the <see cref="IsDragging"/> dependency property.</summary>
	public static readonly DependencyProperty IsDraggingProperty = s_isDraggingPropertyKey.DependencyProperty;

	static ColorSlider()
	{
		DefaultStyleKeyProperty.OverrideMetadata(typeof(ColorSlider), new FrameworkPropertyMetadata(typeof(ColorSlider)));
		FocusableProperty.OverrideMetadata(typeof(ColorSlider), new FrameworkPropertyMetadata(true));
	}

	/// <summary>The color that the slider edits and that its track shows; defaults to a fully saturated red.</summary>
	public HsvColor Color
	{
		get => (HsvColor)GetValue(ColorProperty);
		set => SetValue(ColorProperty, value);
	}

	/// <summary>
	/// The channel of <see cref="Color"/> that the slider edits; defaults to <see cref="ColorChannel.Hue"/>.
	/// </summary>
	/// <exception cref="ArgumentException">
	/// The assigned value is not a member of <see cref="ColorChannel"/>.
	/// </exception>
	public ColorChannel Channel
	{
		get => (ColorChannel)GetValue(ChannelProperty);
		set => SetValue(ChannelProperty, value);
	}

	/// <summary>Whether a pointer drag on the track is in progress.</summary>
	public bool IsDragging => (bool)GetValue(IsDraggingProperty);

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new ColorSliderAutomationPeer(this);

	/// <inheritdoc/>
	public override void OnApplyTemplate()
	{
		base.OnApplyTemplate();
		AttachParts(GetTemplateChild(TrackPartName) as Panel, GetTemplateChild(ThumbPartName) as FrameworkElement);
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
