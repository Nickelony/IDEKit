namespace Nickelony.Toolkit.TreeList.Tests;

[TestClass]
public sealed class TreeListDragHubTests
{
	private static TreeListDragSession CreateSession(string kind = "nodes")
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
			completed: null
		);
	}

	[TestMethod]
	public void TryBegin_AllowsOneDragAtATime()
	{
		TreeListDragHub hub = new();
		TreeListDragSession first = CreateSession();

		Assert.IsTrue(hub.TryBegin(first));
		Assert.IsFalse(hub.TryBegin(CreateSession()));
		Assert.AreSame(first, hub.Active);
	}

	[TestMethod]
	public void End_FreesTheHubForTheNextDrag()
	{
		TreeListDragHub hub = new();
		TreeListDragSession first = CreateSession();

		_ = hub.TryBegin(first);

		hub.End(first);

		Assert.IsNull(hub.Active);
		Assert.IsFalse(hub.TryGetSession(first.SessionId, out _));
		Assert.IsTrue(hub.TryBegin(CreateSession()));
	}

	[TestMethod]
	public void Changed_IsRaisedWhenASessionBeginsAndEnds()
	{
		TreeListDragHub hub = new();
		int raised = 0;

		hub.Changed += (_, _) => raised++;
		TreeListDragSession session = CreateSession();

		_ = hub.TryBegin(session);

		hub.End(session);
		hub.End(session);

		Assert.AreEqual(2, raised);
	}

	[TestMethod]
	public void ReadPayload_OfADescriptorOfASessionInProgress_ResolvesTheSession()
	{
		TreeListDragHub hub = new();
		TreeListDragSession session = CreateSession();

		_ = hub.TryBegin(session);
		string text = TreeListDragHub.DescribeSession(session).ToText();

		TreeListDragPayload payload = hub.ReadPayload(text, ["C:\\x"], "text");

		Assert.AreSame(session, payload.Session);
		Assert.IsFalse(payload.IsExternal);

		CollectionAssert.AreEqual(new[] { "C:\\x" }, payload.Files.ToArray());
		Assert.AreEqual("text", payload.Text);
	}

	[TestMethod]
	public void ReadPayload_OfAnUnknownSession_IsExternalButKeepsTheDescriptor()
	{
		TreeListDragHub hub = new();
		string text = TreeListDragHub.DescribeSession(CreateSession("wad")).ToText();

		TreeListDragPayload payload = hub.ReadPayload(text, [], null);

		Assert.IsTrue(payload.IsExternal);
		Assert.IsFalse(payload.IsFromOtherProcess, "The session ended in this process.");
		Assert.AreEqual("wad", payload.ForeignSourceKind);
	}

	[TestMethod]
	public void ReadPayload_OfADescriptorFromAnotherProcess_IsExternal()
	{
		TreeListDragHub hub = new();
		TreeListDragSession session = CreateSession();

		_ = hub.TryBegin(session);
		string text = (TreeListDragHub.DescribeSession(session) with { ProcessId = Environment.ProcessId + 1 }).ToText();

		TreeListDragPayload payload = hub.ReadPayload(text, [], null);

		Assert.IsTrue(payload.IsExternal);
		Assert.IsTrue(payload.IsFromOtherProcess);
		Assert.IsNull(payload.Session);
	}

	[TestMethod]
	public void ReadPayload_WithoutADescriptor_IsExternalFilesAndText()
	{
		TreeListDragPayload payload = new TreeListDragHub().ReadPayload(null, ["C:\\a"], "t");

		Assert.IsTrue(payload.IsExternal);
		Assert.IsNull(payload.ForeignSourceKind);
	}

	[TestMethod]
	public void TryGetItems_ReturnsTheItemsOfTheRequestedType()
	{
		TreeListDragHub hub = new();
		TreeListDragSession session = CreateSession();

		_ = hub.TryBegin(session);
		TreeListDragPayload payload = hub.ReadPayload(TreeListDragHub.DescribeSession(session).ToText(), [], null);

		Assert.IsTrue(payload.TryGetItems(out IReadOnlyList<string> strings));
		CollectionAssert.AreEqual(new[] { "a", "b" }, strings.ToArray());
		Assert.IsFalse(payload.TryGetItems(out IReadOnlyList<int> _));
	}

	[TestMethod]
	public async Task Complete_NotifiesTheSourceBeforeTheTaskCompletesAndOnlyOnce()
	{
		List<string> events = [];

		TreeListDragSession session = new(
			sourceId: Guid.NewGuid(),
			sourceKind: "nodes",
			itemType: typeof(string),
			items: [],
			keys: [],
			allowedEffects: TransferEffects.Copy,
			label: "",
			filePaths: [],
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
		TreeListDragDescriptor descriptor = new(SessionId: Guid.NewGuid(), ProcessId: 4242, SourceId: Guid.NewGuid(), SourceKind: "files; with=odd chars/é", Count: 3);

		Assert.IsTrue(TreeListDragDescriptor.TryParse(descriptor.ToText(), out TreeListDragDescriptor? parsed));
		Assert.AreEqual(descriptor, parsed);
	}

	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	[DataRow("nickelony-treelist/1")]
	[DataRow("nickelony-treelist/2;session=x;process=1;source=y;count=1;kind=a")]
	[DataRow("other/1;session=00000000000000000000000000000000;process=1;source=00000000000000000000000000000000;count=1;kind=a")]
	[DataRow("nickelony-treelist/1;session=zz;process=1;source=00000000000000000000000000000000;count=1;kind=a")]
	public void TryParse_OfSomethingElse_ReturnsFalse(string? text) => Assert.IsFalse(TreeListDragDescriptor.TryParse(text, out _));

	[TestMethod]
	public void TheDescriptorFormatName_IsStable() => Assert.AreEqual("nickelony-treelist", TreeListDragHub.DescriptorFormatName);
}
