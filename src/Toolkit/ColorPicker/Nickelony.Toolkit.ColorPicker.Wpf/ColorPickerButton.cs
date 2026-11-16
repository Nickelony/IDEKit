using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.Toolkit.ColorPicker.Wpf;

public sealed partial class ColorPickerButton : Button
{
	/// <summary>Identifies the <see cref="Color"/> dependency property.</summary>
	public static readonly DependencyProperty ColorProperty = DependencyProperty.Register(
		name: nameof(Color),
		propertyType: typeof(ArgbColor),
		ownerType: typeof(ColorPickerButton),

		typeMetadata: new FrameworkPropertyMetadata(
			defaultValue: ArgbColor.Black,
			flags: FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
			propertyChangedCallback: (sender, _) => ((ColorPickerButton)sender).HandleColorChanged()
		)
	);

	static ColorPickerButton() =>
		DefaultStyleKeyProperty.OverrideMetadata(typeof(ColorPickerButton), new FrameworkPropertyMetadata(typeof(ColorPickerButton)));

	/// <summary>Creates a button that shows opaque black.</summary>
	public ColorPickerButton() => InitializeButton();

	/// <summary>
	/// The color that the swatch shows, which a commit of the picker in the popup sets; defaults to opaque black.
	/// </summary>
	public ArgbColor Color
	{
		get => (ArgbColor)GetValue(ColorProperty);
		set => SetValue(ColorProperty, value);
	}

	/// <inheritdoc/>
	public override void OnApplyTemplate()
	{
		base.OnApplyTemplate();
		AttachParts(GetTemplateChild(SwatchPartName) as Border);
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
