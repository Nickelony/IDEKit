namespace Nickelony.Toolkit.Commands.Tests;

[TestClass]
public sealed class CommandContextTests
{
	[TestMethod]
	public void Attachments_AreEmptyUntilSomethingIsAttached() => Assert.IsEmpty(new CommandContext().Attachments);

	[TestMethod]
	public void Attach_KeepsTheOrderAndTheContentOfEachAttachment()
	{
		var context = new CommandContext();

		byte[] first = [1, 2];
		byte[] second = [3];

		context.Attach("a.png", "image/png", first);
		context.Attach("b.bin", "application/octet-stream", second);

		Assert.HasCount(2, context.Attachments);
		Assert.AreEqual("a.png", context.Attachments[0].Name);
		Assert.AreEqual("image/png", context.Attachments[0].MediaType);
		Assert.AreSequenceEqual(first, context.Attachments[0].Data.ToArray());
		Assert.AreEqual("application/octet-stream", context.Attachments[1].MediaType);
	}

	[TestMethod]
	public void Attachments_AreASnapshotThatLaterAttachmentsDoNotChange()
	{
		var context = new CommandContext();

		context.Attach("a.png", "image/png", new byte[] { 1 });

		IReadOnlyList<CommandAttachment> snapshot = context.Attachments;

		context.Attach("b.png", "image/png", new byte[] { 2 });

		Assert.HasCount(1, snapshot);
		Assert.HasCount(2, context.Attachments);
	}

	[TestMethod]
	[DataRow("", "image/png")]
	[DataRow(" ", "image/png")]
	[DataRow("a.png", "")]
	[DataRow("a.png", " ")]
	public void Attach_ABlankNameOrMediaType_Throws(string name, string mediaType) =>
		Assert.ThrowsExactly<ArgumentException>(() => new CommandContext().Attach(name, mediaType, new byte[] { 1 }));

	[TestMethod]
	public void Attach_ANullNameOrMediaType_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new CommandContext().Attach(null!, "image/png", new byte[] { 1 }));
		Assert.ThrowsExactly<ArgumentNullException>(() => new CommandContext().Attach("a.png", null!, new byte[] { 1 }));
	}

	[TestMethod]
	public async Task Attach_FromManyThreads_LosesNothing()
	{
		var context = new CommandContext();

		await Task.WhenAll(
			Enumerable.Range(0, 200).Select(index => Task.Run(() => context.Attach($"{index}.bin", "application/octet-stream", new byte[] { 1 })))
		);

		Assert.HasCount(200, context.Attachments);
	}
}
