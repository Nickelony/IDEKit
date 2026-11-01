using Avalonia.Input;
using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;
using AvaloniaKeyModifiers = Avalonia.Input.KeyModifiers;

namespace Nickelony.Toolkit.KeyBindings.Avalonia.Tests;

[TestClass]
public sealed class KeyBindingDispatcherExtensionsTests
{
	[TestMethod]
	public void HandleKeyDown_BoundAndExecutable_ExecutesAndReportsExecuted()
	{
		(KeyBindingDispatcher dispatcher, List<string> executed, List<string> checkedCommands) = CreateDispatcher();

		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.S, AvaloniaKeyModifiers.Control);

		KeyStrokeDispatchOutcome outcome = dispatcher.HandleKeyDown(args, null);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Executed, outcome);
		Assert.HasCount(1, executed);
		Assert.AreEqual(TestCommand.Save, executed[0]);
		Assert.HasCount(1, checkedCommands);
		Assert.AreEqual(TestCommand.Save, checkedCommands[0]);
		Assert.IsFalse(args.Handled);
	}

	[TestMethod]
	public void HandleKeyDown_OnADispatcherChain_ExecutesTheFirstContextThatHandlesTheStroke()
	{
		(KeyBindingDispatcher editorDispatcher, List<string> editorExecuted, List<string> _) = CreateDispatcher();
		(KeyBindingDispatcher globalDispatcher, List<string> globalExecuted, List<string> _) = CreateDispatcher();

		var chain = new KeyBindingDispatcherChain([editorDispatcher, globalDispatcher]);

		KeyStrokeDispatchOutcome outcome = chain.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.S, AvaloniaKeyModifiers.Control), null);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Executed, outcome);
		Assert.HasCount(1, editorExecuted);
		Assert.IsEmpty(globalExecuted);
	}

	[TestMethod]
	public void HandleKeyDown_BoundButCannotExecute_ReportsNotHandledAndPassesResolvedCommand()
	{
		(KeyBindingDispatcher dispatcher, List<string> executed, List<string> checkedCommands) = CreateDispatcher(
			canExecute: _ => false
		);

		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.Z, AvaloniaKeyModifiers.Control);

		KeyStrokeDispatchOutcome outcome = dispatcher.HandleKeyDown(args, null);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, outcome);
		Assert.IsEmpty(executed);
		Assert.HasCount(1, checkedCommands);
		Assert.AreEqual(TestCommand.Undo, checkedCommands[0]);
	}

	[TestMethod]
	public void HandleKeyDown_UnboundOrDifferentlyModifiedKey_ReportsNotHandled()
	{
		(KeyBindingDispatcher dispatcher, List<string> executed, List<string> checkedCommands) = CreateDispatcher();

		Assert.AreEqual(
			KeyStrokeDispatchOutcome.NotHandled,
			dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.Q, AvaloniaKeyModifiers.Control), null)
		);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.S), null));

		Assert.AreEqual(
			KeyStrokeDispatchOutcome.NotHandled,
			dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.S, AvaloniaKeyModifiers.Control | AvaloniaKeyModifiers.Alt), null)
		);

		Assert.IsEmpty(executed);
		Assert.IsEmpty(checkedCommands);
	}

	[TestMethod]
	public void HandleKeyDown_ModifierOnlyAndImeKeys_ReportNotHandled()
	{
		(KeyBindingDispatcher dispatcher, List<string> executed, List<string> checkedCommands) = CreateDispatcher();

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.LeftCtrl), null));
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.ImeProcessed), null));

		Assert.IsEmpty(executed);
		Assert.IsEmpty(checkedCommands);
	}

	[TestMethod]
	public void HandleKeyDown_AlreadyHandledEvent_ReportsNotHandledWithoutDispatching()
	{
		(KeyBindingDispatcher dispatcher, List<string> executed, List<string> checkedCommands) = CreateDispatcher();

		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.S, AvaloniaKeyModifiers.Control);
		args.Handled = true;

		// The caller owns the input route, so an event another handler already consumed must not be
		// dispatched a second time - not even to report that the stroke is bound.
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(args, null));
		Assert.IsEmpty(executed);
		Assert.IsEmpty(checkedCommands);
	}

	[TestMethod]
	public void HandleKeyDown_ChordPrefixAndCompletion_ReportPendingThenExecuted()
	{
		(KeyBindingDispatcher dispatcher, List<string> executed, List<string> _) = CreateDispatcher(CreateChordService());

		KeyEventArgs first = TestKeyEvents.CreateKeyDown(Key.K, AvaloniaKeyModifiers.Control);
		KeyEventArgs second = TestKeyEvents.CreateKeyDown(Key.S, AvaloniaKeyModifiers.Control);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.HandleKeyDown(first, null));
		Assert.IsTrue(dispatcher.HasPendingChord);
		Assert.IsEmpty(executed);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Executed, dispatcher.HandleKeyDown(second, null));
		Assert.IsFalse(dispatcher.HasPendingChord);
		Assert.HasCount(1, executed);
		Assert.AreEqual(TestCommand.SaveAll, executed[0]);

		// The adapter reports rather than consumes for both non-failure outcomes, so the caller decides.
		Assert.IsFalse(first.Handled);
		Assert.IsFalse(second.Handled);
	}

	[TestMethod]
	public void HandleKeyDown_ChordPrefix_StillRespectsAnAlreadyHandledEvent()
	{
		(KeyBindingDispatcher dispatcher, List<string> executed, List<string> _) = CreateDispatcher(CreateChordService());

		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.K, AvaloniaKeyModifiers.Control);
		args.Handled = true;

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(args, null));
		Assert.IsFalse(dispatcher.HasPendingChord);
		Assert.IsEmpty(executed);
	}

	[TestMethod]
	public void HandleKeyDown_ContextScopedBinding_DispatchesOnlyInItsContext()
	{
		(KeyBindingDispatcher dispatcher, List<string> executed, List<string> _) = CreateDispatcher(CreateContextService());

		// E is bound to different commands in the two contexts, so the host's token decides which one runs.
		Assert.AreEqual(KeyStrokeDispatchOutcome.Executed, dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.E), GeometryContext));
		Assert.AreEqual(TestCommand.Build, executed[0]);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Executed, dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.E), TextureContext));
		Assert.AreEqual(TestCommand.Find, executed[1]);

		// A token the catalog does not declare matches no context-scoped binding.
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.E), "lighting"));
		Assert.HasCount(2, executed);
	}

	[TestMethod]
	public void HandleKeyDown_NullEvent_Throws()
	{
		(KeyBindingDispatcher dispatcher, List<string> _, List<string> _) = CreateDispatcher();
		Assert.ThrowsExactly<ArgumentNullException>(() => dispatcher.HandleKeyDown(null!, null));
	}
}
