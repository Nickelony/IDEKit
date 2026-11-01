namespace Nickelony.Toolkit.Commands.Tests;

[TestClass]
public sealed class CommandUnavailableExceptionTests
{
	[TestMethod]
	public void Constructor_CarriesTheReasonAsItsMessage()
	{
		var exception = new CommandUnavailableException("No rooms are selected.");

		Assert.AreEqual("No rooms are selected.", exception.Message);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("  ")]
	public void Constructor_ABlankReason_Throws(string reason)
	{
		Assert.ThrowsExactly<ArgumentException>(() => new CommandUnavailableException(reason));
	}

	[TestMethod]
	public void Constructor_ANullReason_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new CommandUnavailableException(null!));
	}
}
