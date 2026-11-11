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
	public void Report_WithAListener_PassesTheFractionAndTheMessageOn()
	{
		var progress = new RecordingCommandProgress();
		var context = new CommandContext(progress);

		context.Report(0.4, "Halfway.");
		context.Report(null, "Working.");

		Assert.AreSequenceEqual([new CommandProgress(0.4, "Halfway."), new CommandProgress(null, "Working.")], progress.Reports);
	}

	[TestMethod]
	[DataRow(-3.0, 0.0)]
	[DataRow(7.0, 1.0)]
	[DataRow(0.0, 0.0)]
	[DataRow(1.0, 1.0)]
	public void Report_AFractionOutsideTheRange_IsClamped(double given, double expected)
	{
		var progress = new RecordingCommandProgress();

		new CommandContext(progress).Report(given);

		Assert.AreEqual(expected, progress.Reports.Single().Fraction);
	}

	[TestMethod]
	public void Report_ANotANumber_IsAnUnknownAmountOfWork()
	{
		var progress = new RecordingCommandProgress();

		new CommandContext(progress).Report(double.NaN, "Working.");

		Assert.IsNull(progress.Reports.Single().Fraction);
	}

	[TestMethod]
	public void Report_WithoutAListener_DoesNothing() => new CommandContext().Report(0.5, "Nobody listens.");

	[TestMethod]
	public void Report_AListenerThatThrows_NeverReachesTheHandler() => new CommandContext(new ThrowingCommandProgress()).Report(0.5);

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
