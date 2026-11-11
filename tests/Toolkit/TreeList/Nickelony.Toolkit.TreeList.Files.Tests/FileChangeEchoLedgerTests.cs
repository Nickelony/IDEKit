namespace Nickelony.Toolkit.TreeList.Files.Tests;

[TestClass]
public sealed class FileChangeEchoLedgerTests
{
	private readonly FakeTimeProvider _clock = new();

	[TestMethod]
	public void IsExpected_IsTrueUntilTheWindowEnds()
	{
		FileChangeEchoLedger ledger = new(_clock, TimeSpan.FromSeconds(1), StringComparer.OrdinalIgnoreCase);
		ledger.Expect(["C:\\a.txt"]);

		Assert.IsTrue(ledger.IsExpected("c:\\A.TXT"));
		_clock.Advance(TimeSpan.FromMilliseconds(900));
		Assert.IsTrue(ledger.IsExpected("C:\\a.txt"));
		_clock.Advance(TimeSpan.FromMilliseconds(200));
		Assert.IsFalse(ledger.IsExpected("C:\\a.txt"));
	}

	[TestMethod]
	public void IsExpected_IsFalseForAPathNobodyExpected()
	{
		FileChangeEchoLedger ledger = new(_clock, TimeSpan.FromSeconds(1), StringComparer.Ordinal);
		Assert.IsFalse(ledger.IsExpected("C:\\other.txt"));
	}

	[TestMethod]
	public void Expect_AgainExtendsTheWindowOfAPath()
	{
		FileChangeEchoLedger ledger = new(_clock, TimeSpan.FromSeconds(1), StringComparer.Ordinal);
		ledger.Expect(["p"]);
		_clock.Advance(TimeSpan.FromMilliseconds(800));

		ledger.Expect(["p"]);
		_clock.Advance(TimeSpan.FromMilliseconds(800));

		Assert.IsTrue(ledger.IsExpected("p"));
	}
}
