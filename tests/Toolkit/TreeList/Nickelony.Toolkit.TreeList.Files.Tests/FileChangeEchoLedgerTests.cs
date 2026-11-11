namespace Nickelony.Toolkit.TreeList.Files.Tests;

[TestClass]
public sealed class FileChangeEchoLedgerTests
{
	private readonly FakeTimeProvider _clock = new();

	[TestMethod]
	public void TryConsume_IsTrueUntilTheWindowEnds()
	{
		FileChangeEchoLedger ledger = new(_clock, TimeSpan.FromSeconds(1), StringComparer.OrdinalIgnoreCase);
		ledger.Expect(created: ["C:\\a.txt"], deleted: []);
		_clock.Advance(TimeSpan.FromMilliseconds(900));

		Assert.IsTrue(ledger.TryConsume("c:\\A.TXT", FileChangeKind.Created));

		ledger.Expect(created: ["C:\\b.txt"], deleted: []);
		_clock.Advance(TimeSpan.FromMilliseconds(1100));

		Assert.IsFalse(ledger.TryConsume("C:\\b.txt", FileChangeKind.Created));
	}

	[TestMethod]
	public void TryConsume_IsFalseForAPathNobodyExpected()
	{
		FileChangeEchoLedger ledger = new(_clock, TimeSpan.FromSeconds(1), StringComparer.Ordinal);
		Assert.IsFalse(ledger.TryConsume("C:\\other.txt", FileChangeKind.Created));
	}

	[TestMethod]
	public void TryConsume_AnswersEachExpectationOnce()
	{
		FileChangeEchoLedger ledger = new(_clock, TimeSpan.FromSeconds(1), StringComparer.Ordinal);
		ledger.Expect(created: ["p"], deleted: []);

		Assert.IsTrue(ledger.TryConsume("p", FileChangeKind.Created));
		Assert.IsFalse(ledger.TryConsume("p", FileChangeKind.Created));
	}

	[TestMethod]
	public void TryConsume_KeepsTheKindsApart()
	{
		FileChangeEchoLedger ledger = new(_clock, TimeSpan.FromSeconds(1), StringComparer.Ordinal);
		ledger.Expect(created: ["made"], deleted: ["gone"]);

		Assert.IsFalse(ledger.TryConsume("made", FileChangeKind.Deleted));
		Assert.IsFalse(ledger.TryConsume("gone", FileChangeKind.Created));
		Assert.IsTrue(ledger.TryConsume("made", FileChangeKind.Created));
		Assert.IsTrue(ledger.TryConsume("gone", FileChangeKind.Deleted));
	}

	[TestMethod]
	public void Expect_AgainExtendsTheWindowOfAPath()
	{
		FileChangeEchoLedger ledger = new(_clock, TimeSpan.FromSeconds(1), StringComparer.Ordinal);
		ledger.Expect(created: ["p"], deleted: []);
		_clock.Advance(TimeSpan.FromMilliseconds(800));

		ledger.Expect(created: ["p"], deleted: []);
		_clock.Advance(TimeSpan.FromMilliseconds(800));

		Assert.IsTrue(ledger.TryConsume("p", FileChangeKind.Created));
	}
}
