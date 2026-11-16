using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;

namespace Nickelony.Toolkit.ColorPicker.Wpf;

/// <summary>
/// Exposes a color picker button as a button whose value is its color as hex text, so a screen reader reads the color
/// that the swatch shows.
/// </summary>
/// <remarks>
/// The button draws a swatch and no text, so the name is the one that the host
/// sets with <c>AutomationProperties.Name</c>, or the fallback name of the control. The value is read-only:
/// the picker in the popup sets the color.
/// </remarks>
internal sealed class ColorPickerButtonAutomationPeer : ButtonAutomationPeer, IValueProvider
{
	private readonly ColorPickerButton _button;

	private string _announced;

	internal ColorPickerButtonAutomationPeer(ColorPickerButton owner)
		: base(owner)
	{
		_button = owner;
		_announced = owner.AutomationValueText;

		owner.ColorChanged += HandleColorChanged;
	}

	/// <inheritdoc/>
	bool IValueProvider.IsReadOnly => true;

	/// <inheritdoc/>
	string IValueProvider.Value => _button.AutomationValueText;

	/// <inheritdoc/>
	public override object? GetPattern(PatternInterface patternInterface) =>
		patternInterface == PatternInterface.Value ? this : base.GetPattern(patternInterface);

	/// <inheritdoc/>
	void IValueProvider.SetValue(string value) => throw new InvalidOperationException("The color is set by the picker in the popup.");

	/// <inheritdoc/>
	protected override string GetClassNameCore() => nameof(ColorPickerButton);

	/// <inheritdoc/>
	protected override string GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : _button.Picker.Labels.ColorButton;

	private void HandleColorChanged(object? sender, EventArgs e)
	{
		string previous = _announced;
		string current = _button.AutomationValueText;

		if (previous == current)
			return;

		_announced = current;

		if (ListenerExists(AutomationEvents.PropertyChanged))
			RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, previous, current);
	}
}
