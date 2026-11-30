using System.Windows;

namespace Nickelony.Toolkit.NumericUpDown.Wpf.Tests;

/// <summary>Verifies the validation and the coercion of the properties of the field, which need no template.</summary>
[STATestClass]
public sealed class NumericUpDownValueTests
{
	[TestMethod]
	public void TheDefaults_AreAnOpenRangeOfIntegersStepByOne()
	{
		var field = new NumericUpDown();

		Assert.AreEqual(0.0, field.Value);
		Assert.AreEqual(double.MinValue, field.Minimum);
		Assert.AreEqual(double.MaxValue, field.Maximum);
		Assert.AreEqual(1.0, field.Increment);
		Assert.AreEqual(0.0, field.LargeIncrement);
		Assert.AreEqual(-1, field.DecimalPlaces);
		Assert.IsNull(field.FormatString);
		Assert.IsNull(field.Culture);
		Assert.IsFalse(field.WrapAround);
		Assert.IsTrue(field.AllowMouseWheel);
		Assert.IsFalse(field.RequireFocusForMouseWheel);
		Assert.AreEqual(TimeSpan.FromMilliseconds(400), field.RepeatDelay);
		Assert.AreEqual(TimeSpan.FromMilliseconds(60), field.RepeatInterval);
		Assert.IsTrue(field.AllowScrubbing);
		Assert.AreEqual(1.0, field.ScrubSensitivity);
		Assert.IsFalse(field.IsScrubbing);
	}

	[TestMethod]
	public void AValueOutsideTheRange_IsCoercedToTheNearestLimit()
	{
		var field = new NumericUpDown { Minimum = 0.0, Maximum = 10.0 };

		field.Value = 50.0;
		Assert.AreEqual(10.0, field.Value);

		field.Value = -5.0;
		Assert.AreEqual(0.0, field.Value);
	}

	[TestMethod]
	public void ARaisedMinimum_PullsTheValueUpAndALoweredOneGivesTheAssignedValueBack()
	{
		var field = new NumericUpDown { Value = 5.0 };

		field.Minimum = 10.0;
		Assert.AreEqual(10.0, field.Value);

		field.Minimum = 0.0;
		Assert.AreEqual(5.0, field.Value);
	}

	[TestMethod]
	public void ALoweredMaximum_PullsTheValueDown()
	{
		var field = new NumericUpDown { Value = 80.0 };

		field.Maximum = 50.0;

		Assert.AreEqual(50.0, field.Value);
	}

	[TestMethod]
	public void TheMaximum_NeverFallsBelowTheMinimum()
	{
		var field = new NumericUpDown { Minimum = 10.0 };

		field.Maximum = 5.0;
		Assert.AreEqual(10.0, field.Maximum);

		field.Minimum = 0.0;
		Assert.AreEqual(5.0, field.Maximum);
	}

	[TestMethod]
	public void TheDecimalPlaces_RoundTheValueAndRoundItAgainWhenTheyChange()
	{
		var field = new NumericUpDown { DecimalPlaces = 1 };

		field.Value = 1.26;
		Assert.AreEqual(1.3, field.Value);

		field.DecimalPlaces = 0;
		Assert.AreEqual(1.0, field.Value);
	}

	[TestMethod]
	public void AChangeOfTheValue_RaisesTheEventOncePerChange()
	{
		var field = new NumericUpDown { Minimum = 0.0, Maximum = 10.0 };
		int raised = 0;

		field.ValueChanged += (_, _) => raised++;

		field.Value = 3.0;
		field.Value = 3.0;
		field.Value = 30.0;
		field.Value = 10.0;

		Assert.AreEqual(2, raised);
	}

	[TestMethod]
	[DataRow(nameof(NumericUpDown.Value), double.NaN)]
	[DataRow(nameof(NumericUpDown.Value), double.PositiveInfinity)]
	[DataRow(nameof(NumericUpDown.Minimum), double.NaN)]
	[DataRow(nameof(NumericUpDown.Maximum), double.NegativeInfinity)]
	[DataRow(nameof(NumericUpDown.Increment), 0.0)]
	[DataRow(nameof(NumericUpDown.Increment), -1.0)]
	[DataRow(nameof(NumericUpDown.Increment), 1e-16)]
	[DataRow(nameof(NumericUpDown.LargeIncrement), 1e-20)]
	[DataRow(nameof(NumericUpDown.LargeIncrement), -1.0)]
	[DataRow(nameof(NumericUpDown.ScrubSensitivity), 0.0)]
	[DataRow(nameof(NumericUpDown.ScrubSensitivity), double.NaN)]
	public void ADoubleProperty_RefusesANumberThatItsRuleRejects(string property, double value)
	{
		var field = new NumericUpDown();

		Assert.Throws<ArgumentException>(() => field.SetValue(DependencyPropertyOf(property), value));
	}

	[TestMethod]
	[DataRow(nameof(NumericUpDown.DecimalPlaces), -2)]
	[DataRow(nameof(NumericUpDown.DecimalPlaces), 16)]
	public void AnIntegerProperty_RefusesANumberThatItsRuleRejects(string property, int value)
	{
		var field = new NumericUpDown();

		Assert.Throws<ArgumentException>(() => field.SetValue(DependencyPropertyOf(property), value));
	}

	[TestMethod]
	public void TheSmallestIncrement_IsAccepted()
	{
		var field = new NumericUpDown { Increment = NumericRules.MinIncrement, LargeIncrement = NumericRules.MinIncrement };

		Assert.AreEqual(NumericRules.MinIncrement, field.Increment);
	}

	[TestMethod]
	public void TheRepeatTiming_RefusesATimeThatItsRuleRejects()
	{
		var field = new NumericUpDown();

		Assert.Throws<ArgumentException>(() => field.RepeatDelay = TimeSpan.FromMilliseconds(-1));
		Assert.Throws<ArgumentException>(() => field.RepeatDelay = TimeSpan.FromDays(60));
		Assert.Throws<ArgumentException>(() => field.RepeatInterval = TimeSpan.Zero);
		Assert.Throws<ArgumentException>(() => field.RepeatInterval = TimeSpan.FromMilliseconds(0.5));
		Assert.Throws<ArgumentException>(() => field.RepeatInterval = TimeSpan.FromDays(60));

		field.RepeatDelay = TimeSpan.Zero;
		field.RepeatInterval = TimeSpan.FromMilliseconds(1);
	}

	[TestMethod]
	public void AChangeOfTheValue_ReportsTheOldAndTheNewValue()
	{
		var field = new NumericUpDown { Minimum = 0.0, Maximum = 10.0, Value = 2.0 };
		List<(double Old, double New)> reported = [];

		field.ValueChanged += (_, e) => reported.Add((e.OldValue, e.NewValue));

		field.Value = 5.0;
		field.Value = 50.0;
		field.Minimum = 6.0;

		CollectionAssert.AreEqual(new[] { (2.0, 5.0), (5.0, 10.0) }, reported);
	}

	[TestMethod]
	public void TheEventArgs_HoldTheTwoValues()
	{
		var args = new ValueChangedEventArgs(oldValue: 1.5, newValue: 2.5);

		Assert.AreEqual(1.5, args.OldValue);
		Assert.AreEqual(2.5, args.NewValue);
	}

	[TestMethod]
	public void TheFormatString_RefusesAFormatThatADoubleCannotUse()
	{
		var field = new NumericUpDown();

		Assert.Throws<ArgumentException>(() => field.FormatString = "X2");

		field.FormatString = "0.00";
		field.FormatString = null;
	}

	[TestMethod]
	[DataRow(nameof(NumericUpDown.DecimalPlaces), 0)]
	[DataRow(nameof(NumericUpDown.DecimalPlaces), 15)]
	public void AnIntegerProperty_AcceptsItsBoundaries(string property, int value)
	{
		var field = new NumericUpDown();

		field.SetValue(DependencyPropertyOf(property), value);

		Assert.AreEqual(value, field.GetValue(DependencyPropertyOf(property)));
	}

	private static DependencyProperty DependencyPropertyOf(string name) =>
		(DependencyProperty)typeof(NumericUpDown).GetField(name + "Property")!.GetValue(null)!;
}
