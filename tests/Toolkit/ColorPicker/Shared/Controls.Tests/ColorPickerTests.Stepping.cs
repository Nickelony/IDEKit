using System.Globalization;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using TestHost = Nickelony.Testing.AvaloniaToolkitTestHost;

namespace Nickelony.Toolkit.ColorPicker.Avalonia.Tests;

#else
using System.Windows.Controls;
using System.Windows.Input;
using TestHost = Nickelony.Testing.WpfToolkitTestHost;

namespace Nickelony.Toolkit.ColorPicker.Wpf.Tests;

#endif // AVALONIA

public sealed partial class ColorPickerTests
{
	private static ColorPicker RealizedPicker(ArgbColor color, out IDisposable scope, double maxIntensity = 1.0)
	{
		var picker = new ColorPicker
		{
			Color = color,
			MaxIntensity = maxIntensity,
			IsExpanded = true,
		};

		scope = TestHost.Realize(picker);

		return picker;
	}

	// A picker in a window, which is the only place a field can hold the keyboard focus that the wheel needs.
	private static ColorPicker ShownPicker(ArgbColor color, out IDisposable window, double maxIntensity = 1.0, bool updateColorLive = false)
	{
		var picker = new ColorPicker
		{
			Color = color,
			MaxIntensity = maxIntensity,
			IsExpanded = true,
			UpdateColorLive = updateColorLive,
		};

		window = TestHost.ShowInHostWindow(picker);

		return picker;
	}

	private static bool Press(ColorPicker picker, Key key, TextBox? field, bool hasModifiers = false) =>
		picker.HandleKeyInput(key, isControlHeld: false, field, hasModifiers);

	private static void Focus(TextBox field)
	{
		if (!field.Focus() || !field.IsKeyboardFocusWithin)
			Assert.Inconclusive("The test session gives no keyboard focus to a field of a hosted window.");
	}

	// Turns the wheel over a field, as the engine routes it, and tells whether a handler took the turn; the field has the focus
	// unless the test says it has none.
	private static bool Turn(TextBox field, double notches, bool hasFocus = true)
	{
		if (hasFocus)
			Focus(field);

#if AVALONIA
		var args = new PointerWheelEventArgs(
			source: field,
			pointer: new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, isPrimary: true),
			rootVisual: field,
			rootVisualPosition: default,
			timestamp: 0UL,
			properties: new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.Other),
			modifiers: KeyModifiers.None,
			delta: new Vector(0.0, notches)
		)
		{
			RoutedEvent = InputElement.PointerWheelChangedEvent,
		};
#else
		var args = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, (int)(notches * 120.0))
		{
			RoutedEvent = System.Windows.UIElement.PreviewMouseWheelEvent,
			Source = field,
		};
#endif // AVALONIA

		field.RaiseEvent(args);

		return args.Handled;
	}

	[TestMethod]
	public void TheArrowKeys_StepAChannelFieldByOne_AndThePageKeysBySixteen_WithinTheRange()
	{
		ColorPicker picker = RealizedPicker(ArgbColor.FromRgb(100, 250, 3), out IDisposable scope);

		using (scope)
		{
			Assert.IsTrue(Press(picker, Key.Up, picker.RedFieldPart));
			Assert.AreEqual(101, picker.LiveColor.R);
			Assert.AreEqual("101", picker.RedFieldPart!.Text);

			Assert.IsTrue(Press(picker, Key.PageUp, picker.RedFieldPart));
			Assert.AreEqual(117, picker.LiveColor.R);

			Assert.IsTrue(Press(picker, Key.Down, picker.RedFieldPart));
			Assert.AreEqual(116, picker.LiveColor.R);

			Assert.IsTrue(Press(picker, Key.PageDown, picker.RedFieldPart));
			Assert.AreEqual(100, picker.LiveColor.R);

			Assert.IsTrue(Press(picker, Key.PageUp, picker.GreenFieldPart));
			Assert.AreEqual(255, picker.LiveColor.G, "The step stops at the top of the range.");

			Assert.IsTrue(Press(picker, Key.Up, picker.GreenFieldPart));
			Assert.AreEqual(255, picker.LiveColor.G);

			Assert.IsTrue(Press(picker, Key.PageDown, picker.BlueFieldPart));
			Assert.AreEqual(0, picker.LiveColor.B, "The step stops at the bottom of the range.");

			Assert.IsTrue(Press(picker, Key.Down, picker.BlueFieldPart));
			Assert.AreEqual("0", picker.BlueFieldPart!.Text);

			Assert.AreEqual(ArgbColor.FromRgb(100, 250, 3), picker.Color, "A step is a live change, and the commit is another gesture.");
		}
	}

	[TestMethod]
	public void TheAlphaField_StepsToo_AndAnOpaqueColorOnlyGoesDown()
	{
		ColorPicker picker = RealizedPicker(ArgbColor.Black, out IDisposable scope);

		using (scope)
		{
			Assert.IsTrue(Press(picker, Key.Up, picker.AlphaFieldPart));
			Assert.AreEqual(255, picker.LiveColor.A);

			Assert.IsTrue(Press(picker, Key.PageDown, picker.AlphaFieldPart));
			Assert.AreEqual(239, picker.LiveColor.A);
			Assert.AreEqual("239", picker.AlphaFieldPart!.Text);

			picker.IsAlphaEnabled = false;

			Assert.IsTrue(Press(picker, Key.Down, picker.AlphaFieldPart));
			Assert.AreEqual(255, picker.LiveColor.A, "A color without alpha stays opaque.");
		}
	}

	[TestMethod]
	public void TheIntensityField_StepsByOneAndByTen_WithinTheRangeOfThePicker()
	{
		ColorPicker picker = RealizedPicker(ArgbColor.Black, out IDisposable scope, maxIntensity: 12.0);

		using (scope)
		{
			Assert.IsTrue(Press(picker, Key.Up, picker.IntensityFieldPart));
			Assert.AreEqual(2.0, picker.LiveIntensity);
			Assert.AreEqual(2.0, picker.IntensitySliderPart!.Value);

			Assert.IsTrue(Press(picker, Key.PageUp, picker.IntensityFieldPart));
			Assert.AreEqual(12.0, picker.LiveIntensity);

			Assert.IsTrue(Press(picker, Key.PageUp, picker.IntensityFieldPart));
			Assert.AreEqual(12.0, picker.LiveIntensity, "The step stops at the maximum.");

			Assert.IsTrue(Press(picker, Key.Down, picker.IntensityFieldPart));
			Assert.AreEqual(11.0, picker.LiveIntensity);

			Assert.IsTrue(Press(picker, Key.PageDown, picker.IntensityFieldPart));
			Assert.AreEqual(1.0, picker.LiveIntensity);

			Assert.IsTrue(Press(picker, Key.PageDown, picker.IntensityFieldPart));
			Assert.AreEqual(1.0, picker.LiveIntensity, "The step stops at 1.");
			Assert.AreEqual(1.0, picker.Intensity);
		}
	}

	[TestMethod]
	public void AStep_StartsFromTheTypedTextWhenItIsAValue_AndFromTheLiveValueWhenItIsNot()
	{
		ColorPicker picker = RealizedPicker(ArgbColor.FromRgb(10, 20, 30), out IDisposable scope);

		using (scope)
		{
			picker.RedFieldPart!.Text = "40";

			Assert.IsTrue(Press(picker, Key.Up, picker.RedFieldPart));
			Assert.AreEqual(41, picker.LiveColor.R, "The typed text that no key applied yet is the start of the step.");

			picker.GreenFieldPart!.Text = "x";

			Assert.IsTrue(Press(picker, Key.Up, picker.GreenFieldPart));
			Assert.AreEqual(21, picker.LiveColor.G, "A text that is no value steps from the live value and is replaced.");
			Assert.AreEqual("21", picker.GreenFieldPart.Text);
			Assert.IsFalse(ColorPicker.GetIsInvalid(picker.GreenFieldPart));

			picker.BlueFieldPart!.Text = "300";

			Assert.IsTrue(Press(picker, Key.Up, picker.BlueFieldPart));
			Assert.AreEqual(31, picker.LiveColor.B, "A number outside the range is no value of the channel.");
		}
	}

	[TestMethod]
	public void TheHexField_AndAnyOtherKey_AreLeftAlone()
	{
		ColorPicker picker = RealizedPicker(ArgbColor.FromRgb(10, 20, 30), out IDisposable scope);

		using (scope)
		{
			Assert.IsFalse(Press(picker, Key.Up, picker.HexFieldPart), "The hex text has no step.");
			Assert.IsFalse(Press(picker, Key.Left, picker.RedFieldPart));
			Assert.IsFalse(Press(picker, Key.Up, field: null));
			Assert.IsFalse(Press(picker, Key.Up, new TextBox()), "A text box that is no part of the picker is not stepped.");
			Assert.AreEqual(ArgbColor.FromRgb(10, 20, 30), picker.LiveColor);
		}
	}

	[TestMethod]
	public void TheArrowKeys_StepEvenWhenNoEditIsPending_AndInAPicker_ThatIsNotInAPopup()
	{
		ColorPicker picker = RealizedPicker(ArgbColor.FromRgb(10, 20, 30), out IDisposable scope);

		using (scope)
		{
			Assert.IsFalse(picker.IsInPopup);
			Assert.IsTrue(Press(picker, Key.Up, picker.RedFieldPart));
			Assert.AreEqual(11, picker.LiveColor.R);
		}
	}

	[TestMethod]
	public void TheWheel_StepsTheFieldThatHasTheFocusByOneForEachNotch_AndHandlesTheTurn()
	{
		ColorPicker picker = ShownPicker(ArgbColor.FromRgb(10, 20, 30), out IDisposable scope);

		using (scope)
		{
			Assert.IsTrue(Turn(picker.RedFieldPart!, 1.0));
			Assert.AreEqual(11, picker.LiveColor.R);

			Assert.IsTrue(Turn(picker.RedFieldPart!, -3.0));
			Assert.AreEqual(8, picker.LiveColor.R);

			Assert.IsTrue(Turn(picker.BlueFieldPart!, 2.0));
			Assert.AreEqual(32, picker.LiveColor.B);

			Assert.IsTrue(Turn(picker.GreenFieldPart!, -100.0));
			Assert.AreEqual(0, picker.LiveColor.G, "The wheel stops at the bottom of the range.");
			Assert.AreEqual("0", picker.GreenFieldPart!.Text);
		}
	}

	[TestMethod]
	public void TheWheel_OfAFineDevice_AddsUpTheTurnsUntilTheyMakeANotch_AndStartsOverWhenItReversesOrTheFieldChanges()
	{
		ColorPicker picker = ShownPicker(ArgbColor.FromRgb(10, 20, 30), out IDisposable scope);

		using (scope)
		{
			Assert.IsTrue(Turn(picker.RedFieldPart!, 0.5));
			Assert.AreEqual(10, picker.LiveColor.R, "Half a notch makes no step, and the turn is still taken.");

			Assert.IsTrue(Turn(picker.RedFieldPart!, 0.5));
			Assert.AreEqual(11, picker.LiveColor.R);

			Assert.IsTrue(Turn(picker.RedFieldPart!, 0.75));
			Assert.IsTrue(Turn(picker.RedFieldPart!, -0.75));
			Assert.AreEqual(11, picker.LiveColor.R, "A turn the other way does not add to the one before it.");

			Assert.IsTrue(Turn(picker.RedFieldPart!, 0.5));
			Assert.IsTrue(Turn(picker.GreenFieldPart!, 0.5));
			Assert.AreEqual(20, picker.LiveColor.G, "Half a notch on one field does not carry into the next.");

			Assert.IsTrue(Turn(picker.GreenFieldPart!, 0.5));
			Assert.AreEqual(21, picker.LiveColor.G);
		}
	}

	[TestMethod]
	public void TheWheel_OverAFieldWithoutTheFocus_IsNotTaken_SoThePanelAroundThePickerScrolls_AndNothingChanges()
	{
		ColorPicker picker = ShownPicker(ArgbColor.FromRgb(10, 20, 30), out IDisposable scope, updateColorLive: true);

		using (scope)
		{
			Focus(picker.HexFieldPart!);

			Assert.IsFalse(Turn(picker.RedFieldPart!, 1.0, hasFocus: false), "The turn goes on to the scroller.");
			Assert.IsFalse(Turn(picker.RedFieldPart!, -2.0, hasFocus: false));
			Assert.AreEqual(ArgbColor.FromRgb(10, 20, 30), picker.LiveColor);
			Assert.AreEqual(ArgbColor.FromRgb(10, 20, 30), picker.Color, "A bound view model sees no change.");

			Assert.IsTrue(Turn(picker.RedFieldPart!, 1.0), "The same turn steps the field once it has the focus.");
			Assert.AreEqual(11, picker.Color.R);
		}
	}

	[TestMethod]
	public void TheWheel_StepsTheIntensityToo_AndTheStepsOfAFieldFollowColorWhenUpdateColorLiveIsSet()
	{
		ColorPicker picker = ShownPicker(ArgbColor.FromRgb(10, 20, 30), out IDisposable scope, maxIntensity: 4.0, updateColorLive: true);

		using (scope)
		{
			Assert.IsTrue(Turn(picker.IntensityFieldPart!, 2.0));
			Assert.AreEqual(3.0, picker.Intensity);

			Assert.IsTrue(Press(picker, Key.Up, picker.GreenFieldPart));
			Assert.AreEqual(ArgbColor.FromRgb(10, 21, 30), picker.Color);

			picker.Cancel();

			Assert.AreEqual(ArgbColor.FromRgb(10, 20, 30), picker.Color);
			Assert.AreEqual(1.0, picker.Intensity);
		}
	}

	[TestMethod]
	public void AKeyWithAModifier_StaysWithTheTextBox_SoShiftAndArrowStillSelectsInTheField()
	{
		ColorPicker picker = RealizedPicker(ArgbColor.FromRgb(10, 20, 30), out IDisposable scope);

		using (scope)
		{
			Assert.IsFalse(Press(picker, Key.Up, picker.RedFieldPart, hasModifiers: true));
			Assert.IsFalse(Press(picker, Key.PageDown, picker.IntensityFieldPart, hasModifiers: true));
			Assert.AreEqual(ArgbColor.FromRgb(10, 20, 30), picker.LiveColor);

			Assert.IsTrue(Press(picker, Key.Up, picker.RedFieldPart));
			Assert.AreEqual(11, picker.LiveColor.R);
		}
	}
}
