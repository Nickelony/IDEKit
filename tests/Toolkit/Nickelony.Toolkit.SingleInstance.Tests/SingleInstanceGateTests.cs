using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Nickelony.Toolkit.UserPipes;

namespace Nickelony.Toolkit.SingleInstance.Tests;

/// <summary>
/// Covers the gate: the first instance owns the name, a later one hands its arguments over, and the name is free
/// again after a dispose.
/// </summary>
[TestClass]
public sealed class SingleInstanceGateTests
{
	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private static string UniqueName() => $"t{Guid.NewGuid():N}"[..20];

	private async Task<int> ReadOrZeroAsync(Stream stream)
	{
		try
		{
			return await stream.ReadAsync(new byte[1], Token);
		}
		catch (IOException)
		{
			return 0;
		}
	}

	[TestMethod]
	public async Task ASecondInstance_IsNotTheOwner_AndTheOwnerReceivesItsArguments()
	{
		string name = UniqueName();
		ConcurrentQueue<IReadOnlyList<string>> received = [];

		Assert.IsTrue(SingleInstanceGate.TryAcquire(name, out SingleInstanceGate? owner, received.Enqueue));
		using SingleInstanceGate gate = owner;

		Assert.IsFalse(SingleInstanceGate.TryAcquire(name, out SingleInstanceGate? second));
		Assert.IsNull(second);

		SingleInstanceSendOutcome outcome = await SingleInstanceGate.SendAsync(name, ["--open", "level one.map", "ünïcode"], Token);

		Assert.AreEqual(SingleInstanceSendOutcome.Delivered, outcome);
		await TestPolling.UntilAsync(() => !received.IsEmpty, TestPolling.DefaultTimeout);

		IReadOnlyList<string> arguments = Assert.ContainsSingle(received);

		Assert.AreSequenceEqual(["--open", "level one.map", "ünïcode"], arguments);
	}

	[TestMethod]
	public async Task EachHandOver_ReachesTheOwnerInOrder_AndNoArgumentsIsAMessageToo()
	{
		string name = UniqueName();
		ConcurrentQueue<string> received = [];

		Assert.IsTrue(SingleInstanceGate.TryAcquire(name, out SingleInstanceGate? owner, arguments => received.Enqueue(string.Join('|', arguments))));
		using SingleInstanceGate gate = owner;

		await SingleInstanceGate.SendAsync(name, ["a"], Token);
		await SingleInstanceGate.SendAsync(name, [], Token);
		await SingleInstanceGate.SendAsync(name, ["b", "c"], Token);

		await TestPolling.UntilAsync(() => received.Count == 3, TestPolling.DefaultTimeout);

		Assert.AreSequenceEqual(["a", "", "b|c"], [.. received]);
	}

	[TestMethod]
	public async Task TheHandlerRunsThroughTheDispatcherWhenThereIsOne()
	{
		string name = UniqueName();
		var dispatcher = new RecordingUiDispatcher();
		int handled = 0;

		Assert.IsTrue(SingleInstanceGate.TryAcquire(appName: name, gate: out SingleInstanceGate? owner, handleArguments: _ => handled++, dispatcher));
		using SingleInstanceGate gate = owner;

		await SingleInstanceGate.SendAsync(name, ["x"], Token);

		Assert.AreEqual(1, dispatcher.PostCount);
		Assert.AreEqual(1, handled);
	}

	[TestMethod]
	public async Task ASlowHandler_DoesNotTurnADeliveredHandOverIntoUnavailable_AndTheHandlersKeepTheirOrder()
	{
		string name = UniqueName();

		using var entered = new ManualResetEventSlim();
		using var release = new ManualResetEventSlim();

		ConcurrentQueue<string> handled = [];

		Assert.IsTrue(
			SingleInstanceGate.TryAcquire(
				name,
				out SingleInstanceGate? owner,

				arguments =>
				{
					entered.Set();
					release.Wait(TimeSpan.FromSeconds(30));
					handled.Enqueue(arguments[0]);
				}
			)
		);

		using SingleInstanceGate gate = owner;

		try
		{
			SingleInstanceSendOutcome first = await SingleInstanceGate.SendAsync(name, ["first"], Token);
			SingleInstanceSendOutcome second = await SingleInstanceGate.SendAsync(name, ["second"], Token);

			Assert.AreEqual(SingleInstanceSendOutcome.Delivered, first, "The acknowledgment does not wait for the handler.");
			Assert.AreEqual(SingleInstanceSendOutcome.Delivered, second);
			Assert.IsTrue(entered.Wait(TimeSpan.FromSeconds(5), Token));
			Assert.IsEmpty(handled, "The handler of the first message still runs, so the second one waits for it.");
		}
		finally
		{
			release.Set();
		}

		await TestPolling.UntilAsync(() => handled.Count == 2, TestPolling.DefaultTimeout, "Both handlers ran.");

		Assert.AreSequenceEqual(["first", "second"], [.. handled]);
	}

	[TestMethod]
	public async Task AClientThatReadsTheAcknowledgmentAndStaysConnected_DoesNotKeepTheOwnerFromTheNextHandOver()
	{
		string name = UniqueName();
		int handled = 0;

		Assert.IsTrue(SingleInstanceGate.TryAcquire(name, out SingleInstanceGate? owner, _ => Interlocked.Increment(ref handled)));
		using SingleInstanceGate gate = owner;

		await using NamedPipeClientStream lingering = UserPipeOperations.CreateClient(UserPipeOperations.PipeName("nsi", name));

		await lingering.ConnectAsync(5000, Token);
		await SingleInstanceMessageCodec.WriteAsync(lingering, ["linger"], Token);

		Assert.AreEqual(1, await lingering.ReadAsync(new byte[1], Token));

		SingleInstanceSendOutcome outcome = await SingleInstanceGate.SendAsync(name, ["next"], Token);

		Assert.AreEqual(SingleInstanceSendOutcome.Delivered, outcome);
		await TestPolling.UntilAsync(() => Volatile.Read(ref handled) == 2, TestPolling.DefaultTimeout);
	}

	[TestMethod]
	public async Task AHandlerThatThrows_IsReportedAndTheOwnerKeepsReceiving()
	{
		string name = UniqueName();
		ConcurrentQueue<Exception> faults = [];
		int calls = 0;

		Assert.IsTrue(
			SingleInstanceGate.TryAcquire(
				appName: name,
				gate: out SingleInstanceGate? owner,

				handleArguments: _ =>
				{
					if (calls++ == 0)
						throw new InvalidOperationException("A bad handler.");
				},

				reportFault: faults.Enqueue
			)
		);

		using SingleInstanceGate gate = owner;

		Assert.AreEqual(SingleInstanceSendOutcome.Delivered, await SingleInstanceGate.SendAsync(name, ["one"], Token));
		Assert.AreEqual(SingleInstanceSendOutcome.Delivered, await SingleInstanceGate.SendAsync(name, ["two"], Token));

		await TestPolling.UntilAsync(() => Volatile.Read(ref calls) == 2 && faults.Count == 1, TestPolling.DefaultTimeout);

		Assert.AreEqual(2, calls);
		Assert.HasCount(1, faults);
	}

	[TestMethod]
	public async Task AfterTheOwnerIsDisposed_AHandOverFindsNoOwner_AndTheNextStartBecomesTheOwner()
	{
		string name = UniqueName();

		Assert.IsTrue(SingleInstanceGate.TryAcquire(name, out SingleInstanceGate? first));

		first.Dispose();
		first.Dispose();

		Assert.AreEqual(SingleInstanceSendOutcome.Unavailable, await SingleInstanceGate.SendAsync(name, ["x"], Token));

		Assert.IsTrue(SingleInstanceGate.TryAcquire(name, out SingleInstanceGate? next));
		next.Dispose();
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public async Task APipeThatNoAccountOfThisUserMayOpen_IsReportedAsHeldByAnotherOwner_AndIsNotAnOwnerOfTheName()
	{
		string name = UniqueName();

		using NamedPipeServerStream squatter = CreatePipeClosedToTheCurrentUser(SingleInstanceGate.PipeNameOf(name));

		Assert.IsFalse(SingleInstanceGate.TryAcquire(name, out SingleInstanceGate? gate));
		Assert.IsNull(gate);

		Assert.AreEqual(SingleInstanceSendOutcome.HeldByAnotherOwner, await SingleInstanceGate.SendAsync(name, ["x"], Token));
	}

	[TestMethod]
	[Timeout(30_000, CooperativeCancellation = true)]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public async Task ASquatterOfLowIntegrityOnThePipeName_IsReportedAsHeldByAnotherOwner_AndNeverSeesTheArguments()
	{
		string name = UniqueName();

		// No instance runs, and a process of low integrity of the same user serves the name, so the owner check of the client passes.
		await using NamedPipeServerStream squatter = FakeLowIntegrityServer.Serve(SingleInstanceGate.PipeNameOf(name));

		Task<int> written = FakeLowIntegrityServer.CountWhatTheClientWritesAsync(squatter, Token);

		SingleInstanceSendOutcome outcome = await SingleInstanceGate.SendAsync(name, ["a-level-of-the-user.prj2"], Token);

		// The hand-over hung up before it wrote the arguments, so the squatter reads the end of the stream.
		Assert.AreEqual(0, await written, "The squatter read bytes of the arguments.");
		Assert.AreEqual(SingleInstanceSendOutcome.HeldByAnotherOwner, outcome);
	}

	[TestMethod]
	[Timeout(120_000, CooperativeCancellation = true)]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public async Task AServerThatHangsUpAtOnce_EndsTheHandOverAsFailed_InsteadOfFaulting_EverySingleTime()
	{
		// The label of the pipe cannot be read once the server hung up, or the pipe is gone while the hand-over still connects, and which of
		// the two happens is a matter of timing, so the hand-over runs several times. Both end as a failure: the server of this user is no
		// pipe of another owner.
		for (int round = 0; round < 400; round++)
		{
			string name = UniqueName();

			await using NamedPipeServerStream server = UserPipeOperations.CreateServer(SingleInstanceGate.PipeNameOf(name), isFirstInstance: true);

			Task hangingUp = Task.Run(
				async () =>
				{
					await server.WaitForConnectionAsync(Token);
					server.Disconnect();
				},

				Token
			);

			SingleInstanceSendOutcome outcome = await SingleInstanceGate.SendAsync(name, ["x"], Token);

			await hangingUp;

			Assert.AreEqual(SingleInstanceSendOutcome.Failed, outcome, $"Round {round}.");
		}
	}

	[SupportedOSPlatform("windows")]
	private static NamedPipeServerStream CreatePipeClosedToTheCurrentUser(string pipeName)
	{
		var security = new PipeSecurity();

		using (var identity = WindowsIdentity.GetCurrent())
			security.AddAccessRule(new PipeAccessRule(identity.User!, PipeAccessRights.FullControl, AccessControlType.Deny));

		security.AddAccessRule(
			new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow)
		);

		return NamedPipeServerStreamAcl.Create(
			pipeName,
			direction: PipeDirection.InOut,
			maxNumberOfServerInstances: 1,
			transmissionMode: PipeTransmissionMode.Byte,
			options: PipeOptions.Asynchronous,
			inBufferSize: 0,
			outBufferSize: 0,
			pipeSecurity: security
		);
	}

	[TestMethod]
	public void TwoNames_AreTwoOwners()
	{
		Assert.IsTrue(SingleInstanceGate.TryAcquire(UniqueName(), out SingleInstanceGate? one));
		Assert.IsTrue(SingleInstanceGate.TryAcquire(UniqueName(), out SingleInstanceGate? other));

		one.Dispose();
		other.Dispose();
	}

	[TestMethod]
	public async Task SendAsync_WithACanceledToken_ReportsCanceled()
	{
		string name = UniqueName();
		Assert.IsTrue(SingleInstanceGate.TryAcquire(name, out SingleInstanceGate? owner));

		using SingleInstanceGate gate = owner;
		using var canceled = new CancellationTokenSource();

		await canceled.CancelAsync();

		Assert.AreEqual(SingleInstanceSendOutcome.Canceled, await SingleInstanceGate.SendAsync(name, ["x"], canceled.Token));
	}

	[TestMethod]
	public async Task SendAsync_WithBadArguments_Throws()
	{
		string name = UniqueName();

		await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
			SingleInstanceGate.SendAsync(name, [.. Enumerable.Repeat("a", SingleInstanceGate.MaxArguments + 1)], Token)
		);

		await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
			SingleInstanceGate.SendAsync(name, [new string('a', SingleInstanceGate.MaxArgumentBytes + 1)], Token)
		);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => SingleInstanceGate.SendAsync(name, null!, Token));
		await Assert.ThrowsExactlyAsync<ArgumentException>(() => SingleInstanceGate.SendAsync("a b", ["x"], Token));
	}

	[TestMethod]
	public async Task TheOwner_RefusesAMessageThatBreaksTheMarker_AndKeepsListening()
	{
		string name = UniqueName();
		int handled = 0;

		Assert.IsTrue(SingleInstanceGate.TryAcquire(name, out SingleInstanceGate? owner, _ => handled++));
		using SingleInstanceGate gate = owner;

		await using (NamedPipeClientStream raw = UserPipeOperations.CreateClient(UserPipeOperations.PipeName("nsi", name)))
		{
			await raw.ConnectAsync(5000, Token);

			// The owner closes the connection without an acknowledgment as soon as it reads the marker, so the client sees the end of the stream
			// or a broken pipe, at the write or at the read.
			int read = 0;

			try
			{
				await raw.WriteAsync(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, Token);
				await raw.FlushAsync(Token);

				read = await ReadOrZeroAsync(raw);
			}
			catch (IOException)
			{
				read = 0;
			}

			Assert.AreEqual(0, read);
		}

		Assert.AreEqual(SingleInstanceSendOutcome.Delivered, await SingleInstanceGate.SendAsync(name, ["after"], Token));
		await TestPolling.UntilAsync(() => Volatile.Read(ref handled) == 1, TestPolling.DefaultTimeout);
	}

	[TestMethod]
	public void TryAcquire_WithABadName_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() => SingleInstanceGate.TryAcquire("a b", out _));
		Assert.ThrowsExactly<ArgumentException>(() => SingleInstanceGate.TryAcquire("", out _));
	}
}
