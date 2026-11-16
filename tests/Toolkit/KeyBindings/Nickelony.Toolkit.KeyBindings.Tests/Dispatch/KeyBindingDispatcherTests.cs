using System.Diagnostics.CodeAnalysis;
using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Tests;

[TestClass]
public sealed class KeyBindingDispatcherTests
{
	[TestMethod]
	public void Dispatch_BoundAndRunnable_DispatchesAndReportsDispatched()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> checkedCommands) = CreateDispatcher();

		KeyStrokeDispatchOutcome outcome = dispatcher.Dispatch(new KeyStroke(KeyCode.S, KeyModifiers.Control), null);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, outcome);
		Assert.HasCount(1, ran);
		Assert.AreEqual(TestCommand.Save, ran[0]);
		Assert.HasCount(1, checkedCommands);
		Assert.AreEqual(TestCommand.Save, checkedCommands[0]);
	}

	[TestMethod]
	public void Dispatch_BoundButCannotRun_ReportsNotHandledAndPassesResolvedCommand()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> checkedCommands) = CreateDispatcher(canRun: _ => false);

		KeyStrokeDispatchOutcome outcome = dispatcher.Dispatch(new KeyStroke(KeyCode.Z, KeyModifiers.Control), null);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, outcome);
		Assert.IsEmpty(ran);
		Assert.HasCount(1, checkedCommands);
		Assert.AreEqual(TestCommand.Undo, checkedCommands[0]);
	}

	[TestMethod]
	public void Dispatch_UnboundStroke_ReportsNotHandledAndDoesNotAskWhetherACommandCanRun()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> checkedCommands) = CreateDispatcher();

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.Dispatch(new KeyStroke(KeyCode.Q, KeyModifiers.Control), null));
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.Dispatch(new KeyStroke(KeyCode.S, KeyModifiers.None), null));

		Assert.IsEmpty(ran);
		Assert.IsEmpty(checkedCommands);
	}

	[TestMethod]
	public void Constructor_NullLookupOrHooksWithANullCallback_Throws()
	{
		var lookup = new StubOverlappingChordLookup(default, default);

		Assert.ThrowsExactly<ArgumentNullException>(() => new KeyBindingDispatcher(null!, new KeyBindingDispatcherHooks(_ => true, _ => { })));

		Assert.ThrowsExactly<ArgumentNullException>(() => new KeyBindingDispatcher(lookup, default));

		Assert.ThrowsExactly<ArgumentNullException>(() => new KeyBindingDispatcher(lookup, new KeyBindingDispatcherHooks(null!, _ => { })));

		Assert.ThrowsExactly<ArgumentNullException>(() => new KeyBindingDispatcher(lookup, new KeyBindingDispatcherHooks(_ => true, null!)));
	}

	/// <summary>
	/// Pins that a command that throws is the host's exception to handle: it propagates instead of being swallowed,
	/// and the dispatcher is not left holding a half-finished chord.
	/// </summary>
	[TestMethod]
	public void Dispatch_RunThrows_PropagatesAndLeavesNoPendingChord()
	{
		var thrown = new InvalidOperationException("The command failed.");

		KeyBindingDispatcher dispatcher = CreateDispatcher(CreateChordService(), run: _ => throw thrown).Dispatcher;

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.Dispatch(new KeyStroke(KeyCode.K, KeyModifiers.Control), null));

		InvalidOperationException actual = Assert.ThrowsExactly<InvalidOperationException>(() =>
			dispatcher.Dispatch(new KeyStroke(KeyCode.S, KeyModifiers.Control), null)
		);

		Assert.AreSame(thrown, actual);
		Assert.IsFalse(dispatcher.HasPendingChord);
	}

	/// <summary>
	/// Pins that the dispatcher survives a throwing command: the buffered chord was already released, so the next chord
	/// starts from a clean buffer and still dispatches.
	/// </summary>
	[TestMethod]
	public void Dispatch_AfterRunThrows_KeepsDispatching()
	{
		var attempts = new List<string>();

		KeyBindingDispatcher dispatcher = CreateDispatcher(
			CreateChordService(),

			run: command =>
			{
				attempts.Add(command);

				if (attempts.Count == 1)
					throw new InvalidOperationException("The first attempt fails.");
			}
		).Dispatcher;

		dispatcher.Dispatch(new KeyStroke(KeyCode.K, KeyModifiers.Control), null);

		Assert.ThrowsExactly<InvalidOperationException>(() => dispatcher.Dispatch(new KeyStroke(KeyCode.S, KeyModifiers.Control), null));

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.Dispatch(new KeyStroke(KeyCode.K, KeyModifiers.Control), null));
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(new KeyStroke(KeyCode.S, KeyModifiers.Control), null));

		Assert.HasCount(2, attempts);
		Assert.AreEqual(TestCommand.SaveAll, attempts[1]);
	}

	/// <summary>
	/// Pins the edge where the candidate chord is bound to a command that cannot run and is also a strict
	/// prefix of a longer bound chord whose command can: the continuation is the more specific intent, so the stroke
	/// is buffered (<see cref="KeyStrokeDispatchOutcome.Pending"/>) instead of being dropped.
	/// </summary>
	[TestMethod]
	public void Dispatch_CompletedButCannotRunAndIsAlsoAPrefixOfARunnableChord_ReportsPending()
	{
		var bound = new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control));
		var longer = new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control), new KeyStroke(KeyCode.S, KeyModifiers.Control));
		var ran = new List<string>();

		var dispatcher = new KeyBindingDispatcher(
			new StubOverlappingChordLookup(bound, longer),
			new KeyBindingDispatcherHooks(CanRunCommand: command => command == TestCommand.SaveAll, RunCommand: ran.Add)
		);

		KeyStrokeDispatchOutcome outcome = dispatcher.Dispatch(new KeyStroke(KeyCode.K, KeyModifiers.Control), null);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, outcome);
		Assert.IsTrue(dispatcher.HasPendingChord);
		Assert.IsEmpty(ran);
	}

	/// <summary>
	/// Pins the mirror of the pending edge: when neither the candidate chord's command nor the command
	/// of the longer chord it prefixes can run, the stroke is not part of a chord in progress, so it reports
	/// <see cref="KeyStrokeDispatchOutcome.NotHandled"/> and buffers nothing.
	/// </summary>
	[TestMethod]
	public void Dispatch_CompletedButCannotRunAndNoCommandUnderItCanRun_ReportsNotHandled()
	{
		var bound = new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control));
		var longer = new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control), new KeyStroke(KeyCode.S, KeyModifiers.Control));
		var ran = new List<string>();

		var dispatcher = new KeyBindingDispatcher(
			new StubOverlappingChordLookup(bound, longer),
			new KeyBindingDispatcherHooks(CanRunCommand: _ => false, RunCommand: ran.Add)
		);

		KeyStrokeDispatchOutcome outcome = dispatcher.Dispatch(new KeyStroke(KeyCode.K, KeyModifiers.Control), null);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, outcome);
		Assert.IsFalse(dispatcher.HasPendingChord);
		Assert.IsEmpty(ran);
	}

	/// <summary>
	/// Pins the mirror of the cannot-run prefix edge: when the candidate chord completes a command that can run
	/// and is also a strict prefix of a longer bound chord, the command runs instead of the stroke being buffered.
	/// A command that can run wins over a merely possible longer chord.
	/// </summary>
	[TestMethod]
	public void Dispatch_CompletedAndIsAlsoAPrefix_RunsTheCompletedCommand()
	{
		var bound = new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control));
		var longer = new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control), new KeyStroke(KeyCode.S, KeyModifiers.Control));
		var ran = new List<string>();

		var dispatcher = new KeyBindingDispatcher(
			new StubOverlappingChordLookup(bound, longer),
			new KeyBindingDispatcherHooks(CanRunCommand: _ => true, RunCommand: ran.Add)
		);

		KeyStrokeDispatchOutcome outcome = dispatcher.Dispatch(new KeyStroke(KeyCode.K, KeyModifiers.Control), null);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, outcome);
		Assert.IsFalse(dispatcher.HasPendingChord);
		Assert.HasCount(1, ran);
		Assert.AreEqual(TestCommand.Save, ran[0]);
	}

	[TestMethod]
	public void Dispatch_AResolverThatNamesEveryChordAPrefix_NeverBuildsAChordPastTheStrokeLimit()
	{
		var ran = new List<string>();
		var dispatcher = new KeyBindingDispatcher(new StubEndlessPrefixLookup(), new KeyBindingDispatcherHooks(_ => true, ran.Add));
		var stroke = new KeyStroke(KeyCode.A, KeyModifiers.None);

		for (int count = 1; count <= KeyChord.MaxStrokeCount; count++)
			Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.Dispatch(stroke, null), $"Stroke {count}.");

		Assert.AreEqual(KeyChord.MaxStrokeCount, dispatcher.PendingChord.Strokes.Length);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.Dispatch(stroke, null));
		Assert.IsFalse(dispatcher.HasPendingChord);
		Assert.IsEmpty(ran);

		// The buffer is free again, so the next stroke starts a chord.
		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.Dispatch(stroke, null));
	}

	/// <summary>
	/// A minimal <see cref="IKeyBindingResolver"/> that binds no chord and reports every chord as a prefix
	/// of a longer one.
	/// </summary>
	private sealed class StubEndlessPrefixLookup : IKeyBindingResolver
	{
		public bool TryGetCommandId(KeyChord keyChord, string? context, [NotNullWhen(true)] out string? command)
		{
			command = null;
			return false;
		}

		public bool TryGetCommandId(KeyChord keyChord, string? context, KeyBindingTier tier, [NotNullWhen(true)] out string? command)
		{
			command = null;
			return false;
		}

		public bool IsChordPrefix(KeyChord keyChord, string? context, Func<string, bool> commandPredicate) => true;

		public bool IsChordPrefix(KeyChord keyChord, string? context, KeyBindingTier tier, Func<string, bool> commandPredicate) =>
			tier == KeyBindingTier.AlwaysActive;
	}

	/// <summary>
	/// A minimal <see cref="IKeyBindingResolver"/> that binds one chord to <see cref="TestCommand.Save"/> and a longer
	/// chord it prefixes to <see cref="TestCommand.SaveAll"/>, so the dispatcher's completed-and-is-a-prefix edge
	/// is reachable.
	/// </summary>
	private sealed class StubOverlappingChordLookup(KeyChord bound, KeyChord longer) : IKeyBindingResolver
	{
		public bool TryGetCommandId(KeyChord keyChord, string? context, [NotNullWhen(true)] out string? command)
		{
			if (keyChord.Equals(bound))
			{
				command = TestCommand.Save;
				return true;
			}

			if (keyChord.Equals(longer))
			{
				command = TestCommand.SaveAll;
				return true;
			}

			command = null;
			return false;
		}

		public bool TryGetCommandId(KeyChord keyChord, string? context, KeyBindingTier tier, [NotNullWhen(true)] out string? command)
		{
			command = null;
			return tier == KeyBindingTier.AlwaysActive && TryGetCommandId(keyChord, context, out command);
		}

		public bool IsChordPrefix(KeyChord keyChord, string? context, Func<string, bool> commandPredicate) =>
			keyChord.Equals(bound) && commandPredicate(TestCommand.SaveAll);

		public bool IsChordPrefix(KeyChord keyChord, string? context, KeyBindingTier tier, Func<string, bool> commandPredicate) =>
			tier == KeyBindingTier.AlwaysActive && IsChordPrefix(keyChord, context, commandPredicate);
	}
}
