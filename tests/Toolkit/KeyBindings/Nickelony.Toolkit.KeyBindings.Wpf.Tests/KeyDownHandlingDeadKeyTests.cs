using System.Windows.Controls;
using System.Windows.Input;
using Nickelony.Toolkit.KeyBindings.Testing;

using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Wpf.Tests;

/// <summary>
/// Covers <see cref="KeyDownHandlingOptions.MatchDeadKeyByCharacter"/>: a dead key that a layout makes of a character key
/// dispatches a binding by character with the option set, and every other reading of it stays as it is.
/// </summary>
/// <remarks>
/// Each layout row builds the dead key as WPF reports it, which is <see cref="Key.DeadCharProcessed"/> with the virtual key of
/// the layout in <see cref="KeyEventArgs.DeadCharProcessedKey"/>, over a fake keyboard that moves the virtual key to the
/// place that the layout puts it at. The virtual keys follow the layouts KBDFR, KBDGR and KBDUSX of Windows.
/// </remarks>
[STATestClass]
public sealed class KeyDownHandlingDeadKeyTests
{
	private const nint LayoutHandle = 0x04090409;

	private static readonly KeyDownHandlingOptions s_matchByCharacter = new() { MatchDeadKeyByCharacter = true };

	// French AZERTY: the circumflex is VK_OEM_6 (0xDD) on the key right of P, where US QWERTY has the left bracket.
	[TestMethod]
	public void HandleKeyDown_TheFrenchCircumflexBoundByCharacter_DispatchesOnlyWithTheOption()
	{
		FakeWindowsKeyboard keyboard = CreateLayout((KeyCode.LeftBracket, 0xDD), (KeyCode.RightBracket, 0xBA));
		AssertCharacterBindingDispatchesOnlyWithTheOption(keyboard, Key.OemCloseBrackets, KeyCode.RightBracket);
	}

	// German QWERTZ: the circumflex is VK_OEM_5 (0xDC) on the key left of 1, where US QWERTY has the grave.
	[TestMethod]
	public void HandleKeyDown_TheGermanCircumflexBoundByCharacter_DispatchesOnlyWithTheOption()
	{
		FakeWindowsKeyboard keyboard = CreateLayout((KeyCode.Grave, 0xDC), (KeyCode.Backslash, 0xBF));
		AssertCharacterBindingDispatchesOnlyWithTheOption(keyboard, Key.OemPipe, KeyCode.Backslash);
	}

	// German QWERTZ: the acute is VK_OEM_6 (0xDD) on the key right of the sharp s, where US QWERTY has the equals sign.
	[TestMethod]
	public void HandleKeyDown_TheGermanAcuteBoundByCharacter_DispatchesOnlyWithTheOption()
	{
		FakeWindowsKeyboard keyboard = CreateLayout((KeyCode.Equals, 0xDD), (KeyCode.RightBracket, 0xBB));
		AssertCharacterBindingDispatchesOnlyWithTheOption(keyboard, Key.OemCloseBrackets, KeyCode.RightBracket);
	}

	// US-International: the grave and the tilde are VK_OEM_3 (0xC0), the key of the US layout that sits at the grave place.
	[TestMethod]
	public void HandleKeyDown_TheUsInternationalGraveBoundByCharacter_DispatchesOnlyWithTheOption() =>
		AssertCharacterBindingDispatchesOnlyWithTheOption(CreateLayout(), Key.OemTilde, KeyCode.Grave);

	// US-International: the quote is VK_OEM_7 (0xDE), the key of the US layout that sits at the apostrophe place.
	[TestMethod]
	public void HandleKeyDown_TheUsInternationalQuoteBoundByCharacter_DispatchesOnlyWithTheOption() =>
		AssertCharacterBindingDispatchesOnlyWithTheOption(CreateLayout(), Key.OemQuotes, KeyCode.Apostrophe);

	[TestMethod]
	public void HandleKeyDown_ADeadKeyBoundByPosition_DispatchesWithAndWithoutTheOption()
	{
		FakeWindowsKeyboard keyboard = CreateLayout((KeyCode.LeftBracket, 0xDD), (KeyCode.RightBracket, 0xBA));

		foreach (KeyDownHandlingOptions? options in new KeyDownHandlingOptions?[] { null, s_matchByCharacter })
		{
			var session = new Session(keyboard, CreateBoundService(new KeyStroke(KeyCode.LeftBracket, KeyModifiers.None, KeyStrokeKind.Position)));

			Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, session.Press(CreateDeadKey(Key.OemCloseBrackets), options));
			Assert.AreSequenceEqual([TestCommand.Build], session.Ran);
		}
	}

	[TestMethod]
	public void HandleKeyDown_ADeadKeyWithAModifier_CarriesTheModifierToTheCharacterBinding()
	{
		FakeWindowsKeyboard keyboard = CreateLayout();
		KeyBindingService service = CreateBoundService(new KeyStroke(KeyCode.Grave, KeyModifiers.Shift));

		var shifted = new Session(keyboard, service);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, shifted.Press(CreateDeadKey(Key.OemTilde, Key.LeftShift), s_matchByCharacter));
		Assert.AreSequenceEqual([TestCommand.Build], shifted.Ran);

		var unshifted = new Session(keyboard, service);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, unshifted.Press(CreateDeadKey(Key.OemTilde), s_matchByCharacter));
		Assert.IsEmpty(unshifted.Ran);
	}

	[TestMethod]
	public void HandleKeyDown_ADeadKeyWithNoBinding_IsNotHandledAndLeavesTheEventUnhandled()
	{
		var session = new Session(CreateLayout(), CreateBoundService(new KeyStroke(KeyCode.F9, KeyModifiers.None)));
		KeyEventArgs args = CreateDeadKey(Key.OemTilde);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, session.Press(args, s_matchByCharacter));
		Assert.IsFalse(args.Handled, "The call reports the outcome and the host decides whether to mark the event handled.");
		Assert.IsEmpty(session.Ran);
	}

	/// <summary>
	/// A host that marks the event handled only for a consumed press leaves the dead key to the text box, which
	/// composes the character that the input system raises after the key-down.
	/// </summary>
	[TestMethod]
	public void HandleKeyDown_ADeadKeyWithNoBindingInATextBox_StillComposesItsText()
	{
		var ran = new List<string>();
		TextBox textBox = CreateHost(ran, new KeyStroke(KeyCode.F9, KeyModifiers.None));

		KeyEventArgs preview = CreateDeadKey(Key.OemTilde);

		preview.RoutedEvent = Keyboard.PreviewKeyDownEvent;
		preview.Source = textBox;

		textBox.RaiseEvent(preview);

		Assert.IsFalse(preview.Handled);

		var composition = new TextComposition(InputManager.Current, textBox, "`");

		textBox.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, composition) { RoutedEvent = TextCompositionManager.TextInputEvent });

		Assert.AreEqual("`", textBox.Text);
		Assert.IsEmpty(ran);
	}

	[TestMethod]
	public void HandleKeyDown_ADeadKeyBoundByCharacterInATextBox_RunsTheCommandAndKeepsTheKeyFromTheControl()
	{
		var ran = new List<string>();
		TextBox textBox = CreateHost(ran, new KeyStroke(KeyCode.Grave, KeyModifiers.None));

		KeyEventArgs preview = CreateDeadKey(Key.OemTilde);

		preview.RoutedEvent = Keyboard.PreviewKeyDownEvent;
		preview.Source = textBox;

		textBox.RaiseEvent(preview);

		Assert.IsTrue(preview.Handled);
		Assert.AreSequenceEqual([TestCommand.Build], ran);
	}

	[TestMethod]
	public void HandleKeyDown_TheRepeatOfAConsumedDeadKey_ReportsTheOutcomeOfThePressWithTheOption()
	{
		var session = new Session(CreateLayout(), CreateBoundService(new KeyStroke(KeyCode.Grave, KeyModifiers.None)));

		KeyEventArgs repeat = CreateDeadKey(Key.OemTilde);

		WpfInternalsTestHelpers.MarkRepeat(repeat);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, session.Press(CreateDeadKey(Key.OemTilde), s_matchByCharacter));
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, session.Press(repeat, s_matchByCharacter));

		Assert.AreSequenceEqual([TestCommand.Build], session.Ran, "The repeat runs the command no second time.");
	}

	[TestMethod]
	public void HandleKeyDown_TheRepeatOfAConsumedDeadKeyWithTheRepeatOptionOff_ReportsNotHandled()
	{
		var session = new Session(CreateLayout(), CreateBoundService(new KeyStroke(KeyCode.Grave, KeyModifiers.None)));

		KeyDownHandlingOptions options = s_matchByCharacter with { ConsumeRepeatOfConsumedPress = false };
		KeyEventArgs repeat = CreateDeadKey(Key.OemTilde);

		WpfInternalsTestHelpers.MarkRepeat(repeat);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, session.Press(CreateDeadKey(Key.OemTilde), options));
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, session.Press(repeat, options));
	}

	[TestMethod]
	public void HandleKeyDown_AnAltGrDeadKeyWithTheOption_StillDoesNotDispatchWhileAltGrIsIgnored()
	{
		FakeWindowsKeyboard keyboard = CreateLayout();
		KeyBindingService service = CreateBoundService(new KeyStroke(KeyCode.E, KeyModifiers.Control | KeyModifiers.Alt));

		var ignoring = new Session(keyboard, service);

		Assert.AreEqual(
			KeyStrokeDispatchOutcome.NotHandled,
			ignoring.Press(CreateDeadKey(Key.E, Key.LeftCtrl, Key.RightAlt), s_matchByCharacter)
		);

		Assert.IsEmpty(ignoring.Ran);

		var allowing = new Session(keyboard, service);

		Assert.AreEqual(
			KeyStrokeDispatchOutcome.Dispatched,
			allowing.Press(CreateDeadKey(Key.E, Key.LeftCtrl, Key.RightAlt), s_matchByCharacter with { IgnoreAltGr = false })
		);

		Assert.AreSequenceEqual([TestCommand.Build], allowing.Ran);
	}

	[TestMethod]
	public void HandleKeyDown_AnImeProcessedKeyWithTheOption_StaysWithTheInputMethod()
	{
		var session = new Session(CreateLayout(), CreateBoundService(new KeyStroke(KeyCode.Grave, KeyModifiers.None)));
		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.OemTilde);

		WpfInternalsTestHelpers.MarkImeProcessed(args);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, session.Press(args, s_matchByCharacter));
		Assert.IsEmpty(session.Ran);
	}

	private static void AssertCharacterBindingDispatchesOnlyWithTheOption(FakeWindowsKeyboard keyboard, Key processedKey, KeyCode boundCharacter)
	{
		KeyBindingService service = CreateBoundService(new KeyStroke(boundCharacter, KeyModifiers.None));

		var withOption = new Session(keyboard, service);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, withOption.Press(CreateDeadKey(processedKey), s_matchByCharacter));
		Assert.AreSequenceEqual([TestCommand.Build], withOption.Ran);

		var withoutOption = new Session(keyboard, service);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, withoutOption.Press(CreateDeadKey(processedKey), options: null));
		Assert.IsEmpty(withoutOption.Ran);
	}

	/// <summary>Creates the key-down of a dead key, which WPF reports as <see cref="Key.DeadCharProcessed"/> with the key it processed.</summary>
	private static KeyEventArgs CreateDeadKey(Key processedKey, params Key[] downModifierKeys)
	{
		KeyEventArgs args = TestKeyEvents.CreateKeyDown(processedKey, downModifierKeys);

		WpfInternalsTestHelpers.MarkDeadCharProcessed(args);

		Assert.AreEqual(Key.DeadCharProcessed, args.Key);
		Assert.AreEqual(processedKey, args.DeadCharProcessedKey);

		return args;
	}

	/// <summary>Creates a US QWERTY keyboard whose given places carry the virtual keys of another layout.</summary>
	private static FakeWindowsKeyboard CreateLayout(params (KeyCode Position, uint VirtualKey)[] places)
	{
		var keyboard = new FakeWindowsKeyboard(LayoutHandle);

		foreach ((KeyCode position, uint virtualKey) in places)
			keyboard.SetPlace(LayoutHandle, position, virtualKey);

		return keyboard;
	}

	private static KeyBindingService CreateBoundService(KeyStroke stroke)
	{
		return CreateService(
			catalog: new KeyBindingCatalog([new KeyBindingDescriptor(TestCommand.Build, KeyBindingRemappingPolicy.Remappable, stroke)])
		);
	}

	/// <summary>
	/// Builds a text box under a host element whose preview handler marks the event handled unless the dispatcher
	/// reports it not handled, the handler a host puts on its window to run its commands before a focused control sees the key.
	/// </summary>
	private static TextBox CreateHost(List<string> ran, KeyStroke stroke)
	{
		(KeyBindingDispatcher dispatcher, _, _) = CreateDispatcher(CreateBoundService(stroke), run: ran.Add);

		var textBox = new TextBox();
		var host = new Grid { Children = { textBox } };

		textBox.ApplyTemplate();

		host.PreviewKeyDown += (_, e) =>
		{
			if (dispatcher.HandleKeyDown(e, context: null, s_matchByCharacter) != KeyStrokeDispatchOutcome.NotHandled)
				e.Handled = true;
		};

		return textBox;
	}

	/// <summary>A dispatcher over a service, which reads each press through the fake keyboard and records the commands that ran.</summary>
	private sealed class Session
	{
		private readonly KeyBindingDispatcher _dispatcher;
		private readonly FakeWindowsKeyboard _keyboard;

		internal Session(FakeWindowsKeyboard keyboard, KeyBindingService service)
		{
			_keyboard = keyboard;
			(_dispatcher, Ran, _) = CreateDispatcher(service);
		}

		internal List<string> Ran { get; }

		internal KeyStrokeDispatchOutcome Press(KeyEventArgs args, KeyDownHandlingOptions? options)
		{
			return KeyBindingDispatcherExtensions.HandleKeyDownCore(
				dispatcher: _dispatcher,
				e: args,
				context: null,
				options,
				readPress: e => KeyEventArgsExtensions.ReadKeyPress(e, message: default, primitives: _keyboard.Primitives)
			);
		}
	}
}
