using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Nickelony.Toolkit.ColorSpaces;
using Nickelony.Toolkit.Theming.Avalonia;

namespace Nickelony.Toolkit.ColorPicker.Avalonia;

public sealed partial class ColorSlider : TemplatedControl
{
	/// <summary>Identifies the <see cref="Color"/> styled property.</summary>
	public static readonly StyledProperty<HsvColor> ColorProperty = AvaloniaProperty.Register<ColorSlider, HsvColor>(
		nameof(Color),
		new HsvColor(Hue: 0.0, Saturation: 1.0, Value: 1.0),
		defaultBindingMode: BindingMode.TwoWay
	);

	/// <summary>Identifies the <see cref="Channel"/> styled property.</summary>
	public static readonly StyledProperty<ColorChannel> ChannelProperty = AvaloniaProperty.Register<ColorSlider, ColorChannel>(
		nameof(Channel),
		ColorChannel.Hue,
		validate: value => Enum.IsDefined(value)
	);

	/// <summary>Identifies the <see cref="IsDragging"/> direct property.</summary>
	public static readonly DirectProperty<ColorSlider, bool> IsDraggingProperty = AvaloniaProperty.RegisterDirect<ColorSlider, bool>(
		nameof(IsDragging),
		slider => slider.IsDragging
	);

	private bool _isDragging;

	static ColorSlider()
	{
		FocusableProperty.OverrideDefaultValue<ColorSlider>(true);

		ColorProperty.Changed.AddClassHandler<ColorSlider>((slider, _) => slider.HandleColorChanged());
		ChannelProperty.Changed.AddClassHandler<ColorSlider>((slider, _) => slider.HandleChannelChanged());
	}

	/// <summary>The color that the slider edits and that its track shows; defaults to a fully saturated red.</summary>
	public HsvColor Color
	{
		get => GetValue(ColorProperty);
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
		get => GetValue(ChannelProperty);
		set => SetValue(ChannelProperty, value);
	}

	/// <summary>Whether a pointer drag on the track is in progress.</summary>
	public bool IsDragging => _isDragging;

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new ColorSliderAutomationPeer(this);

	/// <inheritdoc/>
	protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
	{
		base.OnApplyTemplate(e);
		AttachParts(e.NameScope.Find<Panel>(TrackPartName), e.NameScope.Find<Control>(ThumbPartName));
	}

	/// <inheritdoc/>
	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		MissingTemplateReporter.ReportIfMissing(this, ColorPickerResourceKeys.ThemeUri);
	}

	/// <inheritdoc/>
	protected override void OnKeyDown(KeyEventArgs e)
	{
		base.OnKeyDown(e);

		if (HandleKey(e.Key, e.KeyModifiers.HasFlag(KeyModifiers.Shift)))
			e.Handled = true;
	}

	private void SetIsDragging(bool value)
	{
		SetAndRaise(IsDraggingProperty, ref _isDragging, value);
		PseudoClasses.Set(":dragging", value);
	}
}
