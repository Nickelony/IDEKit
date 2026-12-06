using System.Diagnostics;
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
/// Verifies that a click on a lens never lets an exception of the host's command runner reach the dispatcher,
/// and that the lenses of the lines on show are the ones that are resolved.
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
	public void AClickWhoseCommandTheRunnerDeclined_IsLoggedAsAWarningWithTheTitleOfTheLens()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Source, null);

		using (window)
		using (var logger = new RecordingLogger())
		{
			using CodeLensController controller = Create(editor, tryRunAsync: (_, _) => Task.FromResult(false), logger);

			List<SendOrPostCallback> posted = Click(editor, s_clicked);

			Assert.IsEmpty(posted, "The handler let the exception go to the synchronization context.");

			RecordingLogger.LogEntry entry = Assert.ContainsSingle(logger.Entries);

			Assert.AreEqual(1134, entry.EventId.Id);
			Assert.AreEqual("CodeLensCommandNotRun", entry.EventId.Name);
			Assert.AreEqual(LogLevel.Warning, entry.Level);
			Assert.Contains("Run", entry.Message);
		}
	}

	[TestMethod]
	public void AClickWhoseCommandTheRunnerRan_LogsNothing()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Source, null);

		using (window)
		using (var logger = new RecordingLogger())
		{
			using CodeLensController controller = Create(editor, tryRunAsync: (_, _) => Task.FromResult(true), logger);

			Assert.IsEmpty(Click(editor, s_clicked));
			Assert.IsEmpty(logger.Entries);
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

	[TestMethod]
	public void DisposingTheController_WhileARunningCommandThrowsOnItsCancellation_StillRemovesTheGenerator()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Source, null);

		using (window)
		using (var logger = new RecordingLogger())
		{
			CancellationToken received = default;

			CodeLensController controller = Create(
				editor,

				tryRunAsync: (_, token) =>
				{
					received = token;
					token.Register(static () => throw new InvalidOperationException("The registration of the host failed."));

					return new TaskCompletionSource<bool>().Task;
				},

				logger
			);

			Click(editor, s_clicked);

			Assert.HasCount(1, editor.TextArea.TextView.ElementGenerators.OfType<CodeLensGenerator>());

			controller.Dispose();

			Assert.IsTrue(received.IsCancellationRequested);

			Assert.IsEmpty(
				editor.TextArea.TextView.ElementGenerators.OfType<CodeLensGenerator>(),
				"A registration that throws on cancellation skipped the rest of the detach."
			);
		}
	}

	[TestMethod]
	public void OnlyTheLensesOfTheShownLines_AreResolved_AndAScrollResolvesTheOnesThatCameIntoView()
	{
		string source = string.Join("\n", Enumerable.Range(0, 2_000).Select(index => $"local function f{index}() end"));
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(source, null);

		using (window)
		{
			var provider = new ResolvingProvider([
				.. Enumerable.Range(0, 2_000).Select(index => new CodeLens(new TextRange(editor.Document.GetLineByNumber(index + 1).Offset, 0))),
			]);

			using CodeLensController controller = CodeLensControllerFactory.Create(
				textArea: editor.TextArea,
				DocumentUri,
				provider,
				tryRunAsync: (_, _) => Task.FromResult(true),
				presentation: null,
				overscanLines: 0,

				options: CodeLensControllerOptions.Default with
				{
					DebounceDelay = TimeSpan.Zero,
				},

				logger: null
			);

			editor.TextArea.TextView.EnsureVisualLines();
			DispatcherTestHelpers.PumpUntil(() => provider.Resolved.Count > 0);
			DispatcherTestHelpers.PumpFrames(TimeSpan.FromMilliseconds(100.0));

			int shownLines = provider.Resolved.Count;

			Assert.IsLessThan(200, shownLines, "Only the lenses of the lines on show are resolved.");

			editor.ScrollToLine(1_500);
			editor.TextArea.TextView.EnsureVisualLines();

			int lineStart = editor.Document.GetLineByNumber(1_500).Offset;

			DispatcherTestHelpers.PumpUntil(() => provider.Resolved.Contains(lineStart));

			Assert.IsLessThan(400, provider.Resolved.Count, "The scroll resolves the lenses that came into view, and no others.");
		}
	}

	[TestMethod]
	public void TheLensesOfTheShownLines_AreResolvedWhenTheAnswerArrives_NotAfterAnotherDebounceDelay()
	{
		string source = string.Join("\n", Enumerable.Range(0, 200).Select(index => $"local function f{index}() end"));
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(source, null);

		using (window)
		{
			var provider = new ResolvingProvider([
				.. Enumerable.Range(0, 200).Select(index => new CodeLens(new TextRange(editor.Document.GetLineByNumber(index + 1).Offset, 0))),
			]);

			var debounceDelay = TimeSpan.FromSeconds(3.0);

			using CodeLensController controller = CodeLensControllerFactory.Create(
				textArea: editor.TextArea,
				DocumentUri,
				provider,
				tryRunAsync: (_, _) => Task.FromResult(true),
				presentation: null,
				overscanLines: 0,

				options: CodeLensControllerOptions.Default with
				{
					DebounceDelay = debounceDelay,
				},

				logger: null
			);

			editor.TextArea.TextView.EnsureVisualLines();
			DispatcherTestHelpers.PumpUntil(() => provider.FirstResolveAt is not null, TimeSpan.FromSeconds(10.0));

			Assert.IsNotNull(provider.FirstAnswerAt);

			Assert.IsLessThan(
				debounceDelay / 2,
				provider.FirstResolveAt!.Value - provider.FirstAnswerAt.Value,
				"The offsets of the answer are current, so the resolve calls of the lines on show do not wait for the debounce delay again."
			);
		}
	}

	[TestMethod]
	public void IsEnabled_False_RemovesTheLenses_AndTrueDrawsThemAgain()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Source, null);

		using (window)
		{
			var provider = new ResolvingProvider([s_clicked]);

			using CodeLensController controller = CodeLensControllerFactory.Create(
				textArea: editor.TextArea,
				DocumentUri,
				provider,
				tryRunAsync: (_, _) => Task.FromResult(true),
				presentation: null,
				overscanLines: null,

				options: CodeLensControllerOptions.Default with
				{
					DebounceDelay = TimeSpan.Zero,
				},

				logger: null
			);

			CodeLensGenerator generator = editor.TextArea.TextView.ElementGenerators.OfType<CodeLensGenerator>().Single();

			editor.TextArea.TextView.EnsureVisualLines();
			DispatcherTestHelpers.PumpUntil(() => generator.Lenses.Count == 1);

			controller.IsEnabled = false;
			Assert.IsEmpty(generator.Lenses);

			controller.IsEnabled = true;
			DispatcherTestHelpers.PumpUntil(() => generator.Lenses.Count == 1);
		}
	}

	private static CodeLensController Create(TextEditor editor, Func<CodeActionCommand, CancellationToken, Task<bool>> tryRunAsync, ILogger logger)
	{
		return CodeLensControllerFactory.Create(
			textArea: editor.TextArea,
			DocumentUri,
			provider: new EmptyProvider(),
			tryRunAsync,
			presentation: null,
			overscanLines: null,

			options: CodeLensControllerOptions.Default with
			{
				DebounceDelay = TimeSpan.Zero,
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
			typeof(CodeLensGenerator)
				.GetField(nameof(CodeLensGenerator.LensActivated), BindingFlags.Instance | BindingFlags.NonPublic)!
				.GetValue(generator);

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

	private sealed class ResolvingProvider(IReadOnlyList<CodeLens> lenses) : ICodeLensProvider, ICodeLensResolver
	{
		private readonly object _lock = new();
		private readonly HashSet<int> _resolved = [];
		private readonly Stopwatch _clock = Stopwatch.StartNew();

		private long _firstAnswerTicks = -1;
		private long _firstResolveTicks = -1;

		internal TimeSpan? FirstAnswerAt => ToTime(Interlocked.Read(ref _firstAnswerTicks));

		internal TimeSpan? FirstResolveAt => ToTime(Interlocked.Read(ref _firstResolveTicks));

		internal IReadOnlyCollection<int> Resolved
		{
			get
			{
				lock (_lock)
					return [.. _resolved];
			}
		}

		public Task<IReadOnlyList<CodeLens>?> GetCodeLensesAsync(CodeLensRequest request, CancellationToken cancellationToken = default)
		{
			Interlocked.CompareExchange(ref _firstAnswerTicks, _clock.Elapsed.Ticks, -1);
			return Task.FromResult<IReadOnlyList<CodeLens>?>(lenses);
		}

		public Task<CodeLens> ResolveAsync(CodeLens lens, CancellationToken cancellationToken = default)
		{
			Interlocked.CompareExchange(ref _firstResolveTicks, _clock.Elapsed.Ticks, -1);

			lock (_lock)
				_resolved.Add(lens.Range.Offset);

			return Task.FromResult(new CodeLens(lens.Range, "1 reference", new CodeActionCommand("1 reference", "show.references")));
		}

		private static TimeSpan? ToTime(long ticks) => ticks < 0 ? null : TimeSpan.FromTicks(ticks);
	}

	private sealed class EmptyProvider : ICodeLensProvider
	{
		public Task<IReadOnlyList<CodeLens>?> GetCodeLensesAsync(CodeLensRequest request, CancellationToken cancellationToken = default) =>
			Task.FromResult<IReadOnlyList<CodeLens>?>([]);
	}
}
