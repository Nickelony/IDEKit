using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Pins the one-line connection of a command runner to the dispatcher (<c>runner.CanRun</c> and a start of the run): a key
/// runs a command that the context supports, and neither an unsupported nor an unavailable one.
/// </summary>
[TestClass]
public sealed class KeyBindingDispatcherCommandRunnerTests
{
	private static CommandDescriptor Command(string id, List<string> ran) =>
		CommandDescriptor.CreateWithoutResult(
			id,
			CommandKind.Action,

			(_, _) =>
			{
				ran.Add(id);
				return Task.CompletedTask;
			}
		);

	private static KeyBindingDispatcher CreateDispatcher(CommandRunner runner)
	{
		(KeyBindingDispatcher dispatcher, _, _) = KeyBindingTestHelpers.CreateDispatcher(
			canRun: runner.CanRun,
			run: id => runner.Start(new CommandRunRequest(id))
		);

		return dispatcher;
	}

	[TestMethod]
	public void Dispatch_ACommandTheContextSupports_RunsFromItsKey()
	{
		var ran = new List<string>();
		var runner = new CommandRunner(new CommandCatalog([Command(TestCommand.Save, ran).WithSupport(() => true)]));

		KeyStrokeDispatchOutcome outcome = CreateDispatcher(runner).Dispatch(new KeyStroke(KeyCode.S, KeyModifiers.Control), null);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, outcome);
		Assert.AreSequenceEqual([TestCommand.Save], ran);
	}

	[TestMethod]
	public void Dispatch_AnUnsupportedCommand_DoesNotRunFromItsKeyAndTheStrokeIsNotConsumed()
	{
		var ran = new List<string>();
		bool supported = false;

		var runner = new CommandRunner(new CommandCatalog([Command(TestCommand.Save, ran).WithSupport(() => supported)]));
		KeyBindingDispatcher dispatcher = CreateDispatcher(runner);

		KeyStrokeDispatchOutcome refused = dispatcher.Dispatch(new KeyStroke(KeyCode.S, KeyModifiers.Control), null);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, refused);
		Assert.IsEmpty(ran);

		supported = true;

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(new KeyStroke(KeyCode.S, KeyModifiers.Control), null));
		Assert.AreSequenceEqual([TestCommand.Save], ran);
	}

	[TestMethod]
	public void Dispatch_AnUnsupportedAndAnUnavailableCommand_AreTreatedAlike()
	{
		var ran = new List<string>();

		var runner = new CommandRunner(
			new CommandCatalog([
				Command(TestCommand.Save, ran).WithSupport(() => false),
				Command(TestCommand.Undo, ran).WithAvailability(() => "Nothing to undo."),
			])
		);

		KeyBindingDispatcher dispatcher = CreateDispatcher(runner);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.Dispatch(new KeyStroke(KeyCode.S, KeyModifiers.Control), null));
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.Dispatch(new KeyStroke(KeyCode.Z, KeyModifiers.Control), null));
		Assert.IsEmpty(ran);
	}
}
