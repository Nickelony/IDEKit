using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;

namespace Nickelony.Toolkit.ColorPicker.Avalonia;

/// <summary>
/// Exposes a color slider as a slider whose range value is its channel, so a screen reader reads it and a client
/// sets it.
/// </summary>
/// <remarks>
/// The scale is the one of the numeric fields of the picker: degrees for the hue, percent for the saturation
/// and the value, and 0 to 255 for the other channels. The name is the <c>AutomationProperties.Name</c> that the host
/// or the template sets, and the channel without one.
/// </remarks>
internal sealed class ColorSliderAutomationPeer : ControlAutomationPeer, IRangeValueProvider
{
	private readonly ColorSlider _slider;

	private double _announced;

	internal ColorSliderAutomationPeer(ColorSlider owner)
		: base(owner)
	{
		_slider = owner;
		_announced = owner.AutomationValue;

		owner.ColorChanged += HandleColorChanged;
	}

	/// <inheritdoc/>
	bool IRangeValueProvider.IsReadOnly => !_slider.IsEffectivelyEnabled;

	/// <inheritdoc/>
	double IRangeValueProvider.Value => _slider.AutomationValue;

	/// <inheritdoc/>
	double IRangeValueProvider.Minimum => 0.0;

	/// <inheritdoc/>
	double IRangeValueProvider.Maximum => _slider.AutomationScaleEnd;

	/// <inheritdoc/>
	double IRangeValueProvider.SmallChange => _slider.AutomationSmallChange;

	/// <inheritdoc/>
	double IRangeValueProvider.LargeChange => _slider.AutomationLargeChange;

	/// <inheritdoc/>
	void IRangeValueProvider.SetValue(double value)
	{
		if (!_slider.IsEffectivelyEnabled)
			throw new InvalidOperationException("The slider is disabled.");

		_slider.SetAutomationValue(value);
	}

	/// <inheritdoc/>
	protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;

	/// <inheritdoc/>
	protected override string GetClassNameCore() => nameof(ColorSlider);

	/// <inheritdoc/>
	protected override string? GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : _slider.AutomationName;

	private void HandleColorChanged(object? sender, EventArgs e)
	{
		double previous = _announced;
		double current = _slider.AutomationValue;

		if (previous == current)
			return;

		_announced = current;

		RaisePropertyChangedEvent(RangeValuePatternIdentifiers.ValueProperty, previous, current);
	}
}
