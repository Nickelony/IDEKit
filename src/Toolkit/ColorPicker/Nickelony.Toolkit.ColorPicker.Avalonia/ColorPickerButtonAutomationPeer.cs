using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;

namespace Nickelony.Toolkit.ColorPicker.Avalonia;

/// <summary>
/// Exposes a color picker button as a button whose value is its color as hex text, and whose popup
/// is its expanded state.
/// </summary>
/// <remarks>
/// The button draws a swatch and no text, so the name is the one that the host
/// sets with <c>AutomationProperties.Name</c>, or the fallback name of the control. The value is read-only:
/// the picker in the popup sets the color. A screen reader reads the color that the swatch shows.
/// </remarks>
internal sealed class ColorPickerButtonAutomationPeer : ButtonAutomationPeer, IValueProvider, IExpandCollapseProvider
{
	private readonly ColorPickerButton _button;

	private string _announced;
	private bool _wasOpen;

	internal ColorPickerButtonAutomationPeer(ColorPickerButton owner)
		: base(owner)
	{
		_button = owner;
		_announced = owner.AutomationValueText;
		_wasOpen = owner.IsPickerOpen;

		owner.ColorChanged += HandleColorChanged;
		owner.PickerOpenChanged += HandlePickerOpenChanged;
	}

	/// <inheritdoc/>
	bool IValueProvider.IsReadOnly => true;

	/// <inheritdoc/>
	string? IValueProvider.Value => _button.AutomationValueText;

	/// <inheritdoc/>
	ExpandCollapseState IExpandCollapseProvider.ExpandCollapseState =>
		_button.IsPickerOpen ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

	/// <inheritdoc/>
	bool IExpandCollapseProvider.ShowsMenu => false;

	/// <inheritdoc/>
	void IExpandCollapseProvider.Expand()
	{
		ThrowIfDisabled();
		_button.OpenPicker();
	}

	/// <inheritdoc/>
	void IExpandCollapseProvider.Collapse()
	{
		ThrowIfDisabled();
		_button.ClosePicker();
	}

	/// <inheritdoc/>
	void IValueProvider.SetValue(string? value) => throw new InvalidOperationException("The color is set by the picker in the popup.");

	/// <inheritdoc/>
	protected override string GetClassNameCore() => nameof(ColorPickerButton);

	/// <inheritdoc/>
	protected override string? GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : _button.Picker.Labels.ColorButtonName;

	private void ThrowIfDisabled()
	{
		if (!_button.IsEffectivelyEnabled)
			throw new InvalidOperationException("The button is disabled.");
	}

	private void HandleColorChanged(object? sender, EventArgs e)
	{
		string previous = _announced;
		string current = _button.AutomationValueText;

		if (previous == current)
			return;

		_announced = current;

		RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, previous, current);
	}

	private void HandlePickerOpenChanged(object? sender, EventArgs e)
	{
		bool isOpen = _button.IsPickerOpen;

		if (isOpen == _wasOpen)
			return;

		_wasOpen = isOpen;

		RaisePropertyChangedEvent(
			ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty,
			isOpen ? ExpandCollapseState.Collapsed : ExpandCollapseState.Expanded,
			isOpen ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed
		);
	}
}
