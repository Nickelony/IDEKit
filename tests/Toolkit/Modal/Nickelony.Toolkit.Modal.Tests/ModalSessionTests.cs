namespace Nickelony.Toolkit.Modal.Tests;

[TestClass]
public sealed class ModalSessionTests
{
	[TestMethod]
	public void ANewSession_HasNotEnded_AndItsCompletionIsPending()
	{
		var session = new ModalSession<int>(dismissedResult: -1);

		Assert.IsFalse(session.IsEnded);
		Assert.AreEqual(ModalOutcome.Unknown, session.Outcome);
		Assert.IsFalse(session.Completion.IsCompleted);
	}

	[TestMethod]
	public async Task TryComplete_EndsTheSessionWithTheAnswerOfTheContent()
	{
		var session = new ModalSession<int>(dismissedResult: -1);

		Assert.IsTrue(session.TryComplete(7));

		Assert.IsTrue(session.IsEnded);
		Assert.AreEqual(ModalOutcome.Completed, session.Outcome);
		Assert.AreEqual(7, await session.Completion);
	}

	[TestMethod]
	public async Task TryDismiss_EndsTheSessionWithTheDismissedResult()
	{
		var session = new ModalSession<int>(dismissedResult: -1);

		Assert.IsTrue(session.TryDismiss());

		Assert.AreEqual(ModalOutcome.Dismissed, session.Outcome);
		Assert.AreEqual(-1, await session.Completion);
	}

	[TestMethod]
	public async Task TheFirstCallWins_AndEveryLaterCallReportsThatTheSessionHadEnded()
	{
		var session = new ModalSession<string?>(dismissedResult: null);

		Assert.IsTrue(session.TryComplete("first"));
		Assert.IsFalse(session.TryComplete("second"));
		Assert.IsFalse(session.TryDismiss());

		Assert.AreEqual(ModalOutcome.Completed, session.Outcome);
		Assert.AreEqual("first", await session.Completion);
	}

	[TestMethod]
	public void AHandlerThatThrows_KeepsNoOtherHandlerFromRunning_AndItsFaultReachesTheCaller()
	{
		var session = new ModalSession<int>(dismissedResult: -1);
		int ran = 0;

		session.Ended += (_, _) => throw new InvalidOperationException("first");
		session.Ended += (_, _) => ran++;
		session.Ended += (_, _) => throw new ArgumentException("third");

		AggregateException fault = Assert.ThrowsExactly<AggregateException>(() => session.TryComplete(4));

		Assert.HasCount(2, fault.InnerExceptions);
		Assert.AreEqual(1, ran);
		Assert.AreEqual(ModalOutcome.Completed, session.Outcome);
		Assert.AreEqual(4, session.Completion.Result);
		Assert.IsFalse(session.TryDismiss());
	}

	[TestMethod]
	public void ADismissedSession_RefusesALateAnswer()
	{
		var session = new ModalSession<int>(dismissedResult: -1);

		Assert.IsTrue(session.TryDismiss());
		Assert.IsFalse(session.TryComplete(3));

		Assert.AreEqual(ModalOutcome.Dismissed, session.Outcome);
	}

	[TestMethod]
	public void Ended_IsRaisedOnce_AfterTheCompletionIsSet()
	{
		var session = new ModalSession<int>(dismissedResult: 0);
		var raised = new List<(object? Sender, bool CompletionWasSet, ModalOutcome Outcome)>();

		session.Ended += (sender, _) => raised.Add((sender, session.Completion.IsCompleted, session.Outcome));

		_ = session.TryComplete(1);
		_ = session.TryComplete(2);

		_ = session.TryDismiss();

		Assert.HasCount(1, raised);
		Assert.AreSame(session, raised[0].Sender);
		Assert.IsTrue(raised[0].CompletionWasSet);
		Assert.AreEqual(ModalOutcome.Completed, raised[0].Outcome);
	}

	[TestMethod]
	public async Task Ended_ReachesAHandlerThatCompletesTheSessionAgain_WithoutChangingTheAnswer()
	{
		var session = new ModalSession<int>(dismissedResult: 0);

		session.Ended += (_, _) => session.TryDismiss();

		Assert.IsTrue(session.TryComplete(5));

		Assert.AreEqual(5, await session.Completion);
		Assert.AreEqual(ModalOutcome.Completed, session.Outcome);
	}
}
