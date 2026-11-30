using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Nickelony.Toolkit.NumericUpDown.Wpf.Tests;

/// <summary>
/// Verifies the drag to scrub of a realized field by calling the members that the events of the mouse call, so no test
/// moves the real pointer.
/// </summary>
[STATestClass]
public sealed class NumericUpDownScrubTests
{
	private const double Width = 200.0;
	private const double Height = 24.0;

	[TestMethod]
	public void APressWithoutADrag_IsAClick()
	{
		NumericUpDown field = Realized(new NumericUpDown());

		field.BeginPress(new Point(100.0, 10.0));
		field.MoveTo(new Point(101.0, 10.0), ModifierKeys.None);

		Assert.IsFalse(field.IsScrubbing);
		Assert.IsTrue(field.EndPress());
	}

	[TestMethod]
	public void ADragPastTheDragDistance_StartsAScrubAndTheNextMovesChangeTheValue()
	{
		NumericUpDown field = Realized(new NumericUpDown { Value = 50.0 });
		int started = 0;
		int completed = 0;

		field.ScrubStarted += (_, _) => started++;
		field.ScrubCompleted += (_, _) => completed++;

		field.BeginPress(new Point(100.0, 10.0));
		field.MoveTo(new Point(100.0 + SystemParameters.MinimumHorizontalDragDistance, 10.0), ModifierKeys.None);

		Assert.IsTrue(field.IsScrubbing);
		Assert.AreEqual(1, started);

		// The first move only starts the scrub, so the value changes from the position where it started.
		Assert.AreEqual(50.0, field.Value);

		field.MoveTo(new Point(120.0, 10.0), ModifierKeys.None);

		Assert.AreEqual(66.0, field.Value);

		Assert.IsFalse(field.EndPress());
		Assert.IsFalse(field.IsScrubbing);
		Assert.AreEqual(1, completed);
		Assert.AreEqual(66.0, field.Value);
	}

	[TestMethod]
	public void ADragToTheLeft_LowersTheValue()
	{
		NumericUpDown field = Realized(new NumericUpDown { Value = 50.0 });

		Scrub(field, from: 100.0, to: 80.0, ModifierKeys.None);

		Assert.AreEqual(50.0 - (20.0 - SystemParameters.MinimumHorizontalDragDistance), field.Value);
	}

	[TestMethod]
	public void Shift_ScrubsByTheLargeStepAndControlByATenthOfTheIncrement()
	{
		NumericUpDown coarse = Realized(new NumericUpDown { Value = 0.0, Increment = 1.0, LargeIncrement = 5.0 });
		NumericUpDown fine = Realized(new NumericUpDown { Value = 0.0, Increment = 1.0 });

		Scrub(coarse, from: 100.0, to: 120.0, ModifierKeys.Shift);
		Scrub(fine, from: 100.0, to: 120.0, ModifierKeys.Control);

		double travel = 20.0 - SystemParameters.MinimumHorizontalDragDistance;

		Assert.AreEqual(travel * 5.0, coarse.Value, 1e-9);
		Assert.AreEqual(travel * 0.1, fine.Value, 1e-9);
	}

	[TestMethod]
	public void TheSensitivity_ScalesTheChangeForEachPixel()
	{
		NumericUpDown field = Realized(new NumericUpDown { Value = 0.0, ScrubSensitivity = 0.5 });

		Scrub(field, from: 100.0, to: 120.0, ModifierKeys.None);

		Assert.AreEqual((20.0 - SystemParameters.MinimumHorizontalDragDistance) * 0.5, field.Value, 1e-9);
	}

	[TestMethod]
	public void AScrub_RoundsToTheDecimalPlacesAndStopsAtTheLimits()
	{
		NumericUpDown field = Realized(new NumericUpDown { Minimum = 0.0, Maximum = 10.0, Increment = 0.25, DecimalPlaces = 1 });

		Scrub(field, from: 10.0, to: 40.0, ModifierKeys.None);

		// A step of 0.25 on a grid of one decimal place is a step of 0.3, as the keys take it.
		double expected = Math.Truncate((30.0 - SystemParameters.MinimumHorizontalDragDistance) * 0.25 / 0.3) * 0.3;

		Assert.AreEqual(expected, field.Value, 1e-9);

		Scrub(field, from: 10.0, to: 190.0, ModifierKeys.None);
		Assert.AreEqual(10.0, field.Value);
	}

	[TestMethod]
	public void AScrubWithAWrapAround_CarriesPastTheMaximumBackToTheMinimum()
	{
		NumericUpDown field = Realized(new NumericUpDown { Minimum = 0.0, Maximum = 100.0, Value = 90.0, WrapAround = true });

		Scrub(field, from: 10.0, to: 40.0, ModifierKeys.None);

		// Ten steps reach 100, the next one lands on 0 as a key does, and each step after it adds one.
		double steps = 30.0 - SystemParameters.MinimumHorizontalDragDistance;

		Assert.AreEqual(steps - 11.0, field.Value, 1e-9);
	}

	[TestMethod]
	public void AScrub_KeepsABindingOfTheValue()
	{
		var source = new Bound { Number = 1.0 };
		var field = new NumericUpDown();

		System.Windows.Data.BindingOperations.SetBinding(
			field,
			NumericUpDown.ValueProperty,
			new System.Windows.Data.Binding(nameof(Bound.Number)) { Source = source }
		);

		Realized(field);

		Scrub(field, from: 100.0, to: 120.0, ModifierKeys.None);

		Assert.AreEqual(field.Value, source.Number);
		Assert.IsTrue(System.Windows.Data.BindingOperations.IsDataBound(field, NumericUpDown.ValueProperty));
	}

	[TestMethod]
	public void AScrubOfAFieldWithNoDecimalPlaces_StaysOnWholeNumbersAtAFractionalPixel()
	{
		NumericUpDown field = Realized(new NumericUpDown { Value = 25.0 });

		field.BeginPress(new Point(100.0, 10.0));
		field.MoveTo(new Point(100.0 + SystemParameters.MinimumHorizontalDragDistance, 10.0), ModifierKeys.None);

		// A screen at 125 percent reports a pixel as 0.8 of a unit.
		for (int pixel = 1; pixel <= 20; pixel++)
		{
			field.MoveTo(new Point(100.0 + SystemParameters.MinimumHorizontalDragDistance + (pixel * 0.8), 10.0), ModifierKeys.None);

			Assert.AreEqual(Math.Floor(field.Value), field.Value, $"pixel {pixel}");
		}

		_ = field.EndPress();
	}

	[TestMethod]
	public void AFineScrubOutAndBack_ReturnsToExactlyTheStartValue()
	{
		NumericUpDown field = Realized(new NumericUpDown { Minimum = -10.0, Maximum = 10.0, Value = 0.0 });
		double start = 100.0 + SystemParameters.MinimumHorizontalDragDistance;

		field.BeginPress(new Point(100.0, 10.0));
		field.MoveTo(new Point(start, 10.0), ModifierKeys.Control);
		field.MoveTo(new Point(start + 3.0, 10.0), ModifierKeys.Control);

		Assert.AreEqual(0.3, field.Value);

		field.MoveTo(new Point(start, 10.0), ModifierKeys.Control);

		Assert.AreEqual(0.0, field.Value);
		Assert.AreEqual("0", field.InputPart!.Text);

		_ = field.EndPress();
	}

	[TestMethod]
	public void AScrubWithAWrapAround_LandsOnTheOtherLimitAsTheKeysDoAndAShiftScrubStaysOnItsMultiples()
	{
		NumericUpDown angle = Realized(new NumericUpDown { Minimum = 0.0, Maximum = 359.0, WrapAround = true, Value = 357.0 });
		NumericUpDown coarse = Realized(
			new NumericUpDown { Minimum = 0.0, Maximum = 359.0, WrapAround = true, Value = 345.0, LargeIncrement = 15.0 }
		);

		double start = 100.0 + SystemParameters.MinimumHorizontalDragDistance;

		angle.BeginPress(new Point(100.0, 10.0));
		angle.MoveTo(new Point(start, 10.0), ModifierKeys.None);
		angle.MoveTo(new Point(start + 4.0, 10.0), ModifierKeys.None);

		Assert.AreEqual(1.0, angle.Value);

		coarse.BeginPress(new Point(100.0, 10.0));
		coarse.MoveTo(new Point(start, 10.0), ModifierKeys.Shift);
		coarse.MoveTo(new Point(start + 1.0, 10.0), ModifierKeys.Shift);

		Assert.AreEqual(0.0, coarse.Value);

		coarse.MoveTo(new Point(start + 3.0, 10.0), ModifierKeys.Shift);

		Assert.AreEqual(30.0, coarse.Value);

		_ = angle.EndPress();
		_ = coarse.EndPress();
	}

	[TestMethod]
	public void AHandlerThatDisablesTheFieldDuringAScrub_EndsTheScrubWithoutAnException()
	{
		NumericUpDown field = Realized(new NumericUpDown { Value = 50.0 });
		int completed = 0;

		field.ScrubCompleted += (_, _) => completed++;

		Scrub(field, from: 100.0, to: 110.0, ModifierKeys.None, end: false);

		field.ValueChanged += (_, _) => field.IsEnabled = false;

		field.MoveTo(new Point(130.0, 10.0), ModifierKeys.None);

		Assert.IsFalse(field.IsScrubbing);
		Assert.AreEqual(1, completed);
	}

	[TestMethod]
	public void ReleasingTheButtonAfterAClick_FocusesTheFieldAndSelectsItsNumber()
	{
		NumericUpDown field = Realized(new NumericUpDown { Value = 123.0 });

		field.BeginPress(new Point(100.0, 10.0));
		field.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, timestamp: 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = field });

		Assert.AreEqual(3, field.InputPart!.SelectionLength);
		Assert.IsFalse(field.IsScrubbing);
	}

	[TestMethod]
	public void ReleasingTheButtonAfterADrag_EndsTheScrubAndSelectsNothing()
	{
		NumericUpDown field = Realized(new NumericUpDown { Value = 123.0 });
		int completed = 0;

		field.ScrubCompleted += (_, _) => completed++;

		Scrub(field, from: 100.0, to: 120.0, ModifierKeys.None, end: false);
		field.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, timestamp: 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = field });

		Assert.IsFalse(field.IsScrubbing);
		Assert.AreEqual(1, completed);
		Assert.AreEqual(0, field.InputPart!.SelectionLength);
	}

	[TestMethod]
	public void LosingTheMouseCapture_EndsTheScrub()
	{
		NumericUpDown field = Realized(new NumericUpDown());
		int completed = 0;

		field.ScrubCompleted += (_, _) => completed++;

		Scrub(field, from: 100.0, to: 120.0, ModifierKeys.None, end: false);

		Assert.IsTrue(field.IsScrubbing);

		field.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, timestamp: 0) { RoutedEvent = Mouse.LostMouseCaptureEvent, Source = field });

		Assert.IsFalse(field.IsScrubbing);
		Assert.AreEqual(1, completed);
	}

	[TestMethod]
	public void AScrub_PaintsTheBorderWithTheScrubbingKeyAndTheCursorOfAResize()
	{
		NumericUpDown field = Realized(new NumericUpDown());
		Brush resting = field.BorderBrush;

		Scrub(field, from: 100.0, to: 120.0, ModifierKeys.None, end: false);

		Assert.AreNotSame(resting, field.BorderBrush);
		Assert.AreEqual(Color.FromRgb(0x00, 0x78, 0xD4), ((SolidColorBrush)field.BorderBrush).Color);
		Assert.AreEqual(Cursors.SizeWE, field.Cursor);

		_ = field.EndPress();

		Assert.AreSame(resting, field.BorderBrush);
	}

	[TestMethod]
	[TestCategory(TestCategories.InteractiveWindow)]
	public void TheDrag_GoesOnFromWhereTheCursorLandedWhenTheSystemClampedTheTarget()
	{
		var field = new NumericUpDown(new ScrubPrimitives(position => new Point(position.X - 40.0, position.Y)))
		{
			Minimum = -1000.0,
			Width = Width,
			Height = Height,
			HorizontalAlignment = HorizontalAlignment.Left,
			VerticalAlignment = VerticalAlignment.Top,
		};

		using HostWindow window = WpfToolkitTestHost.ShowInHostWindow(field);

		field.BeginPress(new Point(100.0, 10.0));
		field.MoveTo(new Point(110.0, 10.0), ModifierKeys.None);
		field.MoveTo(new Point(0.5, 10.0), ModifierKeys.None);

		double before = field.Value;
		double landedX = field.PointFromScreen(new Point(field.PointToScreen(new Point(Width - 2.0, 10.0)).X - 40.0, 0.0)).X;

		// The cursor stands 40 pixels left of the target, so a move to 3 pixels left of that counts as three pixels and not as the jump back.
		field.MoveTo(new Point(landedX - 3.0, 10.0), ModifierKeys.None);

		Assert.AreEqual(before - 3.0, field.Value, 1e-9);

		_ = field.EndPress();
	}

	[TestMethod]
	public void AScrubWithTheSmallestIncrement_NeverThrows()
	{
		NumericUpDown field = Realized(new NumericUpDown { Increment = NumericRules.MinIncrement, Value = 1.0 });

		Scrub(field, from: 100.0, to: 150.0, ModifierKeys.Control);
		Scrub(field, from: 100.0, to: 50.0, ModifierKeys.Shift);
		Scrub(field, from: 100.0, to: 150.0, ModifierKeys.None);
	}

	[TestMethod]
	public void MoveTo_BeforeAPressDoesNothing()
	{
		NumericUpDown field = Realized(new NumericUpDown { Value = 5.0 });

		field.MoveTo(new Point(190.0, 10.0), ModifierKeys.None);

		Assert.IsFalse(field.IsScrubbing);
		Assert.AreEqual(5.0, field.Value);
	}

	[TestMethod]
	public void DisablingTheField_EndsTheScrub()
	{
		NumericUpDown field = Realized(new NumericUpDown());
		int completed = 0;

		field.ScrubCompleted += (_, _) => completed++;

		Scrub(field, from: 100.0, to: 120.0, ModifierKeys.None, end: false);

		field.IsEnabled = false;

		Assert.IsFalse(field.IsScrubbing);
		Assert.AreEqual(1, completed);
	}

	[TestMethod]
	public void CanScrubFrom_NeedsAnEnabledFieldThatAllowsItAndAPressOnTheText()
	{
		NumericUpDown field = Realized(new NumericUpDown());

		Assert.IsTrue(field.CanScrubFrom(field.InputPart));
		Assert.IsFalse(field.CanScrubFrom(field.IncreasePart));
		Assert.IsFalse(field.CanScrubFrom(null));

		field.AllowScrubbing = false;
		Assert.IsFalse(field.CanScrubFrom(field.InputPart));

		field.AllowScrubbing = true;
		field.IsEnabled = false;
		Assert.IsFalse(field.CanScrubFrom(field.InputPart));
	}

	[TestMethod]
	[TestCategory(TestCategories.InteractiveWindow)]
	public void TheCursor_WrapsToTheOtherEdgeOfTheFieldWhenTheDragReachesOne()
	{
		List<Point> warps = [];

		var field = new NumericUpDown(new ScrubPrimitives(position => RecordAndAccept(warps, position)))
		{
			Minimum = -1000.0,
			Value = 50.0,
			Width = Width,
			Height = Height,
			HorizontalAlignment = HorizontalAlignment.Left,
			VerticalAlignment = VerticalAlignment.Top,
		};

		using HostWindow window = WpfToolkitTestHost.ShowInHostWindow(field);

		field.BeginPress(new Point(100.0, 10.0));
		field.MoveTo(new Point(110.0, 10.0), ModifierKeys.None);
		field.MoveTo(new Point(0.5, 10.0), ModifierKeys.None);

		Assert.HasCount(1, warps);
		Assert.AreEqual(field.PointToScreen(new Point(Width - 2.0, 10.0)), warps[0]);
		Assert.AreEqual(50.0 - 109.0, field.Value, 1e-9);

		// A position that was reported before the wrap is ignored, and one after it counts from the wrapped position.
		field.MoveTo(new Point(0.0, 10.0), ModifierKeys.None);
		Assert.AreEqual(50.0 - 109.0, field.Value, 1e-9);

		field.MoveTo(new Point(Width - 5.0, 10.0), ModifierKeys.None);
		Assert.AreEqual(50.0 - 109.0 - 3.0, field.Value, 1e-9);

		_ = field.EndPress();
	}

	[TestMethod]
	[TestCategory(TestCategories.InteractiveWindow)]
	public void TheCursor_IsNotWrappedAgainWhileTheSystemRefusesToMoveIt()
	{
		List<Point> warps = [];

		var field = new NumericUpDown(new ScrubPrimitives(position => RecordAndRefuse(warps, position)))
		{
			Minimum = -1000.0,
			Width = Width,
			Height = Height,
			HorizontalAlignment = HorizontalAlignment.Left,
			VerticalAlignment = VerticalAlignment.Top,
		};

		using HostWindow window = WpfToolkitTestHost.ShowInHostWindow(field);

		field.BeginPress(new Point(100.0, 10.0));
		field.MoveTo(new Point(110.0, 10.0), ModifierKeys.None);
		field.MoveTo(new Point(0.5, 10.0), ModifierKeys.None);

		// The cursor stayed where it was, so the next position counts as it is.
		field.MoveTo(new Point(0.0, 10.0), ModifierKeys.None);

		Assert.AreEqual(-110.0, field.Value, 1e-9);
		Assert.HasCount(2, warps);

		_ = field.EndPress();
	}

	private static Point? RecordAndAccept(List<Point> calls, Point position)
	{
		calls.Add(position);

		return position;
	}

	private static Point? RecordAndRefuse(List<Point> calls, Point position)
	{
		calls.Add(position);

		return null;
	}

	private static NumericUpDown Realized(NumericUpDown field)
	{
		field.Width = Width;
		field.Height = Height;

		_ = WpfToolkitTestHost.Realize(field);

		field.Measure(new Size(Width, Height));
		field.Arrange(new Rect(x: 0, y: 0, Width, Height));
		field.UpdateLayout();

		return field;
	}

	// Presses at one position, moves past the drag distance, and then moves to the end position.
	private static void Scrub(NumericUpDown field, double from, double to, ModifierKeys modifiers, bool end = true)
	{
		double direction = Math.Sign(to - from);

		field.BeginPress(new Point(from, 10.0));
		field.MoveTo(new Point(from + (direction * SystemParameters.MinimumHorizontalDragDistance), 10.0), modifiers);
		field.MoveTo(new Point(to, 10.0), modifiers);

		if (end)
			_ = field.EndPress();
	}

	private sealed class Bound
	{
		public double Number { get; set; }
	}
}
