using System.Windows.Input;
using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Wpf.Tests;

[STATestClass]
public sealed partial class KeyBindingDispatcherExtensionsTests
{
	[TestMethod]
	public void HandleKeyDown_BoundAndRunnable_DispatchesAndReportsDispatched()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> checkedCommands) = CreateDispatcher();

		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.S, Key.LeftCtrl);

		KeyStrokeDispatchOutcome outcome = dispatcher.HandleKeyDown(args, null);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, outcome);
		Assert.HasCount(1, ran);
		Assert.AreEqual(TestCommand.Save, ran[0]);
		Assert.HasCount(1, checkedCommands);
		Assert.AreEqual(TestCommand.Save, checkedCommands[0]);
		Assert.IsFalse(args.Handled);
	}

	[TestMethod]
	public void HandleKeyDown_OnADispatcherChain_DispatchesToTheFirstContextThatHandlesTheStroke()
	{
		(KeyBindingDispatcher editorDispatcher, List<string> editorRan, List<string> _) = CreateDispatcher();
		(KeyBindingDispatcher globalDispatcher, List<string> globalRan, List<string> _) = CreateDispatcher();

		var chain = new KeyBindingDispatcherChain([editorDispatcher, globalDispatcher]);

		KeyStrokeDispatchOutcome outcome = chain.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.S, Key.LeftCtrl), null);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, outcome);
		Assert.HasCount(1, editorRan);
		Assert.IsEmpty(globalRan);
	}

	[TestMethod]
	public void HandleKeyDown_BoundButCannotRun_ReportsNotHandledAndPassesResolvedCommand()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> checkedCommands) = CreateDispatcher(canRun: _ => false);

		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.Z, Key.LeftCtrl);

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

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.Q, Key.LeftCtrl), null));
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.S), null));

		Assert.AreEqual(
			KeyStrokeDispatchOutcome.NotHandled,
			dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.S, Key.LeftCtrl, Key.LeftAlt), null)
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

		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.S, Key.LeftCtrl);
		args.Handled = true;

		// The caller owns the input route, so an event another handler already consumed must not be
		// dispatched a second time - not even to report that the stroke is bound.
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(args, null));
		Assert.IsEmpty(ran);
		Assert.IsEmpty(checkedCommands);
	}

	[TestMethod]
	public void HandleKeyDown_AutoRepeat_IsIgnoredByDefaultAndDispatchesWhenOptedIn()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher();

		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.S, Key.LeftCtrl);

		WpfInternalsTestHelpers.MarkRepeat(args);

		// A held key must not run the command once per repeat ...
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(args, null));
		Assert.IsEmpty(ran);

		// ... unless the host opts in for commands that are meant to repeat.
		Assert.AreEqual(
			KeyStrokeDispatchOutcome.Dispatched,
			dispatcher.HandleKeyDown(args, null, new KeyDownHandlingOptions { IgnoreAutoRepeat = false })
		);

		Assert.HasCount(1, ran);
		Assert.AreEqual(TestCommand.Save, ran[0]);
	}

	[TestMethod]
	public void HandleKeyDown_HeldKeyOfARepeatingChord_WaitsForASecondPressUnlessAutoRepeatIsNotIgnored()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateRepeatedStrokeService());

		KeyEventArgs press = TestKeyEvents.CreateKeyDown(Key.K, Key.LeftCtrl);
		KeyEventArgs repeat = TestKeyEvents.CreateKeyDown(Key.K, Key.LeftCtrl);

		WpfInternalsTestHelpers.MarkRepeat(repeat);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.HandleKeyDown(press, null));

		// The repeats of the held key report the press they repeat without touching the buffered stroke ...
		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.HandleKeyDown(repeat, null));
		Assert.IsTrue(dispatcher.HasPendingChord);
		Assert.IsEmpty(ran);

		// ... unless the host lets them through, and then the first repeat completes the chord.
		Assert.AreEqual(
			KeyStrokeDispatchOutcome.Dispatched,
			dispatcher.HandleKeyDown(repeat, null, new KeyDownHandlingOptions { IgnoreAutoRepeat = false })
		);

		Assert.AreSequenceEqual([TestCommand.Find], ran);
	}

	[TestMethod]
	public void HandleKeyDown_AltGr_IsIgnoredByDefaultAndDispatchesWhenOptedIn()
	{
		// Ctrl+Alt is the stroke shape AltGr produces on a layout that has one, so the fixture binds Save to it.
		KeyBindingService service = CreateService(CreateOverrides(nameof(TestCommand.Save), ("S", (int)(KeyModifiers.Control | KeyModifiers.Alt))));

		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(service);

		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.S, Key.LeftCtrl, Key.RightAlt);

		Assert.IsTrue(args.IsAltGr());

		// The stroke types a character on an AltGr layout, so it must not fire the Ctrl+Alt binding ...
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(args, null));
		Assert.IsEmpty(ran);

		// ... unless the host knows its layouts never report AltGr.
		Assert.AreEqual(
			KeyStrokeDispatchOutcome.Dispatched,
			dispatcher.HandleKeyDown(args, null, new KeyDownHandlingOptions { IgnoreAltGr = false })
		);

		Assert.HasCount(1, ran);
		Assert.AreEqual(TestCommand.Save, ran[0]);
	}

	/// <summary>
	/// Pins that a Ctrl+RightAlt chord on a non-character key is a genuine binding and is not dropped by the default
	/// AltGr filter.
	/// </summary>
	[TestMethod]
	public void HandleKeyDown_CtrlAltOnANonCharacterKey_IsNotTreatedAsAltGr()
	{
		KeyBindingService service = CreateService(CreateOverrides(nameof(TestCommand.Save), ("F5", (int)(KeyModifiers.Control | KeyModifiers.Alt))));

		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(service);

		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.F5, Key.LeftCtrl, Key.RightAlt);

		Assert.IsFalse(args.IsAltGr());
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(args, null));
		Assert.HasCount(1, ran);
		Assert.AreEqual(TestCommand.Save, ran[0]);
	}

	/// <summary>
	/// Pins that the two filters are independent: opting out of one does not disable the other, so an event
	/// that is both an auto-repeat and an AltGr stroke still needs both opt-outs to dispatch.
	/// </summary>
	[TestMethod]
	public void HandleKeyDown_FilterFlags_AreIndependent()
	{
		KeyBindingService service = CreateService(CreateOverrides(nameof(TestCommand.Save), ("S", (int)(KeyModifiers.Control | KeyModifiers.Alt))));

		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(service);

		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.S, Key.LeftCtrl, Key.RightAlt);
		WpfInternalsTestHelpers.MarkRepeat(args);

		Assert.IsTrue(args.IsAltGr());
		Assert.IsTrue(args.IsRepeat);

		// Each opt-out on its own leaves the other filter active ...
		Assert.AreEqual(
			KeyStrokeDispatchOutcome.NotHandled,
			dispatcher.HandleKeyDown(args, null, new KeyDownHandlingOptions { IgnoreAutoRepeat = false })
		);

		Assert.AreEqual(
			KeyStrokeDispatchOutcome.NotHandled,
			dispatcher.HandleKeyDown(args, null, new KeyDownHandlingOptions { IgnoreAltGr = false })
		);

		Assert.IsEmpty(ran);

		// ... and only opting out of both dispatches the event.
		Assert.AreEqual(
			KeyStrokeDispatchOutcome.Dispatched,
			dispatcher.HandleKeyDown(args, null, new KeyDownHandlingOptions { IgnoreAutoRepeat = false, IgnoreAltGr = false })
		);

		Assert.HasCount(1, ran);
		Assert.AreEqual(TestCommand.Save, ran[0]);
	}

	[TestMethod]
	public void HandleKeyDown_ChordPrefixAndCompletion_ReportPendingThenDispatched()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateChordService());

		KeyEventArgs first = TestKeyEvents.CreateKeyDown(Key.K, Key.LeftCtrl);
		KeyEventArgs second = TestKeyEvents.CreateKeyDown(Key.S, Key.LeftCtrl);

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

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.K, Key.LeftCtrl), null));

		// The caller marks every outcome but NotHandled as consumed, so the wrong stroke is neither typed nor run by the focused control.
		Assert.AreEqual(KeyStrokeDispatchOutcome.Abandoned, dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.X, Key.LeftCtrl), null));
		Assert.IsFalse(dispatcher.HasPendingChord);
		Assert.IsEmpty(ran);
	}

	[TestMethod]
	public void HandleKeyDown_ChordPrefix_StillRespectsAnAlreadyHandledEvent()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateChordService());

		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.K, Key.LeftCtrl);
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
}
