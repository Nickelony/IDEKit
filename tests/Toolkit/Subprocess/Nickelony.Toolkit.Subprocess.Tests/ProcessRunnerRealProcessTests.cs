using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Nickelony.Toolkit.Subprocess.Tests;

/// <summary>
/// Verifies the runner against real child processes: output, outcomes, encoding,
/// pipe draining and process-tree termination.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
public sealed class ProcessRunnerRealProcessTests
{
	// The descendant's work delay doubles as the absence window's lower bound; the start deadline is generous
	// because a cold descendant shell takes a moment to launch on a loaded machine.
	private static readonly TimeSpan s_descendantWorkDelay = TimeSpan.FromSeconds(3);
	private static readonly TimeSpan s_descendantStartDeadline = TimeSpan.FromSeconds(20);
	private static readonly TimeSpan s_descendantAbsenceMargin = TimeSpan.FromSeconds(2);

	[TestMethod]
	[Timeout(30_000, CooperativeCancellation = true)]
	public async Task RunAsync_RealProcess_CompletesAndCapturesOutput()
	{
		var runner = new ProcessRunner();

		ProcessRunResult result = await runner.RunAsync(
			TestRequests.Default with
			{
				FileName = TestCommands.ShellFileName,
				RawArguments = TestCommands.Echo("hello from a real process"),
				RedirectStandardOutput = true,
				Timeout = TimeSpan.FromSeconds(30),
			},

			TestContext.CancellationToken
		);

		Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);
		Assert.AreEqual(0, result.ExitCode);
		Assert.IsNotNull(result.StandardOutput);
		Assert.AreEqual("hello from a real process", result.StandardOutput.Trim());
	}

	[TestMethod]
	[Timeout(30_000, CooperativeCancellation = true)]
	public void Run_MissingExecutable_ReportsStartFailedWithTheWin32Exception()
	{
		var runner = new ProcessRunner();

		ProcessRunResult result = runner.Run(TestRequests.Default with { FileName = MissingPath() }, TestContext.CancellationToken);

		Assert.AreEqual(ProcessRunOutcome.StartFailed, result.Outcome);
		Assert.IsInstanceOfType<Win32Exception>(result.Exception);
		Assert.IsFalse(result.Succeeded);
		Assert.IsNull(result.ProcessId);
		Assert.IsNull(result.ExitCode);
	}

	[TestMethod]
	[Timeout(30_000, CooperativeCancellation = true)]
	public async Task RunAsync_MissingExecutable_ReportsStartFailedWithTheWin32Exception()
	{
		var runner = new ProcessRunner();

		ProcessRunResult result = await runner.RunAsync(TestRequests.Default with { FileName = MissingPath() }, TestContext.CancellationToken);

		Assert.AreEqual(ProcessRunOutcome.StartFailed, result.Outcome);
		Assert.IsInstanceOfType<Win32Exception>(result.Exception);
		Assert.IsFalse(result.Succeeded);
	}

	[TestMethod]
	[Timeout(30_000, CooperativeCancellation = true)]
	public void Run_MissingWorkingDirectory_ReportsStartFailedWithTheWin32Exception()
	{
		var runner = new ProcessRunner();

		ProcessRunResult result = runner.Run(
			TestRequests.Default with
			{
				FileName = TestCommands.ShellFileName,
				RawArguments = TestCommands.Echo("never runs"),
				WorkingDirectory = MissingPath(),
			},

			TestContext.CancellationToken
		);

		Assert.AreEqual(ProcessRunOutcome.StartFailed, result.Outcome);
		Assert.IsInstanceOfType<Win32Exception>(result.Exception);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[Timeout(30_000, CooperativeCancellation = true)]
	public void Run_ShellExecuteOfAMissingFile_ReportsStartFailedWithTheWin32Exception()
	{
		var runner = new ProcessRunner();

		ProcessRunResult result = runner.Run(
			TestRequests.Default with
			{
				FileName = MissingPath() + ".txt",
				UseShellExecute = true,
			},

			TestContext.CancellationToken
		);

		Assert.AreEqual(ProcessRunOutcome.StartFailed, result.Outcome);
		Assert.IsInstanceOfType<Win32Exception>(result.Exception);
	}

	[TestMethod]
	[Timeout(30_000, CooperativeCancellation = true)]
	public void Run_RealProcessOutputBeyondTheCaptureBound_ReportsBoundedTruncatedOutput()
	{
		var runner = new ProcessRunner(new ProcessRunnerOptions { MaxCapturedCharactersPerStream = 8 });

		ProcessRunResult result = runner.Run(
			TestRequests.Default with
			{
				FileName = TestCommands.ShellFileName,
				RawArguments = TestCommands.Echo("0123456789"),
				RedirectStandardOutput = true,
				Timeout = TimeSpan.FromSeconds(30),
			},

			TestContext.CancellationToken
		);

		Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);
		Assert.AreEqual("01234567", result.StandardOutput);
		Assert.IsTrue(result.StandardOutputTruncated);
		Assert.IsFalse(result.StandardErrorTruncated);
	}

	[TestMethod]
	[Timeout(30_000, CooperativeCancellation = true)]
	public void Run_RealProcessWithTheBoundRemoved_CapturesEveryCharacterWithoutTruncation()
	{
		var runner = new ProcessRunner(new ProcessRunnerOptions { MaxCapturedCharactersPerStream = null });

		ProcessRunResult result = runner.Run(
			TestRequests.Default with
			{
				FileName = TestCommands.ShellFileName,
				RawArguments = TestCommands.Echo("0123456789"),
				RedirectStandardOutput = true,
				Timeout = TimeSpan.FromSeconds(30),
			},

			TestContext.CancellationToken
		);

		Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);
		Assert.AreEqual("0123456789", result.StandardOutput?.Trim());
		Assert.IsFalse(result.StandardOutputTruncated);
	}

	[TestMethod]
	[Timeout(30_000, CooperativeCancellation = true)]
	public void Run_RealProcessTimeout_TerminatesAndConfirmsTheExit()
	{
		var runner = new ProcessRunner();

		ProcessRunResult result = runner.Run(
			TestRequests.Default with
			{
				FileName = TestCommands.ShellFileName,
				RawArguments = TestCommands.Sleep(TimeSpan.FromSeconds(30)),
				Timeout = TimeSpan.FromMilliseconds(300),
			},

			TestContext.CancellationToken
		);

		Assert.AreEqual(ProcessRunOutcome.TimedOut, result.Outcome);

		// The termination confirmation observes the killed child and reports the failure exit code of the
		// forced termination instead of leaving the exit unobserved.
		Assert.AreNotEqual(0, RequireObservedExitCode(result), "A forcibly terminated process must report a failure exit code.");
	}

	[TestMethod]
	[Timeout(30_000, CooperativeCancellation = true)]
	public async Task RunAsync_RealProcessCancellation_TerminatesAndConfirmsTheExit()
	{
		var runner = new ProcessRunner();
		using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

		ProcessRunResult result = await runner.RunAsync(
			TestRequests.Default with
			{
				FileName = TestCommands.ShellFileName,
				RawArguments = TestCommands.Sleep(TimeSpan.FromSeconds(30)),
			},

			cancellation.Token
		);

		Assert.AreEqual(ProcessRunOutcome.Canceled, result.Outcome);
		Assert.AreNotEqual(0, RequireObservedExitCode(result), "A forcibly terminated process must report a failure exit code.");
	}

	[TestMethod]
	[Timeout(30_000, CooperativeCancellation = true)]
	public void Run_ExplicitStandardOutputEncoding_DecodesNonAsciiOutput()
	{
		// The child copies raw UTF-8 bytes, so the decoding under test is the runner's explicit encoding and not a
		// code-page side effect of the shell.
		const string text = "compilation caf\u00E9";
		string payloadFile = Path.Combine(Path.GetTempPath(), "NickelonyProcessesEncoding_" + Guid.NewGuid().ToString("N") + ".txt");
		File.WriteAllBytes(payloadFile, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text));

		try
		{
			var runner = new ProcessRunner();

			ProcessRunResult result = runner.Run(
				TestRequests.Default with
				{
					FileName = TestCommands.ShellFileName,
					RawArguments = TestCommands.PrintFile(payloadFile),
					RedirectStandardOutput = true,
					StandardOutputEncoding = Encoding.UTF8,
					Timeout = TimeSpan.FromSeconds(30),
				},

				TestContext.CancellationToken
			);

			Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);
			Assert.IsNotNull(result.StandardOutput);
			Assert.AreEqual(text, result.StandardOutput.Trim());
		}
		finally
		{
			File.Delete(payloadFile);
		}
	}

	[TestMethod]
	[Timeout(30_000, CooperativeCancellation = true)]
	[DataRow(null, DisplayName = "WithTheRuntimeDefaultEncoding")]
	[DataRow("utf-8", DisplayName = "WithAnExplicitUtf8Encoding")]
	[DataRow("iso-8859-1", DisplayName = "WithAnEncodingTheMarkOverrides")]
	public void Run_LeadingUtf8ByteOrderMark_IsConsumedAndSelectsUtf8Decoding(string? encodingName)
	{
		const string text = "compilation caf\u00E9";
		byte[] payload = [.. Encoding.UTF8.GetPreamble(), .. new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text)];

		ProcessRunResult result = RunPrintingPayload(payload, encodingName is null ? null : Encoding.GetEncoding(encodingName));

		// The captured text starts after the mark, so a host that compares or parses it never meets U+FEFF, and the mark decides the decoding:
		// read as Latin-1, the same bytes would give mojibake.
		Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);
		Assert.AreEqual(text, result.StandardOutput?.Trim());
	}

	[TestMethod]
	[Timeout(60_000, CooperativeCancellation = true)]
	public void Run_RedirectedOutputExceedingPipeBuffer_DrainsWhileRunningAndReturnsFullOutput()
	{
		// A child writing more than the operating-system pipe buffer (4-64 KB) deadlocks when the
		// runner waits for exit before reading the redirected streams. The child prints a file, so its
		// speed does not depend on how much CPU a shell loop gets on a busy machine.
		const int lineCount = 20_000;
		const string payload = "0123456789012345678901234567890123456789012345678901234567890123";

		string payloadFile = WritePayloadFile("stdout", payload, lineCount);

		try
		{
			var runner = new ProcessRunner();

			ProcessRunResult result = runner.Run(
				TestRequests.Default with
				{
					FileName = TestCommands.ShellFileName,
					RawArguments = TestCommands.PrintFile(payloadFile),
					RedirectStandardOutput = true,
					Timeout = TimeSpan.FromSeconds(30),
				},

				TestContext.CancellationToken
			);

			Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome, "The run did not exit; the child most likely blocked on a full output pipe.");
			Assert.AreEqual(0, result.ExitCode);
			Assert.IsNotNull(result.StandardOutput);

			Assert.IsGreaterThan(
				100_000,
				result.StandardOutput.Length,
				$"Expected more than 100,000 captured characters but got {result.StandardOutput.Length}."
			);
		}
		finally
		{
			File.Delete(payloadFile);
		}
	}

	[TestMethod]
	[Timeout(30_000, CooperativeCancellation = true)]
	public void Run_DescendantHoldsRedirectedPipe_CompletesWithinDrainGraceAndReportsOutputUnavailable()
	{
		// The shell exits immediately, but the detached child inherits the redirected pipe and keeps it open
		// for several seconds. The run must not wait for the pipe to close; the output is reported as unavailable.
		var runner = new ProcessRunner(
			new ProcessHandleFactory(),
			new ProcessRunnerOptions { OutputDrainGracePeriod = TimeSpan.FromMilliseconds(500) }
		);

		var stopwatch = Stopwatch.StartNew();

		ProcessRunResult result = runner.Run(
			TestRequests.Default with
			{
				FileName = TestCommands.ShellFileName,
				RawArguments = TestCommands.StartAndDetachBackgroundChild(TimeSpan.FromSeconds(5)),
				RedirectStandardOutput = true,
			},

			TestContext.CancellationToken
		);

		stopwatch.Stop();

		Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);
		Assert.AreEqual(0, result.ExitCode);
		Assert.IsNull(result.StandardOutput);
		Assert.IsLessThan(TimeSpan.FromSeconds(4), stopwatch.Elapsed, $"The run outlived the drain grace period: {stopwatch.Elapsed}.");
	}

	// The child copies the payload to standard output byte for byte, so the decoding under test is the runner's and not a shell's.
	private ProcessRunResult RunPrintingPayload(byte[] payload, Encoding? standardOutputEncoding)
	{
		string payloadFile = Path.Combine(Path.GetTempPath(), "NickelonyProcessesPayload_" + Guid.NewGuid().ToString("N") + ".bin");
		File.WriteAllBytes(payloadFile, payload);

		try
		{
			return new ProcessRunner().Run(
				TestRequests.Default with
				{
					FileName = TestCommands.ShellFileName,
					RawArguments = TestCommands.PrintFile(payloadFile),
					RedirectStandardOutput = true,
					StandardOutputEncoding = standardOutputEncoding,
					Timeout = TimeSpan.FromSeconds(30),
				},

				TestContext.CancellationToken
			);
		}
		finally
		{
			File.Delete(payloadFile);
		}
	}

	[TestMethod]
	[Timeout(30_000, CooperativeCancellation = true)]
	public void Run_StrictEncodingRejectsCapturedBytes_ReportsOutputUnavailable()
	{
		// The child copies a raw byte that a strict UTF-8 decoder rejects, so the completed run must report the
		// capture as unavailable instead of failing with the decoder exception.
		string payloadFile = Path.Combine(Path.GetTempPath(), "NickelonyProcessesStrictEncoding_" + Guid.NewGuid().ToString("N") + ".bin");
		File.WriteAllBytes(payloadFile, [0x41, 0xFF, 0x42]);

		try
		{
			var runner = new ProcessRunner();

			ProcessRunResult result = runner.Run(
				TestRequests.Default with
				{
					FileName = TestCommands.ShellFileName,
					RawArguments = TestCommands.PrintFile(payloadFile),
					RedirectStandardOutput = true,
					StandardOutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true),
					Timeout = TimeSpan.FromSeconds(30),
				},

				TestContext.CancellationToken
			);

			Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);
			Assert.AreEqual(0, result.ExitCode);
			Assert.IsNull(result.StandardOutput);
		}
		finally
		{
			File.Delete(payloadFile);
		}
	}

	[TestMethod]
	[Timeout(30_000, CooperativeCancellation = true)]
	public void Run_SubMillisecondTimeout_RealProcess_TerminatesInsteadOfWaiting()
	{
		// A timeout shorter than one millisecond never waits: the runner probes once and terminates the running
		// child instead of waiting for it. The zero-grace path is exercised against a real process so it is not
		// pinned by a fake whose ordering may differ from the operating system's wait.
		var runner = new ProcessRunner();

		ProcessRunResult result = runner.Run(
			TestRequests.Default with
			{
				FileName = TestCommands.ShellFileName,
				RawArguments = TestCommands.Sleep(TimeSpan.FromSeconds(30)),
				Timeout = TimeSpan.FromTicks(10),
			},

			TestContext.CancellationToken
		);

		Assert.AreEqual(ProcessRunOutcome.TimedOut, result.Outcome);
		Assert.AreNotEqual(0, RequireObservedExitCode(result), "A forcibly terminated process must report a failure exit code.");
	}

	[TestMethod]
	[Timeout(30_000, CooperativeCancellation = true)]
	public void Run_RealProcessFloodingBothStreams_DrainsBothWithoutDeadlock()
	{
		// Both redirected streams carry more than the operating-system pipe buffer. A runner that drained the
		// streams one after another would deadlock here: the child blocks writing the second stream while the
		// first capture waits for a pipe the child never closes, so the run never exits.
		const string payload = "0123456789012345678901234567890123456789012345678901234567890123";
		const int lineCount = 6_000;

		string standardOutputFile = WritePayloadFile("stdout", payload, lineCount);
		string standardErrorFile = WritePayloadFile("stderr", payload, lineCount);

		try
		{
			var runner = new ProcessRunner();

			ProcessRunResult result = runner.Run(
				TestRequests.Default with
				{
					FileName = TestCommands.ShellFileName,
					RawArguments = TestCommands.PrintFilesToBothStreams(standardOutputFile, standardErrorFile),
					RedirectStandardOutput = true,
					RedirectStandardError = true,
					Timeout = TimeSpan.FromSeconds(30),
				},

				TestContext.CancellationToken
			);

			Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome, "The run did not exit; the child most likely blocked on a full output pipe.");
			Assert.AreEqual(0, result.ExitCode);
			Assert.IsNotNull(result.StandardOutput);
			Assert.IsNotNull(result.StandardError);

			Assert.IsGreaterThan(
				100_000,
				result.StandardOutput.Length,
				$"Expected a flooded standard output but got {result.StandardOutput.Length} characters."
			);

			Assert.IsGreaterThan(
				100_000,
				result.StandardError.Length,
				$"Expected a flooded standard error but got {result.StandardError.Length} characters."
			);
		}
		finally
		{
			File.Delete(standardOutputFile);
			File.Delete(standardErrorFile);
		}
	}

	[TestMethod]
	[Timeout(60_000, CooperativeCancellation = true)]
	public async Task KillEntireProcessTree_RealGrandchild_IsTerminatedWithTheTree()
	{
		// The launched shell starts a background descendant that records its start, sleeps for the work delay,
		// and would then record its completion; the shell stays alive itself. Terminating the whole tree must
		// kill both, so the descendant can never record its completion.
		string startedMarkerPath = CreateMarkerPath("started");
		string finishedMarkerPath = CreateMarkerPath("finished");

		var runner = new ProcessRunner();

		IProcessHandle handle = runner.Start(
			TestRequests.Default with
			{
				FileName = TestCommands.ShellFileName,
				RawArguments = TestCommands.StartAndHoldBackgroundGrandchild(s_descendantWorkDelay, startedMarkerPath, finishedMarkerPath),
			}
		);

		try
		{
			await TestPolling.UntilAsync(
				() => File.Exists(startedMarkerPath),
				s_descendantStartDeadline,
				"The descendant process did not start within the deadline."
			);

			handle.KillEntireProcessTree();

			// The work delay is the absence window's lower bound: a descendant that survived the tree
			// termination records its completion within the window, so an absence proves it was reaped.
			bool survived = await TestPolling.ForConditionAsync(
				() => File.Exists(finishedMarkerPath),
				s_descendantWorkDelay + s_descendantAbsenceMargin
			);

			Assert.IsFalse(survived, "The descendant survived the process-tree termination.");
		}
		finally
		{
			TerminateQuietly(handle);
			handle.Dispose();

			DeleteMarkerQuietly(startedMarkerPath);
			DeleteMarkerQuietly(finishedMarkerPath);
		}
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[Timeout(60_000, CooperativeCancellation = true)]
	public async Task RunAsync_WithKillDescendantsWithRun_EndsADescendantThatOutlivesItsParent()
	{
		string startedMarkerPath = CreateMarkerPath("detached_started");
		string finishedMarkerPath = CreateMarkerPath("detached_finished");

		try
		{
			var runner = new ProcessRunner(new ProcessRunnerOptions { KillDescendantsWithRun = true });

			ProcessRunResult result = await runner.RunAsync(
				TestRequests.Default with
				{
					FileName = TestCommands.ShellFileName,

					RawArguments = TestCommands.StartDetachedGrandchildAndExitOnceItHasStarted(
						s_descendantWorkDelay,
						startedMarkerPath,
						finishedMarkerPath
					),
				},

				TestContext.CancellationToken
			);

			Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);

			// The parent exits only once the descendant recorded its start, so an absence of the completion cannot come from a descendant that never ran.
			await TestPolling.UntilAsync(
				() => File.Exists(startedMarkerPath),
				s_descendantStartDeadline,
				"The descendant did not start, so the absence of its completion proves nothing."
			);

			bool survived = await TestPolling.ForConditionAsync(
				() => File.Exists(finishedMarkerPath),
				s_descendantWorkDelay + s_descendantStartDeadline
			);

			Assert.IsFalse(survived, "The descendant outlived the run.");
		}
		finally
		{
			DeleteMarkerQuietly(startedMarkerPath);
			DeleteMarkerQuietly(finishedMarkerPath);
		}
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[Timeout(60_000, CooperativeCancellation = true)]
	public async Task RunAsync_WithoutKillDescendantsWithRun_LeavesADescendantThatOutlivesItsParentRunning()
	{
		string startedMarkerPath = CreateMarkerPath("kept_started");
		string finishedMarkerPath = CreateMarkerPath("kept_finished");

		try
		{
			ProcessRunResult result = await new ProcessRunner().RunAsync(
				TestRequests.Default with
				{
					FileName = TestCommands.ShellFileName,
					RawArguments = TestCommands.StartDetachedGrandchildAndExit(s_descendantWorkDelay, startedMarkerPath, finishedMarkerPath),
				},

				TestContext.CancellationToken
			);

			Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);

			await TestPolling.UntilAsync(
				() => File.Exists(finishedMarkerPath),
				s_descendantWorkDelay + s_descendantStartDeadline,
				"The unbound descendant did not complete, so the test cannot tell it from a reaped one."
			);
		}
		finally
		{
			DeleteMarkerQuietly(startedMarkerPath);
			DeleteMarkerQuietly(finishedMarkerPath);
		}
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[Timeout(60_000, CooperativeCancellation = true)]
	public async Task RunAsync_WithKillDescendantsWithRun_CapturesOutputThatADetachedDescendantHeldOpen()
	{
		var runner = new ProcessRunner(new ProcessRunnerOptions { KillDescendantsWithRun = true });

		ProcessRunResult result = await runner.RunAsync(
			TestRequests.Default with
			{
				FileName = TestCommands.ShellFileName,
				RawArguments = TestCommands.StartAndDetachBackgroundChildAfterBinding(TimeSpan.FromSeconds(30)),
				RedirectStandardOutput = true,
			},

			TestContext.CancellationToken
		);

		Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);
		Assert.IsNotNull(result.StandardOutput, "Ending the descendant must close the pipe it held, so the capture completes.");
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	[Timeout(30_000, CooperativeCancellation = true)]
	public async Task RunAsync_WithKillDescendantsWithRun_OnOtherPlatforms_RunsAsWithoutIt()
	{
		var runner = new ProcessRunner(new ProcessRunnerOptions { KillDescendantsWithRun = true });

		ProcessRunResult result = await runner.RunAsync(
			TestRequests.Default with
			{
				FileName = TestCommands.ShellFileName,
				RawArguments = TestCommands.Echo("no job object"),
				RedirectStandardOutput = true,
			},

			TestContext.CancellationToken
		);

		Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);
		Assert.AreEqual("no job object", result.StandardOutput?.Trim());
	}

	/// <summary>Creates an absolute path that names nothing.</summary>
	/// <returns>A path under the temporary folder that does not exist.</returns>
	private static string MissingPath() => Path.Combine(Path.GetTempPath(), "NickelonyProcessesMissing_" + Guid.NewGuid().ToString("N"));

	/// <summary>Requires an observed exit code and returns it.</summary>
	/// <param name="result">The run result.</param>
	/// <returns>The observed exit code.</returns>
	/// <exception cref="AssertFailedException">The run did not observe an exit code.</exception>
	private static int RequireObservedExitCode(ProcessRunResult result) =>
		result.ExitCode ?? throw new AssertFailedException("The run must report the observed exit code of the terminated child.");

	/// <summary>Creates a temporary marker path with the given role in its name.</summary>
	/// <param name="role">The role used in the file name.</param>
	/// <returns>The marker file path.</returns>
	private static string CreateMarkerPath(string role) => Path.Combine(Path.GetTempPath(), $"NickelonyProcessesTree_{role}_{Guid.NewGuid():N}.txt");

	/// <summary>Terminates the handle's process tree as best-effort cleanup.</summary>
	/// <param name="handle">The handle to terminate.</param>
	private static void TerminateQuietly(IProcessHandle handle)
	{
		try
		{
			handle.KillEntireProcessTree();
		}
		catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or NotSupportedException or AggregateException)
		{
			// The cleanup is best-effort; the descendant assertion has already run.
		}
	}

	/// <summary>Deletes a temporary marker file as best-effort cleanup.</summary>
	/// <param name="markerPath">The marker file to delete.</param>
	private static void DeleteMarkerQuietly(string markerPath)
	{
		try
		{
			File.Delete(markerPath);
		}
		catch (IOException)
		{
			// A transient file lock must not replace the assertion the test already made.
		}
	}

	/// <summary>Writes a payload file of the given line count and returns its path.</summary>
	/// <param name="name">The role used in the file name.</param>
	/// <param name="line">The repeated line.</param>
	/// <param name="lineCount">The number of repetitions.</param>
	/// <returns>The payload file path.</returns>
	private static string WritePayloadFile(string name, string line, int lineCount)
	{
		string filePath = Path.Combine(Path.GetTempPath(), $"NickelonyProcessesPayload_{name}_{Guid.NewGuid():N}.txt");

		var builder = new StringBuilder(lineCount * (line.Length + Environment.NewLine.Length));

		for (int index = 0; index < lineCount; index++)
			builder.AppendLine(line);

		File.WriteAllText(filePath, builder.ToString());
		return filePath;
	}

	public required TestContext TestContext { get; set; }
}
