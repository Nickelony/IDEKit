namespace Nickelony.Toolkit.Commands.Tests;

[TestClass]
public sealed class CommandAttachmentTests
{
	[TestMethod]
	public void Constructor_KeepsItsPartsAndTheMemoryItIsGiven()
	{
		byte[] data = [1, 2, 3];

		var attachment = new CommandAttachment("viewport.png", "image/png", data);

		Assert.AreEqual("viewport.png", attachment.Name);
		Assert.AreEqual("image/png", attachment.MediaType);
		Assert.AreSequenceEqual(data, attachment.Data.ToArray());

		data[0] = 9;

		Assert.AreEqual(9, attachment.Data.Span[0], "The attachment keeps the memory, not a copy.");
	}

	[TestMethod]
	[DataRow("", "image/png")]
	[DataRow("  ", "image/png")]
	[DataRow("viewport.png", "")]
	[DataRow("viewport.png", "  ")]
	public void Constructor_ABlankNameOrMediaType_Throws(string name, string mediaType)
	{
		Assert.ThrowsExactly<ArgumentException>(() => new CommandAttachment(name, mediaType, new byte[] { 1 }));
	}

	[TestMethod]
	public void Constructor_ANullNameOrMediaType_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new CommandAttachment(null!, "image/png", new byte[] { 1 }));
		Assert.ThrowsExactly<ArgumentNullException>(() => new CommandAttachment("viewport.png", null!, new byte[] { 1 }));
	}

	[TestMethod]
	public void Equals_TwoAttachmentsWithTheSameParts_AreNeverEqualByValue()
	{
		byte[] data = [1];
		var first = new CommandAttachment("a.bin", "application/octet-stream", data);
		var second = new CommandAttachment("a.bin", "application/octet-stream", data);

		Assert.AreNotEqual(first, second);
		Assert.IsTrue(first.Equals(first));
	}
}
