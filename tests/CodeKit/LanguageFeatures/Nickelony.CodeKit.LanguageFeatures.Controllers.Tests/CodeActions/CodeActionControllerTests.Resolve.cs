using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>
/// Covers how the controller runs a chosen action: the provider resolves an action without an edit,
/// the host's hook applies it, and the provider then runs its command, each only for the action the user chose
/// and only while the editor still holds the text the action was requested for.
/// </summary>
public sealed partial class CodeActionControllerTests
{
	private static readonly WorkspaceEdit s_edit = new([
		new TextDocumentEdit(
			TestDocumentUris.Of("a.lua"),
			[new TextEdit(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 1)), "x")]
		),
	]);

	private static readonly CodeActionCommand s_command = new("Remove spaces", "lua.removeSpace", ["file:///a.lua"]);

	/// <summary>
	/// A provider that offers what the test publishes, resolves and runs commands as the test scripts,
	/// and logs each call in the order it happens.
	/// </summary>
	private sealed class ScriptedProvider(CodeActionTestHost host, List<string> events)
		: ICodeActionProvider,
			ICodeActionResolver,
			ICodeActionCommandRunner
	{
		internal List<CodeAction> Resolved { get; } = [];

		internal List<CodeActionCommand> Ran { get; } = [];

		internal Func<CodeAction, CancellationToken, Task<CodeAction>> Resolve { get; set; } = static (action, _) => Task.FromResult(action);

		internal Func<bool> RunCommand { get; set; } = static () => true;

		public Task<IReadOnlyList<CodeAction>> GetCodeActionsAsync(CodeActionRequest request, CancellationToken cancellationToken = default) =>
			host.GetCodeActionsAsync(request, cancellationToken);

		public Task<CodeAction> ResolveAsync(CodeAction action, CancellationToken cancellationToken = default)
		{
			events.Add("resolve");
			Resolved.Add(action);

			return Resolve(action, cancellationToken);
		}

		public Task<bool> TryRunAsync(CodeActionCommand command, CancellationToken cancellationToken = default)
		{
			events.Add("run");
			Ran.Add(command);

			return Task.FromResult(RunCommand());
		}
	}

	private static (
		CodeActionTestHost Host,
		ScriptedProvider Provider,
		CodeActionController Controller,
		List<string> Events
	) CreateResolvingController(RecordingLogger? logger = null)
	{
		var host = new CodeActionTestHost();
		var events = new List<string>();
		var provider = new ScriptedProvider(host, events);

		host.ApplyEditAsync = _ =>
		{
			events.Add("apply");
			return Task.FromResult(true);
		};

		return (host, provider, host.CreateController(logger: logger, provider: provider), events);
	}

	private static void Publish(CodeActionTestHost host, CodeActionController controller, params CodeAction[] actions)
	{
		host.RequestCodeActionsAsync = (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>(actions);
		host.RunToCompletion(controller.RequestAsync());
	}

	private static CodeActionRunOutcome Execute(CodeActionTestHost host, CodeActionController controller, CodeAction action)
	{
		Task<CodeActionRunOutcome> execution = controller.RunAsync(action);

		host.RunToCompletion(execution);

		return execution.Result;
	}

	[TestMethod]
	public void RunAsync_ResolvesAnActionWithoutAnEditBeforeTheHookApplies()
	{
		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, List<string> events) = CreateResolvingController();

		using (host)
		{
			using (controller)
			{
				var resolved = new CodeAction("Add using", s_edit, kind: "quickfix");

				provider.Resolve = (_, _) => Task.FromResult(resolved);

				Publish(host, controller, new CodeAction("Add using", kind: "quickfix", data: "offer"));

				Assert.AreEqual(CodeActionRunOutcome.Completed, Execute(host, controller, controller.Actions[0]));
				Assert.AreSequenceEqual(["resolve", "apply"], events);
				Assert.HasCount(1, host.Applied);
				Assert.AreSame(resolved.Edit, host.Applied[0]);
				Assert.AreEqual("Add using", provider.Resolved[0].Title);
			}
		}
	}

	[TestMethod]
	public void RunAsync_RunsAnActionOfASubmenuLikeAnyOtherPublishedAction()
	{
		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, List<string> events) = CreateResolvingController();

		using (host)
		{
			using (controller)
			{
				var resolved = new CodeAction("in Source", s_edit, kind: "quickfix");

				provider.Resolve = (_, _) => Task.FromResult(resolved);

				var leaf = new CodeAction("in Source", kind: "quickfix", data: "offer");
				var group = new CodeAction("Suppress CS0168") { Children = [leaf] };

				Publish(host, controller, new CodeAction("Suppress or configure issues") { Children = [group] });

				Assert.AreEqual(CodeActionRunOutcome.Completed, Execute(host, controller, leaf));
				Assert.AreSequenceEqual(["resolve", "apply"], events);
				Assert.AreSame(resolved.Edit, Assert.ContainsSingle(host.Applied));
			}
		}
	}

	[TestMethod]
	public void RunAsync_ForASubmenu_RunsNothingAndReportsNotResolved()
	{
		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, List<string> events) = CreateResolvingController();

		using (host)
		{
			using (controller)
			{
				Publish(host, controller, new CodeAction("More") { Children = [new CodeAction("One", data: "offer")] });

				Assert.AreEqual(CodeActionRunOutcome.NotResolved, Execute(host, controller, controller.Actions[0]));
				Assert.IsEmpty(provider.Resolved);
				Assert.IsEmpty(events);
				Assert.IsEmpty(host.Applied);
			}
		}
	}

	[TestMethod]
	public void RunAsync_ForAChildThatNoPublishedActionHolds_IsStale()
	{
		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, List<string> events) = CreateResolvingController();

		using (host)
		{
			using (controller)
			{
				Publish(host, controller, new CodeAction("More") { Children = [new CodeAction("One", data: "offer")] });

				Assert.AreEqual(CodeActionRunOutcome.Stale, Execute(host, controller, new CodeAction("Other", data: "offer")));
				Assert.IsEmpty(provider.Resolved);
				Assert.IsEmpty(events);
			}
		}
	}

	[TestMethod]
	public void RunAsync_ResolvesNothingUntilTheUserChoosesAnAction_AndThenOnlyThatOne()
	{
		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, List<string> events) = CreateResolvingController();

		using (host)
		{
			using (controller)
			{
				Publish(
					host,
					controller,
					new CodeAction("First", data: "one"),
					new CodeAction("Second", data: "two"),
					new CodeAction("Third", data: "three")
				);

				Assert.HasCount(3, controller.Actions);
				Assert.IsEmpty(provider.Resolved);
				Assert.IsEmpty(events);

				Execute(host, controller, controller.Actions[1]);

				Assert.HasCount(1, provider.Resolved);
				Assert.AreEqual("Second", provider.Resolved[0].Title);
			}
		}
	}

	[TestMethod]
	public void RunAsync_DoesNotResolveAnActionThatCarriesAnEdit()
	{
		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, List<string> events) = CreateResolvingController();

		using (host)
		{
			using (controller)
			{
				Publish(host, controller, new CodeAction("Fix it", s_edit, data: "offer"));

				Assert.AreEqual(CodeActionRunOutcome.Completed, Execute(host, controller, controller.Actions[0]));
				Assert.IsEmpty(provider.Resolved);
				Assert.AreSequenceEqual(["apply"], events);
			}
		}
	}

	[TestMethod]
	public void RunAsync_RunsTheCommandOnlyAfterTheHookApplied()
	{
		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, List<string> events) = CreateResolvingController();

		using (host)
		{
			using (controller)
			{
				Publish(host, controller, new CodeAction("Fix and clean", s_edit, command: s_command));

				Assert.AreEqual(CodeActionRunOutcome.Completed, Execute(host, controller, controller.Actions[0]));
				Assert.AreSequenceEqual(["apply", "run"], events);
				Assert.AreSame(s_command, provider.Ran[0]);
			}
		}
	}

	[TestMethod]
	public void RunAsync_RunsTheCommandOfAnActionWithoutAnEdit()
	{
		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, List<string> events) = CreateResolvingController();

		using (host)
		{
			using (controller)
			{
				Publish(host, controller, new CodeAction("Mark as defined global", command: s_command));

				Assert.AreEqual(CodeActionRunOutcome.Completed, Execute(host, controller, controller.Actions[0]));
				Assert.AreSequenceEqual(["run"], events);
				Assert.IsEmpty(host.Applied);
			}
		}
	}

	[TestMethod]
	public void RunAsync_DoesNotRunTheCommandWhenTheHookFails()
	{
		var logger = new RecordingLogger();

		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, List<string> events) = CreateResolvingController(
			logger
		);

		using (host)
		{
			using (controller)
			{
				host.ApplyEditAsync = _ =>
				{
					events.Add("apply");
					throw new InvalidOperationException("The edit was refused.");
				};

				Publish(host, controller, new CodeAction("Fix and clean", s_edit, command: s_command));

				Assert.AreEqual(CodeActionRunOutcome.HookFailed, Execute(host, controller, controller.Actions[0]));
				Assert.AreSequenceEqual(["apply"], events);
				Assert.IsEmpty(provider.Ran);
				Assert.AreEqual(1031, logger.Entries[^1].EventId.Id);
			}
		}
	}

	[TestMethod]
	public void RunAsync_WhenTheHookRefusesTheEdit_ReportsEditRefusedLogsItAndRunsNoCommand()
	{
		var logger = new RecordingLogger();

		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, List<string> events) = CreateResolvingController(
			logger
		);

		using (host)
		{
			using (controller)
			{
				host.ApplyEditAsync = _ =>
				{
					events.Add("apply");
					return Task.FromResult(false);
				};

				Publish(host, controller, new CodeAction("Fix and clean", s_edit, command: s_command));

				Assert.AreEqual(CodeActionRunOutcome.EditRefused, Execute(host, controller, controller.Actions[0]));
				Assert.AreSequenceEqual(["apply"], events);
				Assert.IsEmpty(provider.Ran);
				Assert.AreEqual(1035, logger.Entries[^1].EventId.Id);
				Assert.AreEqual("CodeActionEditRefused", logger.Entries[^1].EventId.Name);
				Assert.Contains("Fix and clean", logger.Entries[^1].Message);
			}
		}
	}

	[TestMethod]
	public void RunAsync_WhenTheHookRefusesTheEditOfAResolvedAction_ReportsEditRefused()
	{
		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, List<string> events) = CreateResolvingController();

		using (host)
		{
			using (controller)
			{
				host.ApplyEditAsync = _ =>
				{
					events.Add("apply");
					return Task.FromResult(false);
				};

				provider.Resolve = (_, _) => Task.FromResult(new CodeAction("Add using", s_edit, command: s_command));

				Publish(host, controller, new CodeAction("Add using", data: "offer"));

				Assert.AreEqual(CodeActionRunOutcome.EditRefused, Execute(host, controller, controller.Actions[0]));
				Assert.AreSequenceEqual(["resolve", "apply"], events);
				Assert.IsEmpty(provider.Ran);
			}
		}
	}

	[TestMethod]
	public void RunAsync_WhenTheHookAnswersFalseAfterTheCallerCanceled_ReportsCanceledAndLogsNoRefusal()
	{
		var logger = new RecordingLogger();

		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, List<string> events) = CreateResolvingController(
			logger
		);

		using (host)
		{
			using (controller)
			{
				var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

				host.ApplyEditAsync = _ => gate.Task;

				Publish(host, controller, new CodeAction("Fix and clean", s_edit, command: s_command));

				using var cancellation = new CancellationTokenSource();

				Task<CodeActionRunOutcome> execution = controller.RunAsync(controller.Actions[0], cancellation.Token);

				host.Dispatcher.PumpUntil(() => host.ExecuteTokens.Count == 1);
				cancellation.Cancel();

				// A hook that stops because of the token answers false, which is not a refusal of the edit.
				gate.SetResult(false);
				host.RunToCompletion(execution);

				Assert.AreEqual(CodeActionRunOutcome.Canceled, execution.Result);
				Assert.IsEmpty(provider.Ran);
				Assert.IsEmpty(logger.Entries.Where(static entry => entry.EventId.Id == 1035));
			}
		}
	}

	[TestMethod]
	public void RunAsync_ForAnActionWithNeitherAnEditNorACommand_ReportsNotResolvedAndAsksTheHostNothing()
	{
		var logger = new RecordingLogger();
		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, List<string> events) = CreateResolvingController(logger);

		using (host)
		{
			using (controller)
			{
				Publish(host, controller, new CodeAction("Does nothing"));

				Assert.AreEqual(CodeActionRunOutcome.NotResolved, Execute(host, controller, controller.Actions[0]));
				Assert.IsEmpty(events);
				Assert.IsEmpty(host.Applied);
				Assert.IsEmpty(provider.Ran);
				Assert.AreEqual(1033, logger.Entries[^1].EventId.Id);
			}
		}
	}

	[TestMethod]
	public void RunAsync_ReportsACommandThatTheProviderDidNotRun()
	{
		var logger = new RecordingLogger();
		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, _) = CreateResolvingController(logger);

		using (host)
		{
			using (controller)
			{
				provider.RunCommand = static () => false;

				Publish(host, controller, new CodeAction("Mark as defined global", command: s_command));

				Assert.AreEqual(CodeActionRunOutcome.CommandFailed, Execute(host, controller, controller.Actions[0]));
				Assert.AreEqual(1034, logger.Entries[^1].EventId.Id);
			}
		}
	}

	[TestMethod]
	public void RunAsync_ReportsACommandThatTheProviderFailedToRun()
	{
		var logger = new RecordingLogger();
		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, _) = CreateResolvingController(logger);

		using (host)
		{
			using (controller)
			{
				provider.RunCommand = static () => throw new InvalidOperationException("The server failed.");

				Publish(host, controller, new CodeAction("Mark as defined global", command: s_command));

				Assert.AreEqual(CodeActionRunOutcome.CommandFailed, Execute(host, controller, controller.Actions[0]));
				Assert.AreEqual(1030, logger.Entries[^1].EventId.Id);
			}
		}
	}

	[TestMethod]
	public void RunAsync_RefusesAnActionWhoseDocumentChangedSinceItWasOffered()
	{
		var logger = new RecordingLogger();

		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, List<string> events) = CreateResolvingController(
			logger
		);

		using (host)
		{
			using (controller)
			{
				Publish(host, controller, new CodeAction("Add using", data: "offer"), new CodeAction("Mark as defined global", command: s_command));

				host.Source.EditDocument("one\ntwo\nthree\nfour");

				Assert.AreEqual(CodeActionRunOutcome.Stale, Execute(host, controller, controller.Actions[0]));
				Assert.AreEqual(CodeActionRunOutcome.Stale, Execute(host, controller, controller.Actions[1]));

				// Neither the resolution, the hook nor the command ran against the newer text.
				Assert.IsEmpty(events);
				Assert.IsEmpty(host.Applied);
				Assert.AreEqual(1032, logger.Entries[^1].EventId.Id);
			}
		}
	}

	[TestMethod]
	public void RunAsync_RefusesAnEditOnlyActionWhoseDocumentChangedSinceItWasOffered()
	{
		var logger = new RecordingLogger();
		(CodeActionTestHost host, _, CodeActionController controller, List<string> events) = CreateResolvingController(logger);

		using (host)
		{
			using (controller)
			{
				Publish(host, controller, new CodeAction("Fix it", s_edit));

				host.Source.EditDocument("one\ntwo\nthree\nfour");

				Assert.AreEqual(CodeActionRunOutcome.Stale, Execute(host, controller, controller.Actions[0]));
				Assert.IsEmpty(events);
				Assert.IsEmpty(host.Applied);
				Assert.AreEqual(1032, logger.Entries[^1].EventId.Id);
			}
		}
	}

	[TestMethod]
	public void RunAsync_ComparesTheEditorWithTheTextOfTheSelectionNotWithTheTextTheHostPutInTheRequest()
	{
		(CodeActionTestHost host, _, CodeActionController controller, List<string> events) = CreateResolvingController();

		using (host)
		{
			using (controller)
			{
				// A request builder that reports other text than the editor holds cannot make a stale action look current.
				host.BuildRequest = static _ => new CodeActionRequest(CodeActionTestHost.DocumentUri, "unrelated", new TextRange(0, 0));

				Publish(host, controller, new CodeAction("Fix it", s_edit));

				Assert.AreEqual(CodeActionRunOutcome.Completed, Execute(host, controller, controller.Actions[0]));
				Assert.AreSequenceEqual(["apply"], events);

				host.Source.EditDocument("one\ntwo\nthree\nfour");

				Assert.AreEqual(CodeActionRunOutcome.Stale, Execute(host, controller, controller.Actions[0]));
				Assert.AreSequenceEqual(["apply"], events);
			}
		}
	}

	[TestMethod]
	public void RunAsync_RefusesAnActionThatANewerPublicationReplaced()
	{
		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, List<string> events) = CreateResolvingController();

		using (host)
		{
			using (controller)
			{
				Publish(host, controller, new CodeAction("Old", data: "old"));

				CodeAction old = controller.Actions[0];

				Publish(host, controller, new CodeAction("New", data: "new"));

				Assert.AreEqual(CodeActionRunOutcome.Stale, Execute(host, controller, old));
				Assert.IsEmpty(events);
				Assert.IsEmpty(provider.Resolved);
			}
		}
	}

	[TestMethod]
	public void RunAsync_RefusesAnActionThatWasNeverPublished()
	{
		(CodeActionTestHost host, _, CodeActionController controller, List<string> events) = CreateResolvingController();

		using (host)
		{
			using (controller)
			{
				Assert.AreEqual(CodeActionRunOutcome.Stale, Execute(host, controller, new CodeAction("Fix it", s_edit)));
				Assert.IsEmpty(events);
			}
		}
	}

	[TestMethod]
	public void RunAsync_WhenTheTextChangesWhileTheProviderResolves_AppliesNothing()
	{
		var logger = new RecordingLogger();

		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, List<string> events) = CreateResolvingController(
			logger
		);

		using (host)
		{
			using (controller)
			{
				var gate = new TaskCompletionSource<CodeAction>(TaskCreationOptions.RunContinuationsAsynchronously);

				provider.Resolve = (_, _) => gate.Task;

				Publish(host, controller, new CodeAction("Add using", data: "offer"));

				Task<CodeActionRunOutcome> execution = controller.RunAsync(controller.Actions[0]);

				host.Source.EditDocument("one\ntwo\nthree\nfour");
				gate.SetResult(new CodeAction("Add using", s_edit));
				host.RunToCompletion(execution);

				Assert.AreEqual(CodeActionRunOutcome.Stale, execution.Result);
				Assert.AreSequenceEqual(["resolve"], events);
				Assert.IsEmpty(host.Applied);
				Assert.AreEqual(1032, logger.Entries[^1].EventId.Id);
			}
		}
	}

	[TestMethod]
	public void RunAsync_WhenTheTextChangesAndTheDebounceRepublishesWhileTheProviderResolves_AppliesNothing()
	{
		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, List<string> events) = CreateResolvingController();

		using (host)
		{
			using (controller)
			{
				var gate = new TaskCompletionSource<CodeAction>(TaskCreationOptions.RunContinuationsAsynchronously);

				provider.Resolve = (_, _) => gate.Task;

				Publish(host, controller, new CodeAction("Add using", data: "offer"));

				CodeAction offered = controller.Actions[0];
				Task<CodeActionRunOutcome> execution = controller.RunAsync(offered);

				// The user types, the debounce settles, and the controller publishes the actions it requested for the newer text.
				host.Source.EditDocument("one\ntwo\nthree\nfour");

				host.RequestCodeActionsAsync = static (_, _) =>
					Task.FromResult<IReadOnlyList<CodeAction>>([new CodeAction("Add using", data: "newer offer")]);

				host.PassDebounce();
				host.Dispatcher.PumpUntilIdle();

				Assert.AreEqual("one\ntwo\nthree\nfour", host.Requests[^1].DocumentText);
				Assert.AreNotEqual(offered, controller.Actions[0]);

				gate.SetResult(new CodeAction("Add using", s_edit));
				host.RunToCompletion(execution);

				Assert.AreEqual(CodeActionRunOutcome.Stale, execution.Result);
				Assert.AreSequenceEqual(["resolve"], events);
				Assert.IsEmpty(host.Applied);
			}
		}
	}

	[TestMethod]
	public void RunAsync_WhenOnlyTheCaretMovesWhileTheProviderResolves_AppliesTheAction()
	{
		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, List<string> events) = CreateResolvingController();

		using (host)
		{
			using (controller)
			{
				var gate = new TaskCompletionSource<CodeAction>(TaskCreationOptions.RunContinuationsAsynchronously);

				provider.Resolve = (_, _) => gate.Task;

				Publish(host, controller, new CodeAction("Add using", data: "offer"));

				Task<CodeActionRunOutcome> execution = controller.RunAsync(controller.Actions[0]);

				host.Source.MoveCaret(2);
				gate.SetResult(new CodeAction("Add using", s_edit));
				host.RunToCompletion(execution);

				Assert.AreEqual(CodeActionRunOutcome.Completed, execution.Result);
				Assert.AreSequenceEqual(["resolve", "apply"], events);
			}
		}
	}

	[TestMethod]
	public void RunAsync_ASecondCallForAnActionThatIsStillRunning_DoesNothing()
	{
		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, List<string> events) = CreateResolvingController();

		using (host)
		{
			using (controller)
			{
				var gate = new TaskCompletionSource<CodeAction>(TaskCreationOptions.RunContinuationsAsynchronously);

				provider.Resolve = (_, _) => gate.Task;

				Publish(host, controller, new CodeAction("Add using", data: "offer"));

				CodeAction action = controller.Actions[0];

				Task<CodeActionRunOutcome> first = controller.RunAsync(action);
				Task<CodeActionRunOutcome> second = controller.RunAsync(action);

				Assert.IsTrue(second.IsCompleted);
				Assert.AreEqual(CodeActionRunOutcome.AlreadyRunning, second.Result);

				gate.SetResult(new CodeAction("Add using", s_edit));
				host.RunToCompletion(first);

				Assert.AreEqual(CodeActionRunOutcome.Completed, first.Result);
				Assert.AreSequenceEqual(["resolve", "apply"], events);
				Assert.HasCount(1, host.Applied);
			}
		}
	}

	[TestMethod]
	public void RunAsync_AfterTheFirstCallEnded_AllowsTheSameActionAgain()
	{
		(CodeActionTestHost host, _, CodeActionController controller, List<string> events) = CreateResolvingController();

		using (host)
		{
			using (controller)
			{
				int calls = 0;

				// The first hook call fails, so the guard for the action must clear after a failure and after a success.
				host.ApplyEditAsync = _ =>
				{
					events.Add("apply");
					return ++calls == 1 ? throw new InvalidOperationException("The edit was refused.") : Task.FromResult(true);
				};

				Publish(host, controller, new CodeAction("Fix it", s_edit));

				CodeAction action = controller.Actions[0];

				Assert.AreEqual(CodeActionRunOutcome.HookFailed, Execute(host, controller, action));
				Assert.AreEqual(CodeActionRunOutcome.Completed, Execute(host, controller, action));
				Assert.AreEqual(CodeActionRunOutcome.Completed, Execute(host, controller, action));
				Assert.AreSequenceEqual(["apply", "apply", "apply"], events);
			}
		}
	}

	[TestMethod]
	public void RunAsync_WhenTheResolutionLeavesNeitherAnEditNorACommand_AppliesNothingAndLogsIt()
	{
		var logger = new RecordingLogger();
		(CodeActionTestHost host, _, CodeActionController controller, List<string> events) = CreateResolvingController(logger);

		using (host)
		{
			using (controller)
			{
				Publish(host, controller, new CodeAction("Add using", data: "offer"));

				Assert.AreEqual(CodeActionRunOutcome.NotResolved, Execute(host, controller, controller.Actions[0]));
				Assert.AreSequenceEqual(["resolve"], events);
				Assert.IsEmpty(host.Applied);
				Assert.AreEqual(1033, logger.Entries[^1].EventId.Id);
				Assert.AreEqual("CodeActionNotResolved", logger.Entries[^1].EventId.Name);
			}
		}
	}

	[TestMethod]
	public void RunAsync_WhenTheProviderFailsToResolve_AppliesNothingAndLogsIt()
	{
		var logger = new RecordingLogger();

		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, List<string> events) = CreateResolvingController(
			logger
		);

		using (host)
		{
			using (controller)
			{
				provider.Resolve = static (_, _) => throw new InvalidOperationException("The server failed.");

				Publish(host, controller, new CodeAction("Add using", data: "offer"));

				Assert.AreEqual(CodeActionRunOutcome.NotResolved, Execute(host, controller, controller.Actions[0]));
				Assert.AreSequenceEqual(["resolve"], events);
				Assert.AreEqual(1030, logger.Entries[^1].EventId.Id);
			}
		}
	}

	[TestMethod]
	public void RunAsync_RunsTheCommandThatTheResolutionAdded()
	{
		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, List<string> events) = CreateResolvingController();

		using (host)
		{
			using (controller)
			{
				provider.Resolve = (_, _) => Task.FromResult(new CodeAction("Add using", command: s_command));

				Publish(host, controller, new CodeAction("Add using", data: "offer"));

				Assert.AreEqual(CodeActionRunOutcome.Completed, Execute(host, controller, controller.Actions[0]));
				Assert.AreSequenceEqual(["resolve", "run"], events);
				Assert.IsEmpty(host.Applied);
			}
		}
	}

	[TestMethod]
	public void RunAsync_ForAProviderThatCannotResolveOrRun_HandsTheEditToTheHookAndReportsCommandFailed()
	{
		var logger = new RecordingLogger();

		using var host = new CodeActionTestHost();
		using CodeActionController controller = host.CreateController(logger: logger);

		Publish(host, controller, new CodeAction("Add using", s_edit, data: "offer", command: s_command));

		CodeAction action = controller.Actions[0];

		Assert.AreEqual(CodeActionRunOutcome.CommandFailed, Execute(host, controller, action));
		Assert.HasCount(1, host.Applied);
		Assert.AreSame(s_edit, host.Applied[0]);
		Assert.AreEqual(1034, logger.Entries[^1].EventId.Id, "The command that no runner could run is logged.");
	}

	[TestMethod]
	public void RunAsync_ForAProviderThatCannotResolveOrRun_ReportsNotResolvedForAnActionWithoutAnEdit()
	{
		var logger = new RecordingLogger();

		using var host = new CodeActionTestHost();
		using CodeActionController controller = host.CreateController(logger: logger);

		Publish(host, controller, new CodeAction("Add using", data: "offer", command: s_command));

		Assert.AreEqual(CodeActionRunOutcome.NotResolved, Execute(host, controller, controller.Actions[0]));
		Assert.IsEmpty(host.Applied);
		Assert.AreEqual(1033, logger.Entries[^1].EventId.Id);
	}

	[TestMethod]
	public void RunAsync_DisposedWhileTheProviderResolves_StopsWithoutLoggingAFailure()
	{
		var logger = new RecordingLogger();

		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, List<string> events) = CreateResolvingController(
			logger
		);

		using (host)
		{
			provider.Resolve = async (action, cancellationToken) =>
			{
				await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
				return action;
			};

			Publish(host, controller, new CodeAction("Add using", data: "offer"));

			Task<CodeActionRunOutcome> execution = controller.RunAsync(controller.Actions[0]);

			controller.Dispose();
			host.RunToCompletion(execution);

			Assert.AreEqual(CodeActionRunOutcome.Canceled, execution.Result);
			Assert.AreSequenceEqual(["resolve"], events);
			Assert.IsEmpty(logger.Entries.Where(static entry => entry.EventId.Id is 1030 or 1031 or 1033));
		}
	}

	[TestMethod]
	public void RunAsync_DisposedBetweenTheEditAndTheCommand_RunsNoCommand()
	{
		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, List<string> events) = CreateResolvingController();

		using (host)
		{
			host.ApplyEditAsync = _ =>
			{
				events.Add("apply");
				controller.Dispose();

				return Task.FromResult(true);
			};

			Publish(host, controller, new CodeAction("Fix and clean", s_edit, command: s_command));

			Assert.AreEqual(CodeActionRunOutcome.Canceled, Execute(host, controller, controller.Actions[0]));
			Assert.AreSequenceEqual(["apply"], events);
			Assert.IsEmpty(provider.Ran);
		}
	}

	[TestMethod]
	public void RunAsync_ARefusedActionWithAShortTitle_LogsTheTitleWhole()
	{
		var logger = new RecordingLogger();
		(CodeActionTestHost host, _, CodeActionController controller, _) = CreateResolvingController(logger);

		using (host)
		{
			using (controller)
			{
				Publish(host, controller, new CodeAction("Add using", s_edit));

				host.Source.EditDocument("one\ntwo\nthree\nfour");

				Assert.AreEqual(CodeActionRunOutcome.Stale, Execute(host, controller, controller.Actions[0]));
				Assert.Contains("'Add using'", logger.Entries[^1].Message);
				Assert.DoesNotContain("[cut:", logger.Entries[^1].Message);
			}
		}
	}

	[TestMethod]
	public void RunAsync_AStaleActionWithATitlePastTheLoggedBound_LogsTheTitleCut()
	{
		var logger = new RecordingLogger();
		(CodeActionTestHost host, _, CodeActionController controller, _) = CreateResolvingController(logger);
		string title = new('t', 10 * TextTruncator.MaxLoggedCharacters);

		using (host)
		{
			using (controller)
			{
				Publish(host, controller, new CodeAction(title, s_edit));

				host.Source.EditDocument("one\ntwo\nthree\nfour");

				Assert.AreEqual(CodeActionRunOutcome.Stale, Execute(host, controller, controller.Actions[0]));

				RecordingLogger.LogEntry entry = logger.Entries[^1];

				Assert.AreEqual(1032, entry.EventId.Id);
				Assert.Contains($"[cut: {title.Length} characters]", entry.Message);
				Assert.IsLessThan(TextTruncator.MaxLoggedCharacters + 200, entry.Message.Length);
			}
		}
	}

	[TestMethod]
	public void RunAsync_ATitlePastTheLoggedBoundWhenTheTextChangesWhileTheProviderResolves_LogsTheTitleCut()
	{
		var logger = new RecordingLogger();
		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, _) = CreateResolvingController(logger);
		string title = new('t', 10 * TextTruncator.MaxLoggedCharacters);

		using (host)
		{
			using (controller)
			{
				var gate = new TaskCompletionSource<CodeAction>(TaskCreationOptions.RunContinuationsAsynchronously);

				provider.Resolve = (_, _) => gate.Task;

				Publish(host, controller, new CodeAction(title, data: "offer"));

				Task<CodeActionRunOutcome> execution = controller.RunAsync(controller.Actions[0]);

				host.Source.EditDocument("one\ntwo\nthree\nfour");
				gate.SetResult(new CodeAction(title, s_edit));
				host.RunToCompletion(execution);

				Assert.AreEqual(CodeActionRunOutcome.Stale, execution.Result);

				RecordingLogger.LogEntry entry = logger.Entries[^1];

				Assert.AreEqual(1032, entry.EventId.Id);
				Assert.Contains($"[cut: {title.Length} characters]", entry.Message);
			}
		}
	}

	[TestMethod]
	public void RunAsync_AnUnresolvedActionWithATitlePastTheLoggedBound_LogsTheTitleCut()
	{
		var logger = new RecordingLogger();
		(CodeActionTestHost host, _, CodeActionController controller, _) = CreateResolvingController(logger);
		string title = new('t', 10 * TextTruncator.MaxLoggedCharacters);

		using (host)
		{
			using (controller)
			{
				Publish(host, controller, new CodeAction(title, data: "offer"));

				Assert.AreEqual(CodeActionRunOutcome.NotResolved, Execute(host, controller, controller.Actions[0]));

				RecordingLogger.LogEntry entry = logger.Entries[^1];

				Assert.AreEqual(1033, entry.EventId.Id);
				Assert.Contains($"[cut: {title.Length} characters]", entry.Message);
				Assert.IsLessThan(TextTruncator.MaxLoggedCharacters + 200, entry.Message.Length);
			}
		}
	}

	[TestMethod]
	public void RunAsync_ACommandThatDidNotRun_LogsAnOverlongCommandNameAndTitleCutAndAShortOneWhole()
	{
		var logger = new RecordingLogger();
		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, _) = CreateResolvingController(logger);
		string longText = new('c', 10 * TextTruncator.MaxLoggedCharacters);

		using (host)
		{
			using (controller)
			{
				provider.RunCommand = static () => false;

				Publish(host, controller, new CodeAction("Short title", command: new CodeActionCommand("Run", longText)));

				Assert.AreEqual(CodeActionRunOutcome.CommandFailed, Execute(host, controller, controller.Actions[0]));

				RecordingLogger.LogEntry cutCommand = logger.Entries[^1];

				Assert.AreEqual(1034, cutCommand.EventId.Id);
				Assert.Contains($"[cut: {longText.Length} characters]", cutCommand.Message);
				Assert.Contains("'Short title'", cutCommand.Message);
				Assert.IsLessThan(TextTruncator.MaxLoggedCharacters + 200, cutCommand.Message.Length);

				Publish(host, controller, new CodeAction(longText, command: s_command));

				Assert.AreEqual(CodeActionRunOutcome.CommandFailed, Execute(host, controller, controller.Actions[0]));

				RecordingLogger.LogEntry cutTitle = logger.Entries[^1];

				Assert.Contains("'lua.removeSpace'", cutTitle.Message);
				Assert.Contains($"[cut: {longText.Length} characters]", cutTitle.Message);
				Assert.IsLessThan(TextTruncator.MaxLoggedCharacters + 200, cutTitle.Message.Length);
			}
		}
	}

	[TestMethod]
	public void RunAsync_AfterDisposal_ReportsTheDisposal()
	{
		using var host = new CodeActionTestHost();
		CodeActionController controller = host.CreateController();

		controller.Dispose();

		Assert.AreEqual(CodeActionRunOutcome.Canceled, Execute(host, controller, new CodeAction("Fix it", s_edit)));
		Assert.IsEmpty(host.Applied);
	}
}
