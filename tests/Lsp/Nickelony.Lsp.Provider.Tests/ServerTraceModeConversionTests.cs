using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class ServerTraceModeConversionTests
{
	[TestMethod]
	[DataRow(ServerTraceMode.Off, TraceValue.Off)]
	[DataRow(ServerTraceMode.Messages, TraceValue.Messages)]
	[DataRow(ServerTraceMode.Verbose, TraceValue.Verbose)]
	public void ToProtocol_MapsEachLevelToItsTraceValue(ServerTraceMode level, TraceValue expected) =>
		Assert.AreEqual(expected, ServerTraceModeConversion.ToProtocol(level));

	[TestMethod]
	public void ToProtocol_CoversEveryLevel()
	{
		foreach (ServerTraceMode level in Enum.GetValues<ServerTraceMode>())
			Assert.IsTrue(Enum.IsDefined(ServerTraceModeConversion.ToProtocol(level)), level.ToString());
	}

	[TestMethod]
	public void ToProtocol_UndefinedLevel_ThrowsArgumentOutOfRangeException() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ServerTraceModeConversion.ToProtocol((ServerTraceMode)99));
}
