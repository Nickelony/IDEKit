using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;
using AvaloniaKeyModifiers = Avalonia.Input.KeyModifiers;

namespace Nickelony.Toolkit.KeyBindings.Avalonia.Tests;

[TestClass]
public sealed partial class KeyBindingDispatcherExtensionsTests
{
	[TestMethod]
	public void HandleKeyDown_BoundAndRunnable_DispatchesAndReportsDispatched()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> checkedCommands) = CreateDispatcher();

		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.S, AvaloniaKeyModifiers.Control);

		KeyStrokeDispatchOutcome outcome = dispatcher.HandleKeyDown(args, null);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, outcome);
		Assert.HasCount(1, ran);
		Assert.AreEqual(TestCommand.Save, ran[0]);
		Assert.HasCount(1, checkedCommands);
		Assert.AreEqual(TestCommand.Save, checkedCommands[0]);
		Assert.IsFalse(args.Handled);
	}

	[TestMethod]
	public void HandleKeyDown_HeldKeyOfARepeatingChordWithoutAGate_CompletesTheChordOnTheFirstRepeat()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateRepeatedStrokeService());

		KeyEventArgs press = TestKeyEvents.CreateKeyDown(Key.K, AvaloniaKeyModifiers.Control);
		KeyEventArgs repeat = TestKeyEvents.CreateKeyDown(Key.K, AvaloniaKeyModifiers.Control);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.HandleKeyDown(press, null));
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(repeat, null));
		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.HandleKeyDown(repeat, null));
		Assert.AreSequenceEqual([TestCommand.Find], ran);
	}

	[TestMethod]
	public void HandleKeyDown_OnADispatcherChain_DispatchesToTheFirstContextThatHandlesTheStroke()
	{
		(KeyBindingDispatcher editorDispatcher, List<string> editorRan, List<string> _) = CreateDispatcher();
		(KeyBindingDispatcher globalDispatcher, List<string> globalRan, List<string> _) = CreateDispatcher();

		var chain = new KeyBindingDispatcherChain([editorDispatcher, globalDispatcher]);

		KeyStrokeDispatchOutcome outcome = chain.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.S, AvaloniaKeyModifiers.Control), null);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, outcome);
		Assert.HasCount(1, editorRan);
		Assert.IsEmpty(globalRan);
	}

	[TestMethod]
	public void HandleKeyDown_BoundButCannotRun_ReportsNotHandledAndPassesResolvedCommand()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> checkedCommands) = CreateDispatcher(canRun: _ => false);

		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.Z, AvaloniaKeyModifiers.Control);

		KeyStrokeDispatchOutcome outcome = dispatcher.HandleKeyDown(args, null);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, outcome);
		Assert.IsEmpty(ran);
		Assert.HasCount(1, checkedCommands);
		Assert.AreEqual(TestCommand.Undo, checkedCommands[0]);
	}

	[TestMethod]
	public void HandleKeyDown_UnboundOrDifferentlyModifiedKey_ReportsNotHandled()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> checkedCommands) = CreateDispatcher();

		Assert.AreEqual(
			KeyStrokeDispatchOutcome.NotHandled,
			dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.Q, AvaloniaKeyModifiers.Control), null)
		);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.S), null));

		Assert.AreEqual(
			KeyStrokeDispatchOutcome.NotHandled,
			dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.S, AvaloniaKeyModifiers.Control | AvaloniaKeyModifiers.Alt), null)
		);

		Assert.IsEmpty(ran);
		Assert.IsEmpty(checkedCommands);
	}

	[TestMethod]
	public void HandleKeyDown_ModifierOnlyAndImeKeys_ReportNotHandled()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> checkedCommands) = CreateDispatcher();

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.LeftCtrl), null));
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.ImeProcessed), null));

		Assert.IsEmpty(ran);
		Assert.IsEmpty(checkedCommands);
	}

	[TestMethod]
	public void HandleKeyDown_AlreadyHandledEvent_ReportsNotHandledWithoutDispatching()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> checkedCommands) = CreateDispatcher();

		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.S, AvaloniaKeyModifiers.Control);
		args.Handled = true;

		// The caller owns the input route, so an event another handler already consumed must not be
		// dispatched a second time - not even to report that the stroke is bound.
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(args, null));
		Assert.IsEmpty(ran);
		Assert.IsEmpty(checkedCommands);
	}

	[TestMethod]
	public void HandleKeyDown_ChordPrefixAndCompletion_ReportPendingThenDispatched()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateChordService());

		KeyEventArgs first = TestKeyEvents.CreateKeyDown(Key.K, AvaloniaKeyModifiers.Control);
		KeyEventArgs second = TestKeyEvents.CreateKeyDown(Key.S, AvaloniaKeyModifiers.Control);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.HandleKeyDown(first, null));
		Assert.IsTrue(dispatcher.HasPendingChord);
		Assert.IsEmpty(ran);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(second, null));
		Assert.IsFalse(dispatcher.HasPendingChord);
		Assert.HasCount(1, ran);
		Assert.AreEqual(TestCommand.SaveAll, ran[0]);

		// The adapter reports rather than consumes for both non-failure outcomes, so the caller decides.
		Assert.IsFalse(first.Handled);
		Assert.IsFalse(second.Handled);
	}

	[TestMethod]
	public void HandleKeyDown_AWrongSecondStrokeOfAChord_ReportsAbandoned()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateChordService());

		Assert.AreEqual(
			KeyStrokeDispatchOutcome.Pending,
			dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.K, AvaloniaKeyModifiers.Control), null)
		);

		// The caller marks every outcome but NotHandled as consumed, so the wrong stroke is neither typed nor run by the focused control.
		Assert.AreEqual(
			KeyStrokeDispatchOutcome.Abandoned,
			dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.X, AvaloniaKeyModifiers.Control), null)
		);

		Assert.IsFalse(dispatcher.HasPendingChord);
		Assert.IsEmpty(ran);
	}

	[TestMethod]
	public void HandleKeyDown_ChordPrefix_StillRespectsAnAlreadyHandledEvent()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateChordService());

		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.K, AvaloniaKeyModifiers.Control);
		args.Handled = true;

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(args, null));
		Assert.IsFalse(dispatcher.HasPendingChord);
		Assert.IsEmpty(ran);
	}

	[TestMethod]
	public void HandleKeyDown_ContextScopedBinding_DispatchesOnlyInItsContext()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateContextService());

		// E is bound to different commands in the two contexts, so the host's token decides which one runs.
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.E), GeometryContext));
		Assert.AreEqual(TestCommand.Build, ran[0]);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.E), TextureContext));
		Assert.AreEqual(TestCommand.Find, ran[1]);

		// A token the catalog does not declare matches no context-scoped binding.
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.E), "lighting"));
		Assert.HasCount(2, ran);
	}

	[TestMethod]
	public void HandleKeyDown_NullEvent_Throws()
	{
		(KeyBindingDispatcher dispatcher, List<string> _, List<string> _) = CreateDispatcher();
		Assert.ThrowsExactly<ArgumentNullException>(() => dispatcher.HandleKeyDown(null!, null));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void HandleKeyDown_AltGr_IsIgnoredByDefaultAndDispatchesWhenOptedOut()
	{
		// Ctrl+Alt is the stroke that AltGr produces on a layout that has one, so the fixture binds Save to it.
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateCtrlAltService("S"));

		// The Polish programmer layout types the letter below for AltGr+S.
		KeyEventArgs altGr = TestKeyEvents.CreateKeyDown(Key.S, AvaloniaKeyModifiers.Control | AvaloniaKeyModifiers.Alt, "ś");

		Assert.IsTrue(altGr.IsAltGr());
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(altGr, null));
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(altGr, null, options: KeyDownHandlingOptions.Default));
		Assert.IsEmpty(ran);

		Assert.AreEqual(
			KeyStrokeDispatchOutcome.Dispatched,
			dispatcher.HandleKeyDown(altGr, null, options: new KeyDownHandlingOptions { IgnoreAltGr = false })
		);

		Assert.AreSequenceEqual([TestCommand.Save], ran);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void HandleKeyDown_CtrlAltOnAKeyThatTypesNothing_IsNotTreatedAsAltGr()
	{
		// Neither an F-key nor a letter without an AltGr character carries a symbol, so a Ctrl+Alt binding on one of them stays a binding.
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateCtrlAltService("F5"));

		KeyEventArgs chord = TestKeyEvents.CreateKeyDown(Key.F5, AvaloniaKeyModifiers.Control | AvaloniaKeyModifiers.Alt);

		Assert.IsFalse(chord.IsAltGr());
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(chord, null));
		Assert.AreSequenceEqual([TestCommand.Save], ran);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void HandleKeyDown_ARaisedAltGrPress_DispatchesNoCtrlAltStroke()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateCtrlAltService("S"));
			using var host = new RaisedKeyTestHost(dispatcher);

			// The platform raises AltGr+S as Control and Alt with the letter of the layout; the handler sees the event the window routes.
			host.Press(key: Key.S, modifiers: RawInputModifiers.Control | RawInputModifiers.Alt, physicalKey: PhysicalKey.S, keySymbol: "ś");

			Assert.IsEmpty(ran);
			Assert.AreSequenceEqual([KeyStrokeDispatchOutcome.NotHandled], host.Outcomes);
		});
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void HandleKeyDown_ARaisedCtrlAltPressWithoutASymbol_DispatchesTheBoundCommand()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateCtrlAltService("S"));
			using var host = new RaisedKeyTestHost(dispatcher);

			host.Press(key: Key.S, modifiers: RawInputModifiers.Control | RawInputModifiers.Alt, physicalKey: PhysicalKey.S, keySymbol: null);

			Assert.AreSequenceEqual([TestCommand.Save], ran);
			Assert.AreSequenceEqual([KeyStrokeDispatchOutcome.Dispatched], host.Outcomes);
		});
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	public void HandleKeyDown_CtrlAltWithASymbolOnLinuxAndMacOS_DispatchesTheBoundCommand()
	{
		// The symbol of these platforms ignores Control, so the pair marks a genuine chord and the default options let it through.
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateCtrlAltService("S"));

		KeyEventArgs chord = TestKeyEvents.CreateKeyDown(Key.S, AvaloniaKeyModifiers.Control | AvaloniaKeyModifiers.Alt, "s");

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(chord, null));
		Assert.AreSequenceEqual([TestCommand.Save], ran);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void HandleKeyDown_AnAltGrPressWithAGate_StillRecordsTheKeyAsHeld()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateCtrlAltService("S"));
			var window = new Window();
			window.Show();
			using var gate = new KeyRepeatGate(window);

			KeyEventArgs altGr = TestKeyEvents.CreateKeyDown(Key.S, AvaloniaKeyModifiers.Control | AvaloniaKeyModifiers.Alt, "ś");

			Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(altGr, null, gate));

			// The gate sees the press before the AltGr filter does, so the repeats of the held key stay repeats after AltGr is released.
			Assert.IsFalse(gate.Admit(TestKeyEvents.CreateKeyDown(Key.S)));
			Assert.IsEmpty(ran);

			window.Close();
		});
	}

	private static KeyBindingService CreateCtrlAltService(string keyName) =>
		CreateService(CreateOverrides(nameof(TestCommand.Save), (keyName, (int)(KeyModifiers.Control | KeyModifiers.Alt))));

	/// <summary>
	/// A shown window whose key-down event reaches the dispatcher the way the sample window routes it.
	/// </summary>
	private sealed class RaisedKeyTestHost : IDisposable
	{
		private readonly Window _window = new() { Content = new TextBox() };

		internal RaisedKeyTestHost(KeyBindingDispatcher dispatcher)
		{
			_window.AddHandler(InputElement.KeyDownEvent, (_, e) => Outcomes.Add(dispatcher.HandleKeyDown(e, null)), RoutingStrategies.Tunnel);
			_window.Show();
		}

		internal List<KeyStrokeDispatchOutcome> Outcomes { get; } = [];

		/// <summary>Raises a key press as the platform does, through the keyboard device of the window.</summary>
		internal void Press(Key key, RawInputModifiers modifiers, PhysicalKey physicalKey, string? keySymbol) =>
			_window.KeyPress(key, modifiers, physicalKey, keySymbol);

		public void Dispose() => _window.Close();
	}
}
