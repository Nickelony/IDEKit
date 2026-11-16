using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;

namespace Nickelony.Toolkit.ColorPicker.Wpf;

/// <summary>
/// Exposes a color slider as a slider whose range value is its channel, so a screen reader reads it and a client
/// sets it.
/// </summary>
/// <remarks>
/// The scale is the one of the numeric fields of the picker: degrees for the hue, percent for the saturation
/// and the value, and 0 to 255 for the other channels. The name is the <c>AutomationProperties.Name</c> that the host
/// or the template sets, and the channel without one.
/// </remarks>
internal sealed class ColorSliderAutomationPeer : FrameworkElementAutomationPeer, IRangeValueProvider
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
	bool IRangeValueProvider.IsReadOnly => !IsEnabled();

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
	public override object? GetPattern(PatternInterface patternInterface) =>
		patternInterface == PatternInterface.RangeValue ? this : base.GetPattern(patternInterface);

	/// <inheritdoc/>
	void IRangeValueProvider.SetValue(double value)
	{
		if (!IsEnabled())
			throw new ElementNotEnabledException();

		_slider.SetAutomationValue(value);
	}

	/// <inheritdoc/>
	protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;

	/// <inheritdoc/>
	protected override string GetClassNameCore() => nameof(ColorSlider);

	/// <inheritdoc/>
	protected override string GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : _slider.AutomationName;

	/// <inheritdoc/>
	protected override AutomationOrientation GetOrientationCore() => AutomationOrientation.Horizontal;

	private void HandleColorChanged(object? sender, EventArgs e)
	{
		double previous = _announced;
		double current = _slider.AutomationValue;

		if (previous == current)
			return;

		_announced = current;

		if (ListenerExists(AutomationEvents.PropertyChanged))
			RaisePropertyChangedEvent(RangeValuePatternIdentifiers.ValueProperty, previous, current);
	}
}
