using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls.Primitives;

namespace Nickelony.Toolkit.NumericUpDown.Wpf;

/// <summary>
/// Exposes a numeric field as a spinner whose range value is its number, so a screen reader reads it and a client sets it.
/// </summary>
/// <remarks>
/// The small change is the increment and the large change is the large step. A client that sets a number outside the
/// limits gets an <see cref="ArgumentOutOfRangeException"/>, as the range value pattern asks, and the field never coerces it.
/// The name is the <c>AutomationProperties.Name</c> that the host sets, which the template also gives to the text box. The
/// spinner buttons are not in the tree of the peer, because the range value pattern steps the number by the small and
/// the large change.
/// </remarks>
internal sealed class NumericUpDownAutomationPeer : FrameworkElementAutomationPeer, IRangeValueProvider
{
	private readonly NumericUpDown _field;

	internal NumericUpDownAutomationPeer(NumericUpDown owner)
		: base(owner)
	{
		_field = owner;
	}

	/// <inheritdoc/>
	bool IRangeValueProvider.IsReadOnly => !IsEnabled();

	/// <inheritdoc/>
	double IRangeValueProvider.Value => _field.Value;

	/// <inheritdoc/>
	double IRangeValueProvider.Minimum => _field.Minimum;

	/// <inheritdoc/>
	double IRangeValueProvider.Maximum => _field.Maximum;

	/// <inheritdoc/>
	double IRangeValueProvider.SmallChange => _field.Increment;

	/// <inheritdoc/>
	double IRangeValueProvider.LargeChange => NumericRules.LargeStep(_field.Increment, _field.LargeIncrement);

	/// <inheritdoc/>
	public override object? GetPattern(PatternInterface patternInterface) =>
		patternInterface == PatternInterface.RangeValue ? this : base.GetPattern(patternInterface);

	/// <inheritdoc/>
	void IRangeValueProvider.SetValue(double value)
	{
		if (!IsEnabled())
			throw new ElementNotEnabledException();

		if (!double.IsFinite(value) || value < _field.Minimum || value > _field.Maximum)
			throw new ArgumentOutOfRangeException(nameof(value), value, "The value is outside the range of the field.");

		_field.SetAutomationValue(value);
	}

	/// <summary>Tells the clients of UI Automation that the number changed.</summary>
	internal void RaiseValueChanged(double oldValue, double newValue)
	{
		if (ListenerExists(AutomationEvents.PropertyChanged))
			RaisePropertyChangedEvent(RangeValuePatternIdentifiers.ValueProperty, oldValue, newValue);
	}

	/// <inheritdoc/>
	protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Spinner;

	/// <inheritdoc/>
	protected override string GetClassNameCore() => nameof(NumericUpDown);

	/// <inheritdoc/>
	protected override List<AutomationPeer>? GetChildrenCore()
	{
		List<AutomationPeer>? children = base.GetChildrenCore();

		children?.RemoveAll(child => child is UIElementAutomationPeer { Owner: ButtonBase });

		return children;
	}
}
