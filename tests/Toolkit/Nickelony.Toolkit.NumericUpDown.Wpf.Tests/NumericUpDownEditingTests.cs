using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;

namespace Nickelony.Toolkit.NumericUpDown.Wpf.Tests;

/// <summary>
/// Verifies the text, the keys, the wheel and the spinner buttons of a realized field, by calling the same members that the
/// events of the keyboard and the mouse call.
/// </summary>
[STATestClass]
public sealed class NumericUpDownEditingTests
{
	private static readonly CultureInfo s_german = CultureInfo.GetCultureInfo("de-DE");

	[TestMethod]
	public void Realize_FindsEveryPartOfTheDefaultTemplate()
	{
		var field = new NumericUpDown();

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		Assert.IsNotNull(field.InputPart);
		Assert.IsNotNull(field.IncreasePart);
		Assert.IsNotNull(field.DecreasePart);
	}

	[TestMethod]
	public void ATemplateWithoutTheInput_LeavesTheFieldWorkingAndWritesNoText()
	{
		var field = new NumericUpDown { Template = new ControlTemplate(typeof(NumericUpDown)) { VisualTree = new FrameworkElementFactory(typeof(Border)) } };

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		Assert.IsNull(field.InputPart);

		field.Value = 4.0;

		Assert.IsFalse(field.HandleKey(Key.Enter, ModifierKeys.None));
		Assert.IsTrue(field.HandleKey(Key.Up, ModifierKeys.None));
		Assert.AreEqual(5.0, field.Value);
	}

	[TestMethod]
	public void TheText_ShowsTheValueInTheCultureOfTheField()
	{
		var field = new NumericUpDown { Culture = s_german, DecimalPlaces = 2, Value = 1.5 };

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		Assert.AreEqual("1,50", field.InputPart!.Text);

		field.Culture = CultureInfo.GetCultureInfo("en-US");

		Assert.AreEqual("1.50", field.InputPart.Text);
	}

	[TestMethod]
	public void TheText_FollowsTheValueTheFormatStringAndTheDecimalPlaces()
	{
		var field = new NumericUpDown { Culture = CultureInfo.InvariantCulture };

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		field.Value = 2.5;
		Assert.AreEqual("2.5", field.InputPart!.Text);

		field.DecimalPlaces = 2;
		Assert.AreEqual("2.50", field.InputPart.Text);

		field.FormatString = "0.0";
		Assert.AreEqual("2.5", field.InputPart.Text);

		field.FormatString = null;
		field.Value = 7.0;
		Assert.AreEqual("7.00", field.InputPart.Text);
	}

	[TestMethod]
	public void Enter_ReadsTheTypedNumberInTheCultureAndStaysUnhandled()
	{
		var field = new NumericUpDown { Culture = s_german };

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		field.InputPart!.Text = "12,5";

		Assert.IsFalse(field.HandleKey(Key.Enter, ModifierKeys.None));
		Assert.AreEqual(12.5, field.Value);
		Assert.AreEqual("12,5", field.InputPart.Text);
	}

	[TestMethod]
	public void Enter_PutsBackTextThatIsNoNumber()
	{
		var field = new NumericUpDown { Culture = CultureInfo.InvariantCulture, Value = 3.0 };

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		field.InputPart!.Text = "abc";
		_ = field.HandleKey(Key.Enter, ModifierKeys.None);

		Assert.AreEqual(3.0, field.Value);
		Assert.AreEqual("3", field.InputPart.Text);
	}

	[TestMethod]
	public void Enter_KeepsATypedNumberInsideTheRangeAndRoundsIt()
	{
		var field = new NumericUpDown
		{
			Culture = CultureInfo.InvariantCulture,
			Minimum = 0.0,
			Maximum = 10.0,
			DecimalPlaces = 1,
		};

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		field.InputPart!.Text = "50";
		_ = field.HandleKey(Key.Enter, ModifierKeys.None);

		Assert.AreEqual(10.0, field.Value);
		Assert.AreEqual("10.0", field.InputPart.Text);

		field.InputPart.Text = "2.26";
		_ = field.HandleKey(Key.Enter, ModifierKeys.None);

		Assert.AreEqual(2.3, field.Value);
	}

	[TestMethod]
	public void Enter_WritesTheNumberTheFieldHoldsToABoundSource()
	{
		var source = new ValueSource { Number = 1.0 };
		var field = new NumericUpDown { Culture = CultureInfo.InvariantCulture, Minimum = 0.0, Maximum = 10.0, DecimalPlaces = 1 };

		BindingOperations.SetBinding(field, NumericUpDown.ValueProperty, new Binding(nameof(ValueSource.Number)) { Source = source });

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		field.InputPart!.Text = "50";
		_ = field.HandleKey(Key.Enter, ModifierKeys.None);

		Assert.AreEqual(10.0, field.Value);
		Assert.AreEqual(10.0, source.Number);

		field.InputPart.Text = "2.26";
		_ = field.HandleKey(Key.Enter, ModifierKeys.None);

		Assert.AreEqual(2.3, field.Value);
		Assert.AreEqual(2.3, source.Number);
	}

	[TestMethod]
	public void Enter_WritesTheLimitToABoundSourceThatAlreadyHoldsIt()
	{
		var source = new ValueSource { Number = 10.0 };
		var field = new NumericUpDown { Culture = CultureInfo.InvariantCulture, Minimum = 0.0, Maximum = 10.0 };

		BindingOperations.SetBinding(field, NumericUpDown.ValueProperty, new Binding(nameof(ValueSource.Number)) { Source = source });

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		field.InputPart!.Text = "50";
		_ = field.HandleKey(Key.Enter, ModifierKeys.None);

		Assert.AreEqual(10.0, source.Number);
	}

	[TestMethod]
	public void TheLimitKeys_WriteTheLimitToABoundSource()
	{
		var source = new ValueSource();
		var field = new NumericUpDown { Minimum = 0.0, Maximum = 10.0, DecimalPlaces = 1 };

		BindingOperations.SetBinding(field, NumericUpDown.ValueProperty, new Binding(nameof(ValueSource.Number)) { Source = source });

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		Assert.IsTrue(field.HandleKey(Key.End, ModifierKeys.Control));
		Assert.AreEqual(10.0, source.Number);
	}

	[TestMethod]
	public void ASetValueOfAClient_WritesTheNumberTheFieldHoldsToABoundSource()
	{
		var source = new ValueSource();
		var field = new NumericUpDown { Minimum = 0.0, Maximum = 10.0, DecimalPlaces = 0 };

		BindingOperations.SetBinding(field, NumericUpDown.ValueProperty, new Binding(nameof(ValueSource.Number)) { Source = source });

		field.SetAutomationValue(7.4);

		Assert.AreEqual(7.0, source.Number);
	}

	[TestMethod]
	public void LosingTheKeyboardFocus_ReadsTheTypedNumberToo()
	{
		var field = new NumericUpDown { Culture = CultureInfo.InvariantCulture };

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		field.InputPart!.Text = "8";
		// Keyboard focus leaves for another element while the logical focus of the text box stays, as it does for a toolbar button or a menu.
		field.InputPart.RaiseEvent(
			new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, timestamp: 0, field.InputPart, new Button()) { RoutedEvent = Keyboard.LostKeyboardFocusEvent }
		);

		Assert.AreEqual(8.0, field.Value);
	}

	[TestMethod]
	public void Escape_PutsBackAnEditAndIsUsedUpOnlyThen()
	{
		var field = new NumericUpDown { Culture = CultureInfo.InvariantCulture, Value = 3.0 };

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		Assert.IsFalse(field.HandleKey(Key.Escape, ModifierKeys.None));

		field.InputPart!.Text = "99";

		Assert.IsTrue(field.HandleKey(Key.Escape, ModifierKeys.None));
		Assert.AreEqual("3", field.InputPart.Text);
		Assert.AreEqual(3.0, field.Value);
		Assert.IsFalse(field.HandleKey(Key.Escape, ModifierKeys.None));
	}

	[TestMethod]
	public void TheArrowKeys_StepByTheIncrementAndTheLargeStepWithShift()
	{
		var field = new NumericUpDown { Value = 50.0, Increment = 2.0, LargeIncrement = 25.0 };

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		Assert.IsTrue(field.HandleKey(Key.Up, ModifierKeys.None));
		Assert.AreEqual(52.0, field.Value);

		Assert.IsTrue(field.HandleKey(Key.Down, ModifierKeys.None));
		Assert.IsTrue(field.HandleKey(Key.Down, ModifierKeys.None));
		Assert.AreEqual(48.0, field.Value);

		Assert.IsTrue(field.HandleKey(Key.Up, ModifierKeys.Shift));
		Assert.AreEqual(73.0, field.Value);
	}

	[TestMethod]
	public void ThePageKeys_StepByTheLargeStepAndTenIncrementsWhenItIsNotSet()
	{
		var field = new NumericUpDown { Value = 50.0, LargeIncrement = 5.0 };

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		Assert.IsTrue(field.HandleKey(Key.PageUp, ModifierKeys.None));
		Assert.AreEqual(55.0, field.Value);

		field.LargeIncrement = 0.0;

		Assert.IsTrue(field.HandleKey(Key.PageDown, ModifierKeys.None));
		Assert.AreEqual(45.0, field.Value);
	}

	[TestMethod]
	public void ControlHomeAndControlEnd_GoToTheLimitsAndPlainHomeAndEndAreLeftToTheTextBox()
	{
		var field = new NumericUpDown { Minimum = -5.0, Maximum = 5.0 };

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		Assert.IsTrue(field.HandleKey(Key.End, ModifierKeys.Control));
		Assert.AreEqual(5.0, field.Value);

		Assert.IsTrue(field.HandleKey(Key.Home, ModifierKeys.Control));
		Assert.AreEqual(-5.0, field.Value);

		Assert.IsFalse(field.HandleKey(Key.Home, ModifierKeys.None));
		Assert.IsFalse(field.HandleKey(Key.Home, ModifierKeys.Control | ModifierKeys.Shift));
		Assert.IsFalse(field.HandleKey(Key.End, ModifierKeys.Control | ModifierKeys.Shift));
		Assert.IsFalse(field.HandleKey(Key.End, ModifierKeys.None));
		Assert.IsFalse(field.HandleKey(Key.A, ModifierKeys.None));
	}

	[TestMethod]
	public void AKeyStep_ReadsATypedNumberFirst()
	{
		var field = new NumericUpDown { Culture = CultureInfo.InvariantCulture };

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		field.InputPart!.Text = "20";

		Assert.IsTrue(field.HandleKey(Key.Up, ModifierKeys.None));
		Assert.AreEqual(21.0, field.Value);
	}

	[TestMethod]
	public void TheKeys_StopAtALimitWithoutAWrapAroundAndLandOnTheOtherOneWithIt()
	{
		var field = new NumericUpDown { Minimum = 0.0, Maximum = 10.0, Value = 10.0 };

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		_ = field.HandleKey(Key.Up, ModifierKeys.None);
		Assert.AreEqual(10.0, field.Value);

		field.WrapAround = true;

		_ = field.HandleKey(Key.Up, ModifierKeys.None);
		Assert.AreEqual(0.0, field.Value);

		_ = field.HandleKey(Key.Down, ModifierKeys.None);
		Assert.AreEqual(10.0, field.Value);
	}

	[TestMethod]
	public void AStep_KeepsABindingOfTheValue()
	{
		var source = new ValueSource { Number = 4.0 };
		var field = new NumericUpDown();

		BindingOperations.SetBinding(field, NumericUpDown.ValueProperty, new Binding(nameof(ValueSource.Number)) { Source = source });

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		_ = field.HandleKey(Key.Up, ModifierKeys.None);

		Assert.AreEqual(5.0, source.Number);
		Assert.IsTrue(BindingOperations.IsDataBound(field, NumericUpDown.ValueProperty));
	}

	[TestMethod]
	public void TenStepsOfATenth_ReachExactlyOneWithNoDecimalPlaces()
	{
		var source = new ValueSource();
		var field = new NumericUpDown { Increment = 0.1, Minimum = 0.0, Maximum = 1.0 };

		BindingOperations.SetBinding(field, NumericUpDown.ValueProperty, new Binding(nameof(ValueSource.Number)) { Source = source });

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		for (int i = 0; i < 10; i++)
			_ = field.HandleKey(Key.Up, ModifierKeys.None);

		Assert.AreEqual(1.0, source.Number);
		Assert.IsFalse(field.IncreasePart!.IsEnabled);
	}

	[TestMethod]
	public void TheWheel_StepsOnceForEachNotchAndAddsUpASmoothWheel()
	{
		var field = new NumericUpDown { Value = 10.0, RequireFocusForMouseWheel = false };

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		Assert.IsTrue(field.HandleWheel(120, ModifierKeys.None));
		Assert.AreEqual(11.0, field.Value);

		Assert.IsTrue(field.HandleWheel(-240, ModifierKeys.None));
		Assert.AreEqual(9.0, field.Value);

		Assert.IsTrue(field.HandleWheel(60, ModifierKeys.None));
		Assert.AreEqual(9.0, field.Value);

		Assert.IsTrue(field.HandleWheel(60, ModifierKeys.None));
		Assert.AreEqual(10.0, field.Value);
	}

	[TestMethod]
	public void TheWheelWithShift_TakesTheLargeStep()
	{
		var field = new NumericUpDown { Value = 10.0, LargeIncrement = 4.0, RequireFocusForMouseWheel = false };

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		_ = field.HandleWheel(120, ModifierKeys.Shift);

		Assert.AreEqual(14.0, field.Value);
	}

	[TestMethod]
	public void TheWheel_IsLeftToTheParentWhenTheFieldDoesNotTakeIt()
	{
		var field = new NumericUpDown { Value = 10.0, AllowMouseWheel = false, RequireFocusForMouseWheel = false };

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		Assert.IsFalse(field.HandleWheel(120, ModifierKeys.None));
		Assert.IsFalse(new NumericUpDown { RequireFocusForMouseWheel = false }.HandleWheel(0, ModifierKeys.None));
		Assert.AreEqual(10.0, field.Value);
	}

	[TestMethod]
	public void TheWheel_ByDefaultNeedsTheKeyboardFocus()
	{
		var field = new NumericUpDown { Value = 10.0 };

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		Assert.IsFalse(field.IsKeyboardFocusWithin);
		Assert.IsFalse(field.HandleWheel(120, ModifierKeys.None));
		Assert.AreEqual(10.0, field.Value);
	}

	[TestMethod]
	[TestCategory(TestCategories.InteractiveWindow)]
	public void TheWheel_ByDefault_StepsAFieldThatHoldsTheKeyboardFocus()
	{
		var field = new NumericUpDown { Value = 10.0 };

		using HostWindow window = WpfToolkitTestHost.ShowInHostWindow(field);

		Focus(field.InputPart!);

		Assert.IsTrue(field.IsKeyboardFocusWithin);
		Assert.IsTrue(field.HandleWheel(120, ModifierKeys.None));
		Assert.AreEqual(11.0, field.Value);
	}

	[TestMethod]
	public void TheWheel_ThatDoesNotRequireTheKeyboardFocus_StepsAFieldThatIsNotFocused()
	{
		var field = new NumericUpDown { Value = 10.0, RequireFocusForMouseWheel = false };

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		Assert.IsFalse(field.IsKeyboardFocusWithin);
		Assert.IsTrue(field.HandleWheel(120, ModifierKeys.None));
		Assert.AreEqual(11.0, field.Value);
	}

	[TestMethod]
	public void TheSpinnerButtons_StepOnClick()
	{
		var field = new NumericUpDown { Value = 10.0 };

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		Click(field.IncreasePart!);
		Assert.AreEqual(11.0, field.Value);

		Click(field.DecreasePart!);
		Click(field.DecreasePart!);
		Assert.AreEqual(9.0, field.Value);
	}

	[TestMethod]
	public void TheSpinnerButtons_ArePassedTheRepeatTiming()
	{
		var field = new NumericUpDown { RepeatDelay = TimeSpan.FromMilliseconds(123), RepeatInterval = TimeSpan.FromMilliseconds(45) };

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		var increase = (RepeatButton)field.IncreasePart!;

		Assert.AreEqual(123, increase.Delay);
		Assert.AreEqual(45, increase.Interval);

		field.RepeatDelay = TimeSpan.FromMilliseconds(200);

		Assert.AreEqual(200, increase.Delay);
	}

	[TestMethod]
	public void TheKeys_TakeAStepNoFinerThanTheGridOfTheDecimalPlaces()
	{
		var finer = new NumericUpDown { Minimum = 0.0, Maximum = 1.0, Increment = 0.05, DecimalPlaces = 1, Value = 0.5 };
		var whole = new NumericUpDown { Minimum = 0.0, Maximum = 5.0, Increment = 0.5, DecimalPlaces = 0, Value = 2.0 };
		var offGrid = new NumericUpDown { Minimum = -5.0, Maximum = 5.0, Increment = 0.25, DecimalPlaces = 1, Value = 0.5 };

		using IDisposable first = WpfToolkitTestHost.Realize(finer);
		using IDisposable second = WpfToolkitTestHost.Realize(whole);
		using IDisposable third = WpfToolkitTestHost.Realize(offGrid);

		_ = finer.HandleKey(Key.Down, ModifierKeys.None);
		_ = whole.HandleKey(Key.Down, ModifierKeys.None);
		_ = offGrid.HandleKey(Key.Up, ModifierKeys.None);

		Assert.AreEqual(0.4, finer.Value);
		Assert.AreEqual(1.0, whole.Value);
		Assert.AreEqual(0.8, offGrid.Value);

		offGrid.Value = -0.8;
		_ = offGrid.HandleKey(Key.Up, ModifierKeys.None);

		Assert.AreEqual(-0.5, offGrid.Value);
	}

	[TestMethod]
	public void TheWheelAndTheSpinnerButtons_TakeTheSameStepAsTheKeys()
	{
		var field = new NumericUpDown
		{
			Minimum = 0.0,
			Maximum = 5.0,
			Increment = 0.5,
			DecimalPlaces = 0,
			Value = 2.0,
			RequireFocusForMouseWheel = false,
		};

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		_ = field.HandleWheel(-120, ModifierKeys.None);
		Assert.AreEqual(1.0, field.Value);

		Click(field.IncreasePart!);
		Assert.AreEqual(2.0, field.Value);
	}

	[TestMethod]
	public void AKeyWithTheSmallestIncrementAndNoDecimalPlaces_NeverThrows()
	{
		var field = new NumericUpDown { Increment = NumericRules.MinIncrement, Value = 1.0 };

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		Assert.IsTrue(field.HandleKey(Key.Up, ModifierKeys.None));
		Assert.IsTrue(field.HandleKey(Key.PageDown, ModifierKeys.None));
	}

	[TestMethod]
	public void LosingTheKeyboardFocusToTheContextMenuOfTheTextBox_LeavesTheTypedTextUncommitted()
	{
		var field = new NumericUpDown { Culture = CultureInfo.InvariantCulture, Minimum = 0.0, Maximum = 10.0, Value = 5.0 };

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		var menu = new ContextMenu { PlacementTarget = field.InputPart };
		var item = new MenuItem();

		menu.Items.Add(item);

		field.InputPart!.Text = "50";

		LoseFocusTo(field, menu);
		LoseFocusTo(field, item);

		Assert.AreEqual("50", field.InputPart.Text);
		Assert.AreEqual(5.0, field.Value);

		LoseFocusTo(field, new ContextMenu { PlacementTarget = new Button() });

		Assert.AreEqual(10.0, field.Value);
	}

	// The session may give a hosted window no keyboard focus, which is the environment and not the field.
	private static void Focus(UIElement part)
	{
		if (!part.Focus() || !part.IsKeyboardFocusWithin)
			Assert.Inconclusive("The test session gives no keyboard focus to a field of a hosted window.");
	}

	private static void LoseFocusTo(NumericUpDown field, IInputElement newFocus) =>
		field.InputPart!.RaiseEvent(
			new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, timestamp: 0, field.InputPart, newFocus) { RoutedEvent = Keyboard.LostKeyboardFocusEvent }
		);

	[TestMethod]
	public void ARepeatButtonOfAHostTemplate_GetsTheTimingAndAPlainButtonIsLeftWorking()
	{
		var template = new ControlTemplate(typeof(NumericUpDown));
		var panel = new FrameworkElementFactory(typeof(StackPanel));
		var increase = new FrameworkElementFactory(typeof(RepeatButton)) { Name = "PART_Increase" };
		var decrease = new FrameworkElementFactory(typeof(Button)) { Name = "PART_Decrease" };

		panel.AppendChild(increase);
		panel.AppendChild(decrease);

		template.VisualTree = panel;

		var field = new NumericUpDown { Template = template, Value = 5.0 };

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		field.RepeatDelay = TimeSpan.FromMilliseconds(123);
		field.RepeatInterval = TimeSpan.FromMilliseconds(45);

		var repeat = (RepeatButton)field.IncreasePart!;

		Assert.AreEqual(123, repeat.Delay);
		Assert.AreEqual(45, repeat.Interval);

		Click(field.DecreasePart!);

		Assert.AreEqual(4.0, field.Value);
	}

	[TestMethod]
	public void ASpinnerButton_IsDisabledAtItsLimitUnlessTheFieldWraps()
	{
		var field = new NumericUpDown { Minimum = 0.0, Maximum = 10.0, Value = 10.0 };

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		Assert.IsFalse(field.IncreasePart!.IsEnabled);
		Assert.IsTrue(field.DecreasePart!.IsEnabled);

		field.WrapAround = true;

		Assert.IsTrue(field.IncreasePart.IsEnabled);

		field.WrapAround = false;
		field.Value = 0.0;

		Assert.IsTrue(field.IncreasePart.IsEnabled);
		Assert.IsFalse(field.DecreasePart.IsEnabled);
	}

	[TestMethod]
	public void ADisabledField_DisablesBothButtons()
	{
		var field = new NumericUpDown { Minimum = 0.0, Maximum = 10.0, Value = 5.0 };

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		field.IsEnabled = false;

		Assert.IsFalse(field.IncreasePart!.IsEnabled);
		Assert.IsFalse(field.DecreasePart!.IsEnabled);

		field.IsEnabled = true;

		Assert.IsTrue(field.IncreasePart.IsEnabled);
		Assert.IsTrue(field.DecreasePart.IsEnabled);
	}

	[TestMethod]
	[DataRow("5", true)]
	[DataRow("5.", true)]
	[DataRow("a", false)]
	[DataRow("5,", false)]
	public void TypingACharacter_IsRefusedWhenTheTextCouldNotBecomeANumber(string typed, bool accepted)
	{
		var field = new NumericUpDown { Culture = CultureInfo.InvariantCulture };

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		field.InputPart!.Text = string.Empty;

		var composition = new TextComposition(InputManager.Current, field.InputPart, typed);

		var args = new TextCompositionEventArgs(Keyboard.PrimaryDevice, composition) { RoutedEvent = TextCompositionManager.PreviewTextInputEvent };

		field.InputPart.RaiseEvent(args);

		Assert.AreEqual(!accepted, args.Handled);
	}

	[TestMethod]
	public void Pasting_IsCancelledForTextThatIsNoNumber()
	{
		var field = new NumericUpDown { Culture = CultureInfo.InvariantCulture };

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		field.InputPart!.Text = string.Empty;

		Assert.IsTrue(Paste(field.InputPart, "abc").CommandCancelled);
		Assert.IsFalse(Paste(field.InputPart, "12.5").CommandCancelled);
	}

	private static DataObjectPastingEventArgs Paste(TextBox box, string text)
	{
		var args = new DataObjectPastingEventArgs(new DataObject(DataFormats.UnicodeText, text), isDragDrop: false, DataFormats.UnicodeText)
		{
			RoutedEvent = DataObject.PastingEvent,
		};

		box.RaiseEvent(args);

		return args;
	}

	private static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

	private sealed class ValueSource
	{
		public double Number { get; set; }
	}
}
