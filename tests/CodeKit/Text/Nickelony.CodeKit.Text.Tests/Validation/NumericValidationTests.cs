namespace Nickelony.CodeKit.Text.Tests;

/// <summary>
/// Pins what each numeric validator accepts, what it rejects, and the message and parameter name of the exception.
/// </summary>
[TestClass]
public sealed class NumericValidationTests
{
	[TestMethod]
	[DataRow(0.0)]
	[DataRow(1.5)]
	[DataRow(-1.5)]
	[DataRow(double.MaxValue)]
	[DataRow(double.MinValue)]
	public void ValidateFinite_AcceptsEveryFiniteValue(double value) => Assert.AreEqual(value, NumericValidation.ValidateFinite(value, "value"));

	[TestMethod]
	[DataRow(double.NaN)]
	[DataRow(double.PositiveInfinity)]
	[DataRow(double.NegativeInfinity)]
	public void ValidateFinite_RejectsNaNAndInfinity(double value)
	{
		ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => NumericValidation.ValidateFinite(value, "offset"));

		Assert.AreEqual("offset", exception.ParamName);
		Assert.AreEqual(value, exception.ActualValue);
		Assert.Contains("The value must be finite.", exception.Message);
	}

	[TestMethod]
	[DataRow(0.0, true)]
	[DataRow(2.5, true)]
	[DataRow(double.MaxValue, true)]
	[DataRow(-0.001, false)]
	[DataRow(double.NaN, false)]
	[DataRow(double.PositiveInfinity, false)]
	[DataRow(double.NegativeInfinity, false)]
	public void IsFiniteNonNegative_AcceptsZeroAndPositiveFiniteValues(double value, bool expected) =>
		Assert.AreEqual(expected, NumericValidation.IsFiniteNonNegative(value));

	[TestMethod]
	[DataRow(0.0)]
	[DataRow(2.5)]
	public void ValidateFiniteNonNegative_ReturnsTheAcceptedValue(double value) =>
		Assert.AreEqual(value, NumericValidation.ValidateFiniteNonNegative(value, "value"));

	[TestMethod]
	[DataRow(-0.001)]
	[DataRow(double.NaN)]
	[DataRow(double.PositiveInfinity)]
	[DataRow(double.NegativeInfinity)]
	public void ValidateFiniteNonNegative_RejectsNegativeNaNAndInfinity(double value)
	{
		ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			NumericValidation.ValidateFiniteNonNegative(value, "spacing")
		);

		Assert.AreEqual("spacing", exception.ParamName);
		Assert.AreEqual(value, exception.ActualValue);
		Assert.Contains("The value must be finite and non-negative.", exception.Message);
	}

	[TestMethod]
	[DataRow(0.001, true)]
	[DataRow(double.MaxValue, true)]
	[DataRow(0.0, false)]
	[DataRow(-1.0, false)]
	[DataRow(double.NaN, false)]
	[DataRow(double.PositiveInfinity, false)]
	[DataRow(double.NegativeInfinity, false)]
	public void IsFinitePositive_AcceptsOnlyFiniteValuesAboveZero(double value, bool expected) =>
		Assert.AreEqual(expected, NumericValidation.IsFinitePositive(value));

	[TestMethod]
	public void ValidateFinitePositive_ReturnsTheAcceptedValue() => Assert.AreEqual(0.25, NumericValidation.ValidateFinitePositive(0.25, "value"));

	[TestMethod]
	[DataRow(0.0)]
	[DataRow(-1.0)]
	[DataRow(double.NaN)]
	[DataRow(double.PositiveInfinity)]
	[DataRow(double.NegativeInfinity)]
	public void ValidateFinitePositive_RejectsZeroNegativeNaNAndInfinity(double value)
	{
		ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			NumericValidation.ValidateFinitePositive(value, "width")
		);

		Assert.AreEqual("width", exception.ParamName);
		Assert.AreEqual(value, exception.ActualValue);
		Assert.Contains("The value must be finite and greater than zero.", exception.Message);
	}

	[TestMethod]
	[DataRow(0.001)]
	[DataRow(double.PositiveInfinity)]
	public void ValidatePositive_AcceptsValuesAboveZeroIncludingPositiveInfinity(double value) =>
		Assert.AreEqual(value, NumericValidation.ValidatePositive(value, "value"));

	[TestMethod]
	[DataRow(0.0)]
	[DataRow(-1.0)]
	[DataRow(double.NaN)]
	[DataRow(double.NegativeInfinity)]
	public void ValidatePositive_RejectsZeroNegativeAndNaN(double value)
	{
		ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			NumericValidation.ValidatePositive(value, "maxWidth")
		);

		Assert.AreEqual("maxWidth", exception.ParamName);
		Assert.AreEqual(value, exception.ActualValue);
		Assert.Contains("The value must be greater than zero.", exception.Message);
	}

	[TestMethod]
	public void ValidateNonNegative_AcceptsZeroAndPositiveDelays()
	{
		Assert.AreEqual(TimeSpan.Zero, NumericValidation.ValidateNonNegative(TimeSpan.Zero, "delay"));
		Assert.AreEqual(TimeSpan.FromSeconds(2.0), NumericValidation.ValidateNonNegative(TimeSpan.FromSeconds(2.0), "delay"));
	}

	[TestMethod]
	public void ValidateNonNegative_RejectsANegativeDelay()
	{
		var delay = TimeSpan.FromMilliseconds(-1.0);

		ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			NumericValidation.ValidateNonNegative(delay, "debounce")
		);

		Assert.AreEqual("debounce", exception.ParamName);
		Assert.AreEqual(delay, exception.ActualValue);
		Assert.Contains("The value must not be negative.", exception.Message);
	}

	[TestMethod]
	public void EveryValidator_WithANullParameterName_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => NumericValidation.ValidateFinite(1.0, null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => NumericValidation.ValidateFiniteNonNegative(1.0, null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => NumericValidation.ValidateFinitePositive(1.0, null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => NumericValidation.ValidatePositive(1.0, null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => NumericValidation.ValidateNonNegative(TimeSpan.Zero, null!));
	}
}
