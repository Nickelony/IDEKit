namespace Nickelony.Toolkit.DragAndDrop.Tests;

[TestClass]
public sealed class DragHubTests
{
	private static DragSession CreateSession(string kind = "nodes")
	{
		return new(
			sourceId: Guid.NewGuid(),
			sourceKind: kind,
			itemType: typeof(string),
			items: ["a", "b"],
			keys: [1, 2],
			allowedEffects: TransferEffects.Move | TransferEffects.Copy,
			label: "2 items",
			filePaths: [],
			origin: null,
			completed: null
		);
	}

	[TestMethod]
	public void TryBegin_AllowsOneDragAtATime()
	{
		DragHub hub = new();
		DragSession first = CreateSession();

		Assert.IsTrue(hub.TryBegin(first));
		Assert.IsFalse(hub.TryBegin(CreateSession()));
		Assert.AreSame(first, hub.Active);
	}

	[TestMethod]
	public void End_FreesTheHubForTheNextDrag()
	{
		DragHub hub = new();
		DragSession first = CreateSession();

		_ = hub.TryBegin(first);

		hub.End(first);

		Assert.IsNull(hub.Active);
		Assert.IsFalse(hub.TryGetSession(first.SessionId, out _));
		Assert.IsTrue(hub.TryBegin(CreateSession()));
	}

	[TestMethod]
	public void Changed_IsRaisedWhenASessionBeginsAndEnds()
	{
		DragHub hub = new();
		int raised = 0;

		hub.Changed += (_, _) => raised++;
		DragSession session = CreateSession();

		_ = hub.TryBegin(session);

		hub.End(session);
		hub.End(session);

		Assert.AreEqual(2, raised);
	}

	[TestMethod]
	public void ReadPayload_OfADescriptorOfASessionInProgress_ResolvesTheSession()
	{
		DragHub hub = new();
		DragSession session = CreateSession();

		_ = hub.TryBegin(session);
		string text = DragHub.DescribeSession(session).ToText();

		DragPayload payload = hub.ReadPayload(text, ["C:\\x"], "text");

		Assert.AreSame(session, payload.Session);
		Assert.IsFalse(payload.IsExternal);
		Assert.IsFalse(payload.IsFromOtherHub);

		CollectionAssert.AreEqual(new[] { "C:\\x" }, payload.Files.ToArray());
		Assert.AreEqual("text", payload.Text);
	}

	[TestMethod]
	public void ReadPayload_OfAnUnknownSession_IsExternalButKeepsTheDescriptor()
	{
		DragHub hub = new();
		string text = DragHub.DescribeSession(CreateSession("wad")).ToText();

		DragPayload payload = hub.ReadPayload(text, [], null);

		Assert.IsTrue(payload.IsExternal);
		Assert.IsFalse(payload.IsFromOtherProcess, "The session ended in this process.");
		Assert.IsTrue(payload.IsFromOtherHub, "A session of this process that the hub does not hold belongs to another hub.");
		Assert.AreEqual("wad", payload.ForeignSourceKind);
	}

	[TestMethod]
	public void ReadPayload_OfADescriptorFromAnotherProcess_IsExternal()
	{
		DragHub hub = new();
		DragSession session = CreateSession();

		_ = hub.TryBegin(session);
		string text = (DragHub.DescribeSession(session) with { ProcessId = Environment.ProcessId + 1 }).ToText();

		DragPayload payload = hub.ReadPayload(text, [], null);

		Assert.IsTrue(payload.IsExternal);
		Assert.IsTrue(payload.IsFromOtherProcess);
		Assert.IsNull(payload.Session);
		Assert.IsFalse(payload.IsFromOtherHub);
	}

	[TestMethod]
	public void ReadPayload_WithoutADescriptor_IsExternalFilesAndText()
	{
		DragPayload payload = new DragHub().ReadPayload(null, ["C:\\a"], "t");

		Assert.IsTrue(payload.IsExternal);
		Assert.IsNull(payload.ForeignSourceKind);
		Assert.IsFalse(payload.IsFromOtherHub);
	}

	[TestMethod]
	public void TryGetItems_ReturnsTheItemsOfTheRequestedType()
	{
		DragHub hub = new();
		DragSession session = CreateSession();

		_ = hub.TryBegin(session);
		DragPayload payload = hub.ReadPayload(DragHub.DescribeSession(session).ToText(), [], null);

		Assert.IsTrue(payload.TryGetItems(out IReadOnlyList<string> strings));
		CollectionAssert.AreEqual(new[] { "a", "b" }, strings.ToArray());
		Assert.IsFalse(payload.TryGetItems(out IReadOnlyList<int> _));
	}

	[TestMethod]
	public async Task Complete_NotifiesTheSourceBeforeTheTaskCompletesAndOnlyOnce()
	{
		List<string> events = [];

		DragSession session = new(
			sourceId: Guid.NewGuid(),
			sourceKind: "nodes",
			itemType: typeof(string),
			items: [],
			keys: [],
			allowedEffects: TransferEffects.Copy,
			label: "",
			filePaths: [],
			origin: null,
			completed: (_, result) => events.Add($"callback {result.Outcome}")
		);

		session.Complete(TransferResult.Completed(TransferEffects.Copy, []));
		session.Complete(TransferResult.Failed("late"));

		TransferResult result = await session.Completion;
		events.Add($"awaited {result.Outcome}");

		CollectionAssert.AreEqual(new[] { "callback Completed", "awaited Completed" }, events);
	}

	[TestMethod]
	public void TheDescriptor_RoundTripsThroughText()
	{
		DragDescriptor descriptor = new(SessionId: Guid.NewGuid(), ProcessId: 4242, SourceId: Guid.NewGuid(), SourceKind: "files; with=odd chars/é", Count: 3);

		Assert.IsTrue(DragDescriptor.TryParse(descriptor.ToText(), out DragDescriptor? parsed));
		Assert.AreEqual(descriptor, parsed);
	}

	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	[DataRow("nickelony-drag/1")]
	[DataRow("nickelony-drag/2;session=x;process=1;source=y;count=1;kind=a")]
	[DataRow("other/1;session=00000000000000000000000000000000;process=1;source=00000000000000000000000000000000;count=1;kind=a")]
	[DataRow("nickelony-drag/1;session=zz;process=1;source=00000000000000000000000000000000;count=1;kind=a")]
	public void TryParse_OfSomethingElse_ReturnsFalse(string? text) => Assert.IsFalse(DragDescriptor.TryParse(text, out _));

	[TestMethod]
	public void TheDescriptorFormatName_IsStable() => Assert.AreEqual("nickelony-drag", DragHub.DescriptorFormatName);
}
