using System.Reflection;
using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.CodeLenses;
using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeLenses;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeLenses;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.LanguageFeatures.Wpf.CodeLenses;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies that a click on a lens never lets an exception of the host's command runner reach the dispatcher.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class CodeLensControllerFactoryTests
{
	private const string Source = "local function a() end\nlocal function b() end\nprint(a, b)";

	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("lens-click-test.lua");

	private static readonly CodeLens s_clicked = new(new TextRange(0, 0), "Run", new CodeActionCommand("Run", "run"));

	[TestMethod]
	public void AClickWhoseRunnerReportsCancellation_IsIgnored_AndNothingReachesTheSynchronizationContext()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Source, null);

		using (window)
		using (var logger = new RecordingLogger())
		{
			using CodeLensController controller = Create(
				editor,
				tryRunAsync: (_, _) => Task.FromException<bool>(new TaskCanceledException("The command of the host timed out.")),
				logger
			);

			List<SendOrPostCallback> posted = Click(editor, s_clicked);

			Assert.IsEmpty(posted, "The handler let the exception go to the synchronization context.");
			Assert.IsEmpty(logger.Entries, "A cancellation is not a failure to report.");
		}
	}

	[TestMethod]
	public void AClickWhoseRunnerFails_IsLogged_AndNothingReachesTheSynchronizationContext()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Source, null);

		using (window)
		using (var logger = new RecordingLogger())
		{
			using CodeLensController controller = Create(
				editor,
				tryRunAsync: (_, _) => Task.FromException<bool>(new InvalidOperationException("The command failed.")),
				logger
			);

			List<SendOrPostCallback> posted = Click(editor, s_clicked);

			Assert.IsEmpty(posted, "The handler let the exception go to the synchronization context.");

			Assert.AreEqual(LogLevel.Warning, logger.Entries.Single(entry => entry.EventId.Id == 1133).Level);
		}
	}

	[TestMethod]
	public void DisposingTheController_CancelsTheTokenOfARunningCommand_WithoutAnEscape()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Source, null);

		using (window)
		using (var logger = new RecordingLogger())
		{
			var running = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			CancellationToken received = default;

			CodeLensController controller = Create(
				editor,

				tryRunAsync: (_, token) =>
				{
					received = token;
					token.Register(() => running.TrySetCanceled(token));

					return running.Task;
				},

				logger
			);

			List<SendOrPostCallback> posted = Click(editor, s_clicked);

			Assert.IsFalse(received.IsCancellationRequested);

			controller.Dispose();

			Assert.IsTrue(received.IsCancellationRequested);

			// The runner's canceled task completes on the thread that disposed the controller, and the handler resumes through the context it captured.
			DrainFaults(posted);

			Assert.IsEmpty(logger.Entries);
		}
	}

	private static CodeLensController Create(
		TextEditor editor,
		Func<CodeActionCommand, CancellationToken, Task<bool>> tryRunAsync,
		ILogger logger
	)
	{
		return CodeLensControllerFactory.Create(
			textArea: editor.TextArea,
			DocumentUri,
			provider: new EmptyProvider(),
			tryRunAsync,
			presentation: null,

			options: CodeLensControllerOptions.Default with
			{
				SettleDelay = TimeSpan.Zero,
			},

			logger
		);
	}

	// Raises the event that a press on a lens raises, with a capturing context installed, as the dispatcher's context stands in the real click, and
	// returns what the handler posted to it: the continuations of an await and the exceptions that an async void method could not hand to a caller.
	private static List<SendOrPostCallback> Click(TextEditor editor, CodeLens lens)
	{
		CodeLensGenerator generator = editor.TextArea.TextView.ElementGenerators.OfType<CodeLensGenerator>().Single();

		var raise = (EventHandler<LensActivatedEventArgs>?)
			typeof(CodeLensGenerator).GetField(nameof(CodeLensGenerator.LensActivated), BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(generator);

		var context = new CapturingContext();
		SynchronizationContext? previous = SynchronizationContext.Current;

		SynchronizationContext.SetSynchronizationContext(context);

		try
		{
			raise!.Invoke(generator, new LensActivatedEventArgs(lens));
		}
		finally
		{
			SynchronizationContext.SetSynchronizationContext(previous);
		}

		return context.Posted;
	}

	// Runs the posted callbacks the way the dispatcher would, so an exception of the handler fails the test at the call that let it escape.
	private static void DrainFaults(List<SendOrPostCallback> posted)
	{
		foreach (SendOrPostCallback callback in posted.ToArray())
			callback(null);
	}

	private sealed class CapturingContext : SynchronizationContext
	{
		internal List<SendOrPostCallback> Posted { get; } = [];

		public override void Post(SendOrPostCallback d, object? state) => Posted.Add(_ => d(state));

		public override void Send(SendOrPostCallback d, object? state) => d(state);
	}

	private sealed class EmptyProvider : ICodeLensProvider
	{
		public Task<IReadOnlyList<CodeLens>?> GetCodeLensesAsync(CodeLensRequest request, CancellationToken cancellationToken = default) =>
			Task.FromResult<IReadOnlyList<CodeLens>?>([]);
	}
}
