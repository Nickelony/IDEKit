using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Wpf.Tests;

[STATestClass]
public sealed class KeyBindingDispatcherExtensionsRepeatTests
{
	private const string HeldText = "hello";

	[TestMethod]
	public void ATextBox_RunsItsOwnBackspaceOnThePressAndOnEveryRepeat()
	{
		TextBox textBox = CreateHost(dispatcher: null);

		RaiseKeyDown(textBox, isRepeat: false);
		Assert.AreEqual("hell", textBox.Text);

		RaiseKeyDown(textBox, isRepeat: true);
		RaiseKeyDown(textBox, isRepeat: true);

		Assert.AreEqual("he", textBox.Text);
	}

	[TestMethod]
	public void HandleKeyDown_HeldBoundKeyWhoseGestureAControlBinds_RunsTheCommandOnceAndTheControlNeverSeesTheRepeats()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateBackspaceService());
		TextBox textBox = CreateHost(dispatcher);

		RaiseKeyDown(textBox, isRepeat: false);
		RaiseKeyDown(textBox, isRepeat: true);
		RaiseKeyDown(textBox, isRepeat: true);

		Assert.AreSequenceEqual([TestCommand.Save], ran);
		Assert.AreEqual(HeldText, textBox.Text);
	}

	[TestMethod]
	public void HandleKeyDown_HeldUnboundKey_StillReachesTheControlOnEveryRepeat()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher();
		TextBox textBox = CreateHost(dispatcher);

		RaiseKeyDown(textBox, isRepeat: false);
		RaiseKeyDown(textBox, isRepeat: true);
		RaiseKeyDown(textBox, isRepeat: true);

		Assert.IsEmpty(ran);
		Assert.AreEqual("he", textBox.Text);
	}

	[TestMethod]
	public void HandleKeyDown_RepeatOfAConsumedPress_ReportsTheOutcomeOfThePress()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher();

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(Press(Key.S, Key.LeftCtrl), null));
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(Repeat(Key.S, Key.LeftCtrl), null));
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(Repeat(Key.S, Key.LeftCtrl), null));

		Assert.AreSequenceEqual([TestCommand.Save], ran);
	}

	[TestMethod]
	public void HandleKeyDown_RepeatOfAPendingPress_ReportsPendingWithoutCompletingTheChord()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateRepeatedStrokeService());

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.HandleKeyDown(Press(Key.K, Key.LeftCtrl), null));
		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.HandleKeyDown(Repeat(Key.K, Key.LeftCtrl), null));

		Assert.IsTrue(dispatcher.HasPendingChord);
		Assert.IsEmpty(ran);
	}

	[TestMethod]
	public void HandleKeyDown_RepeatOfTheCompletingStrokeOfAChord_ReportsDispatchedWithoutRunningTheCommandAgain()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateRepeatedStrokeService());

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.HandleKeyDown(Press(Key.K, Key.LeftCtrl), null));
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(Press(Key.K, Key.LeftCtrl), null));
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(Repeat(Key.K, Key.LeftCtrl), null));

		Assert.AreSequenceEqual([TestCommand.Find], ran);
		Assert.IsFalse(dispatcher.HasPendingChord);
	}

	[TestMethod]
	public void HandleKeyDown_RepeatOfAnUnboundPress_ReportsNotHandled()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher();

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(Press(Key.Q, Key.LeftCtrl), null));
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(Repeat(Key.Q, Key.LeftCtrl), null));

		Assert.IsEmpty(ran);
	}

	[TestMethod]
	public void HandleKeyDown_RepeatOfADifferentKeyThanTheConsumedPress_ReportsNotHandled()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher();

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(Press(Key.S, Key.LeftCtrl), null));
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(Repeat(Key.Q, Key.LeftCtrl), null));

		Assert.HasCount(1, ran);
	}

	[TestMethod]
	public void HandleKeyDown_RepeatAfterANewPressOfAnotherKey_ReportsNotHandled()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher();

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(Press(Key.S, Key.LeftCtrl), null));
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(Press(Key.Q, Key.LeftCtrl), null));
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(Repeat(Key.S, Key.LeftCtrl), null));

		Assert.HasCount(1, ran);
	}

	[TestMethod]
	public void HandleKeyDown_RepeatWithoutAPressTheDispatcherSaw_ReportsNotHandled()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher();

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(Repeat(Key.S, Key.LeftCtrl), null));

		Assert.IsEmpty(ran);
	}

	[TestMethod]
	public void HandleKeyDown_ConsumedRepeatsOfOneDispatcher_DoNotLeakToAnotherDispatcher()
	{
		(KeyBindingDispatcher first, List<string> _, List<string> _) = CreateDispatcher();
		(KeyBindingDispatcher second, List<string> secondRan, List<string> _) = CreateDispatcher();

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, first.HandleKeyDown(Press(Key.S, Key.LeftCtrl), null));
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, second.HandleKeyDown(Repeat(Key.S, Key.LeftCtrl), null));

		Assert.IsEmpty(secondRan);
	}

	[TestMethod]
	public void HandleKeyDown_RepeatWithIgnoreAutoRepeatOff_StillDispatchesTheCommandOnEveryRepeat()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher();
		var options = new KeyDownHandlingOptions { IgnoreAutoRepeat = false };

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(Press(Key.S, Key.LeftCtrl), null, options));
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(Repeat(Key.S, Key.LeftCtrl), null, options));
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(Repeat(Key.S, Key.LeftCtrl), null, options));

		Assert.HasCount(3, ran);
	}

	[TestMethod]
	public void HandleKeyDown_RepeatWithTheOptionOff_ReportsNotHandled()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher();
		var options = new KeyDownHandlingOptions { ConsumeRepeatOfConsumedPress = false };

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(Press(Key.S, Key.LeftCtrl), null, options));
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(Repeat(Key.S, Key.LeftCtrl), null, options));

		Assert.HasCount(1, ran);
	}

	[TestMethod]
	public void HandleKeyDown_RepeatAfterAPressThatACallWithTheOptionOffLeftUnconsumed_ReportsNotHandled()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher();
		var optionOff = new KeyDownHandlingOptions { ConsumeRepeatOfConsumedPress = false };

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(Press(Key.S, Key.LeftCtrl), null));

		// A call that shares the dispatcher sees a newer press that nothing consumed, so the earlier press does not own the repeats.
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(Press(Key.Q, Key.LeftCtrl), null, optionOff));
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(Repeat(Key.S, Key.LeftCtrl), null));
		Assert.HasCount(1, ran);
	}

	[TestMethod]
	public void HandleKeyDown_RepeatOfAnAlreadyHandledEvent_ReportsNotHandled()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher();

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(Press(Key.S, Key.LeftCtrl), null));

		KeyEventArgs repeat = Repeat(Key.S, Key.LeftCtrl);
		repeat.Handled = true;

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(repeat, null));
		Assert.HasCount(1, ran);
	}

	private static KeyBindingService CreateBackspaceService() =>
		CreateService(CreateOverrides(TestCommand.Save, ("Backspace", (int)KeyModifiers.None)));

	/// <summary>
	/// Builds a text box under a host element whose preview handler marks the event handled unless the dispatcher
	/// reports it not handled, which is the handler a host puts on its window to run its commands before a focused
	/// control sees the key.
	/// </summary>
	private static TextBox CreateHost(KeyBindingDispatcher? dispatcher)
	{
		var textBox = new TextBox { Text = HeldText };
		var host = new Grid { Children = { textBox } };

		textBox.ApplyTemplate();
		textBox.CaretIndex = HeldText.Length;
		textBox.InputBindings.Add(new InputBinding(EditingCommands.Backspace, new UnmodifiedKeyGesture(Key.Back)));

		if (dispatcher is not null)
		{
			host.PreviewKeyDown += (_, e) =>
			{
				if (dispatcher.HandleKeyDown(e, null) != KeyStrokeDispatchOutcome.NotHandled)
					e.Handled = true;
			};
		}

		return textBox;
	}

	/// <summary>
	/// Raises the tunneling and then the bubbling Backspace key-down at the control, the way WPF promotes an unhandled
	/// preview event.
	/// </summary>
	private static void RaiseKeyDown(TextBox target, bool isRepeat)
	{
		KeyEventArgs preview = CreateEvent(Key.Back, isRepeat, Keyboard.PreviewKeyDownEvent);

		preview.Source = target;
		target.RaiseEvent(preview);

		if (preview.Handled)
			return;

		KeyEventArgs bubbling = CreateEvent(Key.Back, isRepeat, Keyboard.KeyDownEvent);

		bubbling.Source = target;
		target.RaiseEvent(bubbling);
	}

	private static KeyEventArgs CreateEvent(Key key, bool isRepeat, RoutedEvent routedEvent)
	{
		KeyEventArgs args = TestKeyEvents.CreateKeyDown(key);

		args.RoutedEvent = routedEvent;

		if (isRepeat)
			WpfInternalsTestHelpers.MarkRepeat(args);

		return args;
	}

	/// <summary>
	/// Matches a key by the keyboard device of the event, which the tests fake, where the gesture of a text box reads
	/// the modifiers of the real keyboard and so would not match while a person at the desktop holds a modifier key.
	/// </summary>
	private sealed class UnmodifiedKeyGesture(Key key) : InputGesture
	{
		public override bool Matches(object targetElement, InputEventArgs inputEventArgs) =>
			inputEventArgs is KeyEventArgs keyEvent && keyEvent.Key == key && keyEvent.KeyboardDevice.Modifiers == ModifierKeys.None;
	}

	private static KeyEventArgs Press(Key key, params Key[] downModifierKeys) => TestKeyEvents.CreateKeyDown(key, downModifierKeys);

	private static KeyEventArgs Repeat(Key key, params Key[] downModifierKeys)
	{
		KeyEventArgs args = TestKeyEvents.CreateKeyDown(key, downModifierKeys);

		WpfInternalsTestHelpers.MarkRepeat(args);

		return args;
	}
}
