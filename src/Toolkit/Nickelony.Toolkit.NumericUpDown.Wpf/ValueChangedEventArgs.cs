namespace Nickelony.Toolkit.NumericUpDown.Wpf;

/// <summary>Carries the number that a numeric field held before a change and the number it holds after it.</summary>
public sealed class ValueChangedEventArgs : EventArgs
{
	/// <param name="oldValue">The number before the change.</param>
	/// <param name="newValue">The number after the change.</param>
	public ValueChangedEventArgs(double oldValue, double newValue)
	{
		OldValue = oldValue;
		NewValue = newValue;
	}

	/// <summary>The number before the change.</summary>
	public double OldValue { get; }

	/// <summary>The number after the change.</summary>
	public double NewValue { get; }
}
