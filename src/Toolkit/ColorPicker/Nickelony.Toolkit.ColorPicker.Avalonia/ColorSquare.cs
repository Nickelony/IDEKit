using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Nickelony.Toolkit.ColorSpaces;
using Nickelony.Toolkit.Theming.Avalonia;

namespace Nickelony.Toolkit.ColorPicker.Avalonia;

public sealed partial class ColorSquare : TemplatedControl
{
	/// <summary>Identifies the <see cref="Color"/> styled property.</summary>
	public static readonly StyledProperty<HsvColor> ColorProperty = AvaloniaProperty.Register<ColorSquare, HsvColor>(
		nameof(Color),
		new HsvColor(Hue: 0.0, Saturation: 1.0, Value: 1.0),
		defaultBindingMode: BindingMode.TwoWay
	);

	/// <summary>Identifies the <see cref="IsDragging"/> direct property.</summary>
	public static readonly DirectProperty<ColorSquare, bool> IsDraggingProperty = AvaloniaProperty.RegisterDirect<ColorSquare, bool>(
		nameof(IsDragging),
		square => square.IsDragging
	);

	private bool _isDragging;

	static ColorSquare()
	{
		FocusableProperty.OverrideDefaultValue<ColorSquare>(true);
		ColorProperty.Changed.AddClassHandler<ColorSquare>((square, _) => square.HandleColorChanged());
	}

	/// <summary>
	/// The color that the square edits: a press or a key changes its saturation and its value and keeps the hue,
	/// which tints the surface.
	/// </summary>
	public HsvColor Color
	{
		get => GetValue(ColorProperty);
		set => SetValue(ColorProperty, value);
	}

	/// <summary>Whether a pointer drag on the surface is in progress.</summary>
	public bool IsDragging => _isDragging;

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new ColorSquareAutomationPeer(this);

	/// <inheritdoc/>
	protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
	{
		base.OnApplyTemplate(e);
		AttachParts(e.NameScope.Find<Panel>(SurfacePartName), e.NameScope.Find<Control>(ThumbPartName));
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
