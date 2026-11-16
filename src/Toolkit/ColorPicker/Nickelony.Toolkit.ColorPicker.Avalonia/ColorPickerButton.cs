using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Nickelony.Toolkit.ColorSpaces;
using Nickelony.Toolkit.Theming.Avalonia;

namespace Nickelony.Toolkit.ColorPicker.Avalonia;

public sealed partial class ColorPickerButton : Button
{
	/// <summary>Identifies the <see cref="Color"/> styled property.</summary>
	public static readonly StyledProperty<ArgbColor> ColorProperty = AvaloniaProperty.Register<ColorPickerButton, ArgbColor>(
		nameof(Color),
		ArgbColor.Black,
		defaultBindingMode: BindingMode.TwoWay
	);

	static ColorPickerButton() => ColorProperty.Changed.AddClassHandler<ColorPickerButton>((button, _) => button.HandleColorChanged());

	/// <summary>Creates a button that shows opaque black.</summary>
	public ColorPickerButton() => InitializeButton();

	/// <summary>
	/// The color that the swatch shows, which a commit of the picker in the popup sets; defaults to opaque black.
	/// </summary>
	public ArgbColor Color
	{
		get => GetValue(ColorProperty);
		set => SetValue(ColorProperty, value);
	}

	/// <inheritdoc/>
	protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
	{
		base.OnApplyTemplate(e);
		AttachParts(e.NameScope.Find<Border>(SwatchPartName));
	}

	/// <inheritdoc/>
	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		MissingTemplateReporter.ReportIfMissing(this, ColorPickerResourceKeys.ThemeUri);
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new ColorPickerButtonAutomationPeer(this);

	/// <inheritdoc/>
	protected override void OnClick()
	{
		base.OnClick();
		OpenPicker();
	}
}
