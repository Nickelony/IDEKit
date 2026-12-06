namespace Nickelony.Toolkit.DragAndDrop.Tests;

[TestClass]
public sealed class TransferResultTests
{
	[TestMethod]
	public void Failed_WithAnException_KeepsTheMessageAndTheException()
	{
		var exception = new InvalidOperationException("disk full");

		TransferResult result = TransferResult.Failed("disk full", exception);

		Assert.AreEqual(TransferOutcome.Failed, result.Outcome);
		Assert.AreEqual("disk full", result.Message);
		Assert.AreSame(exception, result.Exception);
		Assert.IsEmpty(result.NewKeys);
	}

	[TestMethod]
	public void Failed_WithAMessageOnly_HasNoException()
	{
		TransferResult result = TransferResult.Failed("no space");

		Assert.AreEqual("no space", result.Message);
		Assert.IsNull(result.Exception);
	}

	[TestMethod]
	public void Failed_WithoutAnException_Throws()
		=> Assert.ThrowsExactly<ArgumentNullException>(() => TransferResult.Failed("x", null!));
}
