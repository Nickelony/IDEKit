namespace Nickelony.Lsp.Client.Tests;

[TestClass]
public sealed class HangReportOptionsTests
{
	[TestMethod]
	public void Default_KeepsSixteenMessagesEachWayAndReportsAfterThirtySeconds()
	{
		Assert.AreEqual(16, HangReportOptions.Default.MaxRecentMessagesPerDirection);
		Assert.AreEqual(TimeSpan.FromSeconds(30), HangReportOptions.Default.RequestWaitThreshold);
		Assert.AreEqual(2048, HangReportOptions.Default.MaxMessageCharacters);
	}

	[TestMethod]
	public void MaxRecentMessagesPerDirection_AcceptsZeroAndRejectsANegativeCount()
	{
		Assert.AreEqual(0, (HangReportOptions.Default with { MaxRecentMessagesPerDirection = 0 }).MaxRecentMessagesPerDirection);
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => HangReportOptions.Default with { MaxRecentMessagesPerDirection = -1 });
	}

	[TestMethod]
	public void MaxMessageCharacters_RejectsZero() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => HangReportOptions.Default with { MaxMessageCharacters = 0 });

	[TestMethod]
	public void RequestWaitThreshold_RejectsAZeroAndAnInfiniteTime()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => HangReportOptions.Default with { RequestWaitThreshold = TimeSpan.Zero });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => HangReportOptions.Default with { RequestWaitThreshold = Timeout.InfiniteTimeSpan });
	}

	[TestMethod]
	public void TheClientOptions_RejectANullReportAndDefaultToTheDefaultReport()
	{
		Assert.AreSame(HangReportOptions.Default, LanguageServerClientOptions.Default.HangReport);
		Assert.ThrowsExactly<ArgumentNullException>(() => LanguageServerClientOptions.Default with { HangReport = null! });
	}
}
