using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;

namespace Nickelony.Toolkit.ColorPicker.Wpf;

/// <summary>
/// Exposes a color square as one element whose value is its saturation and its value, so a screen reader reads
/// both and a client sets both.
/// </summary>
/// <remarks>
/// UI Automation has no pattern for two axes,
/// and the square takes the focus as one element whose arrow keys move both axes. The value pattern therefore carries
/// both as text, saturation first and value second, in percent: <c>80%, 55%</c>. A client sets both with one text,
/// which is one change of the color. The control type is custom, because the slider type requires a range value
/// that one number cannot give.
/// </remarks>
internal sealed class ColorSquareAutomationPeer : FrameworkElementAutomationPeer, IValueProvider
{
	private readonly ColorSquare _square;

	private string _announced;

	internal ColorSquareAutomationPeer(ColorSquare owner)
		: base(owner)
	{
		_square = owner;
		_announced = owner.AutomationValueText;

		owner.ColorChanged += HandleColorChanged;
	}

	/// <inheritdoc/>
	bool IValueProvider.IsReadOnly => !IsEnabled();

	/// <inheritdoc/>
	string IValueProvider.Value => _square.AutomationValueText;

	/// <inheritdoc/>
	public override object? GetPattern(PatternInterface patternInterface) =>
		patternInterface == PatternInterface.Value ? this : base.GetPattern(patternInterface);

	/// <inheritdoc/>
	void IValueProvider.SetValue(string value)
	{
		if (!IsEnabled())
			throw new ElementNotEnabledException();

		_square.SetAutomationValueText(value);
	}

	/// <inheritdoc/>
	protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Custom;

	/// <inheritdoc/>
	protected override string GetClassNameCore() => nameof(ColorSquare);

	/// <inheritdoc/>
	protected override string GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : ColorSquare.AutomationName;

	private void HandleColorChanged(object? sender, EventArgs e)
	{
		string previous = _announced;
		string current = _square.AutomationValueText;

		if (previous == current)
			return;

		_announced = current;

		if (ListenerExists(AutomationEvents.PropertyChanged))
			RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, previous, current);
	}
}
