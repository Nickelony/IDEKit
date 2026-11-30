using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;

namespace Nickelony.Toolkit.NumericUpDown.Wpf.Tests;

/// <summary>Verifies the automation peer: the control type, the range value pattern and the tree of the peer.</summary>
[STATestClass]
public sealed class NumericUpDownAutomationTests
{
	[TestMethod]
	public void ThePeer_IsASpinnerWithTheRangeValuePattern()
	{
		NumericUpDown field = Realized(new NumericUpDown());

		AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(field);

		Assert.IsInstanceOfType<NumericUpDownAutomationPeer>(peer);
		Assert.AreEqual(AutomationControlType.Spinner, peer.GetAutomationControlType());
		Assert.AreEqual(nameof(NumericUpDown), peer.GetClassName());
		Assert.IsNotNull(peer.GetPattern(PatternInterface.RangeValue));
	}

	[TestMethod]
	public void TheRangeValuePattern_ReportsTheRangeTheNumberAndTheSteps()
	{
		NumericUpDown field = Realized(
			new NumericUpDown
			{
				Minimum = -5.0,
				Maximum = 50.0,
				Value = 12.0,
				Increment = 2.0,
				LargeIncrement = 8.0,
			}
		);

		IRangeValueProvider range = RangeOf(field);

		Assert.AreEqual(-5.0, range.Minimum);
		Assert.AreEqual(50.0, range.Maximum);
		Assert.AreEqual(12.0, range.Value);
		Assert.AreEqual(2.0, range.SmallChange);
		Assert.AreEqual(8.0, range.LargeChange);
		Assert.IsFalse(range.IsReadOnly);
	}

	[TestMethod]
	public void TheLargeChange_IsTenIncrementsWhileTheLargeIncrementIsNotSet()
	{
		NumericUpDown field = Realized(new NumericUpDown { Increment = 0.5 });

		Assert.AreEqual(5.0, RangeOf(field).LargeChange);
	}

	[TestMethod]
	public void SetValue_ChangesTheNumberAndTheText()
	{
		NumericUpDown field = Realized(new NumericUpDown { Minimum = 0.0, Maximum = 10.0 });

		RangeOf(field).SetValue(7.0);

		Assert.AreEqual(7.0, field.Value);
		Assert.AreEqual("7", field.InputPart!.Text);
	}

	[TestMethod]
	[DataRow(-1.0)]
	[DataRow(11.0)]
	[DataRow(double.NaN)]
	[DataRow(double.PositiveInfinity)]
	public void SetValue_RefusesANumberOutsideTheRangeInsteadOfCoercingIt(double value)
	{
		NumericUpDown field = Realized(new NumericUpDown { Minimum = 0.0, Maximum = 10.0, Value = 3.0 });

		Assert.Throws<ArgumentOutOfRangeException>(() => RangeOf(field).SetValue(value));
		Assert.AreEqual(3.0, field.Value);
	}

	[TestMethod]
	public void ADisabledField_IsReadOnlyAndRefusesSetValue()
	{
		NumericUpDown field = Realized(new NumericUpDown { IsEnabled = false });

		IRangeValueProvider range = RangeOf(field);

		Assert.IsTrue(range.IsReadOnly);
		Assert.Throws<ElementNotEnabledException>(() => range.SetValue(1.0));
	}

	[TestMethod]
	public void TheSpinnerButtons_AreNotInTheTreeOfThePeer()
	{
		NumericUpDown field = Realized(new NumericUpDown());

		AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(field);

		IList<AutomationPeer>? children = peer.GetChildren();

		Assert.IsNotNull(children);
		Assert.IsNotEmpty(children);
		Assert.IsFalse(children.Any(child => child.GetAutomationControlType() == AutomationControlType.Button));
	}

	private static IRangeValueProvider RangeOf(NumericUpDown field) =>
		(IRangeValueProvider)UIElementAutomationPeer.CreatePeerForElement(field).GetPattern(PatternInterface.RangeValue)!;

	private static NumericUpDown Realized(NumericUpDown field)
	{
		field.Width = 200.0;
		field.Height = 24.0;

		_ = WpfToolkitTestHost.Realize(field);

		field.Measure(new Size(200.0, 24.0));
		field.Arrange(new Rect(x: 0, y: 0, 200.0, 24.0));
		field.UpdateLayout();

		return field;
	}
}
