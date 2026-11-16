using System.Diagnostics;

namespace Nickelony.Lsp.Client.Tests;

/// <summary>
/// Covers the bounded standard-error buffer a session keeps for failure diagnostics: a noisy server must not be able
/// to grow the buffer without bound, and the summary must stay compact and ordered. It also covers the process-exit
/// probe of a session.
/// </summary>
[TestClass]
public sealed class ConnectionSessionTests
{
	private const int MaxRetainedLines = 5;
	private const int MaxRetainedLineLength = 200;

	private static ConnectionSession CreateSession() => ConnectionSessionTestHelpers.CreateSessionWithoutJsonRpc(generation: 1, process: null);

	[TestMethod]
	public void MarkEnded_CancelsTheEndedTokenOnceAndKeepsItCanceled()
	{
		ConnectionSession session = CreateSession();

		Assert.IsFalse(session.EndedToken.IsCancellationRequested);

		int callbacks = 0;
		using CancellationTokenRegistration registration = session.EndedToken.Register(() => callbacks++);

		session.MarkEnded(static _ => { });
		session.MarkEnded(static _ => { });

		Assert.IsTrue(session.EndedToken.IsCancellationRequested);
		Assert.AreEqual(1, callbacks);
	}

	[TestMethod]
	public void RecordServerOutputFailure_KeepsTheFirstFailure()
	{
		ConnectionSession session = CreateSession();
		var first = new ServerOutputLimitException("first");

		Assert.IsNull(session.ServerOutputFailure);

		session.RecordServerOutputFailure(first);
		session.RecordServerOutputFailure(new ServerOutputLimitException("second"));

		Assert.AreSame(first, session.ServerOutputFailure);
	}

	[TestMethod]
	public void GetRecentStandardErrorSummary_WithoutRecordedLines_ReturnsNull()
	{
		ConnectionSession session = CreateSession();
		Assert.IsNull(session.GetRecentStandardErrorSummary());
	}

	[TestMethod]
	public void RecordStandardErrorLine_IgnoresBlankLines()
	{
		ConnectionSession session = CreateSession();

		session.RecordStandardErrorLine(string.Empty);
		session.RecordStandardErrorLine("   ");
		session.RecordStandardErrorLine("\t");

		Assert.IsNull(session.GetRecentStandardErrorSummary());
	}

	[TestMethod]
	public void RecordStandardErrorLine_TrimsSurroundingWhitespace()
	{
		ConnectionSession session = CreateSession();

		session.RecordStandardErrorLine("  server warning  ");

		Assert.AreEqual("server warning", session.GetRecentStandardErrorSummary());
	}

	[TestMethod]
	public void RecordStandardErrorLine_TruncatesAnOverlongLine()
	{
		ConnectionSession session = CreateSession();
		string line = new('x', MaxRetainedLineLength + 50);

		session.RecordStandardErrorLine(line);

		string? summary = session.GetRecentStandardErrorSummary();

		Assert.IsNotNull(summary);
		Assert.AreEqual(MaxRetainedLineLength + 3, summary.Length, summary);
		Assert.IsTrue(summary.EndsWith("...", StringComparison.Ordinal), summary);
		Assert.AreEqual(line[..MaxRetainedLineLength], summary[..MaxRetainedLineLength]);
	}

	[TestMethod]
	public void RecordStandardErrorLine_WhenTheCutWouldSplitASurrogatePair_DropsTheHighSurrogate()
	{
		ConnectionSession session = CreateSession();
		string line = new string('x', MaxRetainedLineLength - 1) + "\U0001F600" + "tail";

		session.RecordStandardErrorLine(line);

		string? summary = session.GetRecentStandardErrorSummary();

		Assert.IsNotNull(summary);
		Assert.AreEqual(new string('x', MaxRetainedLineLength - 1) + "...", summary);

		for (int i = 0; i < summary.Length; i++)
		{
			if (char.IsHighSurrogate(summary[i]))
				Assert.IsTrue(i + 1 < summary.Length && char.IsLowSurrogate(summary[i + 1]), $"Lone high surrogate at {i}.");
			else
				Assert.IsFalse(char.IsLowSurrogate(summary[i]), $"Lone low surrogate at {i}.");
		}
	}

	[TestMethod]
	public void RecordStandardErrorLine_KeepsOnlyTheMostRecentLines()
	{
		ConnectionSession session = CreateSession();

		for (int i = 1; i <= MaxRetainedLines + 3; i++)
			session.RecordStandardErrorLine($"line-{i}");

		string? summary = session.GetRecentStandardErrorSummary();

		Assert.AreEqual(string.Join(" | ", ["line-4", "line-5", "line-6", "line-7", "line-8"]), summary);
	}

	[TestMethod]
	public void HasProcessExited_ForASessionWithoutAProcess_IsFalse() => Assert.IsFalse(CreateSession().HasProcessExited);

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public async Task HasProcessExited_WhenTheProcessExits_ChangesFromFalseToTrue()
	{
		using Process process = ProcessTestHelpers.StartDisposableProcess();
		ConnectionSession session = ConnectionSessionTestHelpers.CreateSessionWithoutJsonRpc(generation: 1, process);

		Assert.IsFalse(session.HasProcessExited);

		process.Kill(entireProcessTree: true);
		await process.WaitForExitAsync().ConfigureAwait(false);

		Assert.IsTrue(session.HasProcessExited);
	}

	[TestMethod]
	public void ProcessExitCode_ForASessionWithoutAProcess_IsNull() => Assert.IsNull(CreateSession().ProcessExitCode);

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public async Task ProcessExitCode_AfterTheProcessExited_KeepsTheCodeOnceTheProcessIsDisposed()
	{
		Process process = ProcessTestHelpers.StartProcessThatExitsWithCode(5);
		ConnectionSession session = ConnectionSessionTestHelpers.CreateSessionWithoutJsonRpc(generation: 1, process);

		await process.WaitForExitAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(5, session.ProcessExitCode);

		process.Dispose();

		Assert.AreEqual(5, session.ProcessExitCode);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public async Task WaitForProcessExitCodeAsync_ForAProcessThatExitsWithinTheBound_ReturnsItsCode()
	{
		using Process process = ProcessTestHelpers.StartProcessThatExitsWithCode(6);
		ConnectionSession session = ConnectionSessionTestHelpers.CreateSessionWithoutJsonRpc(generation: 1, process);

		Assert.AreEqual(6, await session.WaitForProcessExitCodeAsync(TestPolling.DefaultTimeout).ConfigureAwait(false));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public async Task WaitForProcessExitCodeAsync_ForAProcessThatKeepsRunning_ReturnsNullAfterTheBound()
	{
		using Process process = ProcessTestHelpers.StartDisposableProcess();
		ConnectionSession session = ConnectionSessionTestHelpers.CreateSessionWithoutJsonRpc(generation: 1, process);

		try
		{
			Assert.IsNull(await session.WaitForProcessExitCodeAsync(TimeSpan.FromMilliseconds(50)).ConfigureAwait(false));
		}
		finally
		{
			process.Kill(entireProcessTree: true);
		}
	}

	[TestMethod]
	public async Task WaitForProcessExitCodeAsync_ForASessionWithoutAProcess_ReturnsNullAtOnce() =>
		Assert.IsNull(await CreateSession().WaitForProcessExitCodeAsync(TimeSpan.FromMinutes(1)).ConfigureAwait(false));

	public TestContext TestContext { get; set; } = null!;
}
