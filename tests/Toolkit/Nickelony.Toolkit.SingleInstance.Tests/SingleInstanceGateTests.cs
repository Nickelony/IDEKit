using System.IO.Pipes;
using Nickelony.Toolkit.UserPipes;

namespace Nickelony.Toolkit.SingleInstance.Tests;

/// <summary>
/// Covers the gate: the first instance owns the name, a later one hands its arguments over, and the name is free again after a dispose.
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
		List<IReadOnlyList<string>> received = [];

		Assert.IsTrue(SingleInstanceGate.TryAcquire(name, out SingleInstanceGate? owner, received.Add));
		using SingleInstanceGate gate = owner;

		Assert.IsFalse(SingleInstanceGate.TryAcquire(name, out SingleInstanceGate? second));
		Assert.IsNull(second);

		SingleInstanceSendOutcome outcome = await SingleInstanceGate.SendAsync(name, ["--open", "level one.map", "ünïcode"], Token);

		Assert.AreEqual(SingleInstanceSendOutcome.Delivered, outcome);
		Assert.HasCount(1, received);
		Assert.AreSequenceEqual(["--open", "level one.map", "ünïcode"], received[0]);
	}

	[TestMethod]
	public async Task EachHandOver_ReachesTheOwnerInOrder_AndNoArgumentsIsAMessageToo()
	{
		string name = UniqueName();
		List<string> received = [];

		Assert.IsTrue(SingleInstanceGate.TryAcquire(name, out SingleInstanceGate? owner, arguments => received.Add(string.Join('|', arguments))));
		using SingleInstanceGate gate = owner;

		await SingleInstanceGate.SendAsync(name, ["a"], Token);
		await SingleInstanceGate.SendAsync(name, [], Token);
		await SingleInstanceGate.SendAsync(name, ["b", "c"], Token);

		Assert.AreSequenceEqual(["a", "", "b|c"], received);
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
	public async Task AHandlerThatThrows_IsReportedAndTheOwnerKeepsReceiving()
	{
		string name = UniqueName();
		List<Exception> faults = [];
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

				reportFault: faults.Add
			)
		);

		using SingleInstanceGate gate = owner;

		Assert.AreEqual(SingleInstanceSendOutcome.Delivered, await SingleInstanceGate.SendAsync(name, ["one"], Token));
		Assert.AreEqual(SingleInstanceSendOutcome.Delivered, await SingleInstanceGate.SendAsync(name, ["two"], Token));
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

		await Assert.ThrowsExactlyAsync<ArgumentException>(
			() => SingleInstanceGate.SendAsync(name, [.. Enumerable.Repeat("a", SingleInstanceGate.MaxArgumentCount + 1)], Token)
		);

		await Assert.ThrowsExactlyAsync<ArgumentException>(
			() => SingleInstanceGate.SendAsync(name, [new string('a', SingleInstanceGate.MaxArgumentBytes + 1)], Token)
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

		await using (NamedPipeClientStream raw = UserPipe.CreateClient(UserPipe.PipeName("nsi", name)))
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
		Assert.AreEqual(1, handled);
	}

	[TestMethod]
	public void TryAcquire_WithABadName_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() => SingleInstanceGate.TryAcquire("a b", out _));
		Assert.ThrowsExactly<ArgumentException>(() => SingleInstanceGate.TryAcquire("", out _));
	}
}
