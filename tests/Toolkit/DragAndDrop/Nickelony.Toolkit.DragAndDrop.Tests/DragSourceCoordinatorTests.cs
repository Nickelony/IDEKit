namespace Nickelony.Toolkit.DragAndDrop.Tests;

[TestClass]
public sealed class DragSourceCoordinatorTests
{
	private readonly DragHub _hub = new();
	private readonly ScriptedSourcePolicy _policy = new();
	private readonly List<Exception> _faults = [];

	private DragSourceCoordinator CreateCoordinator(bool withPolicy = true) => new(_hub, withPolicy ? _policy : null, _faults.Add);

	private static SystemDragRequest? Begin(DragSourceCoordinator coordinator, params object[] items) =>
		coordinator.Begin(source: "list", items, itemType: typeof(string), firstItemLabel: "first");

	[TestMethod]
	public void Begin_CreatesASessionOfTheItemsInTheirOrder_AndOffersItToTheHub()
	{
		DragSourceCoordinator coordinator = CreateCoordinator();

		SystemDragRequest? request = coordinator.Begin(
			source: "list",
			items: ["x", "y"],
			itemType: typeof(string),
			firstItemLabel: "first",
			keys: [1, 2],
			origin: "the list"
		);

		Assert.IsNotNull(request);

		CollectionAssert.AreEqual(new object[] { "x", "y" }, request.Session.Items.ToArray());
		CollectionAssert.AreEqual(new object[] { 1, 2 }, request.Session.Keys.ToArray());

		Assert.AreEqual("things", request.Session.SourceKind);
		Assert.AreEqual(typeof(string), request.Session.ItemType);
		Assert.AreEqual("the list", request.Session.Origin);
		Assert.AreEqual(coordinator.SourceId, request.Session.SourceId);
		Assert.AreSame(request.Session, _hub.Active);
		Assert.AreSame(request.Session, _hub.ReadPayload(request.DescriptorText, [], null).Session);
	}

	[TestMethod]
	public void Begin_WithoutKeys_UsesTheItemsAsTheirOwnKeys()
	{
		SystemDragRequest? request = Begin(CreateCoordinator(), "x", "y");
		CollectionAssert.AreEqual(new object[] { "x", "y" }, request!.Session.Keys.ToArray());
	}

	[TestMethod]
	public void Begin_UsesTheLabelOfTheSingleItemTheCountOrThePolicy()
	{
		DragSourceCoordinator coordinator = CreateCoordinator();

		Assert.AreEqual("first", Begin(coordinator, "x")?.Label);
		coordinator.HandleDragFinished(TransferEffects.None);

		Assert.AreEqual("2 items", Begin(coordinator, "x", "y")?.Label);
		coordinator.HandleDragFinished(TransferEffects.None);

		_policy.Label = "Custom";

		Assert.AreEqual("Custom", Begin(coordinator, "x")?.Label);
	}

	[TestMethod]
	public void Begin_CarriesTheFilePathsAndTheAllowedEffectsOfThePolicy()
	{
		_policy.Files = ["C:\\a.txt"];
		_policy.AllowedEffects = TransferEffects.Copy;

		SystemDragRequest? request = Begin(CreateCoordinator(), "x");

		CollectionAssert.AreEqual(new[] { "C:\\a.txt" }, request!.FilePaths.ToArray());

		Assert.AreEqual(TransferEffects.Copy, request.AllowedEffects);
		Assert.AreEqual(TransferEffects.Copy, request.Session.AllowedEffects);
	}

	[TestMethod]
	public void Begin_DragsTheItemsThatThePolicySupplies_AndKeysThemByThemselves()
	{
		_policy.Items = ["supplied"];

		SystemDragRequest? request = CreateCoordinator().Begin(source: "list", items: ["found"], itemType: typeof(string), firstItemLabel: "first", keys: ["key"]);

		CollectionAssert.AreEqual(new object[] { "supplied" }, request!.Session.Items.ToArray());
		CollectionAssert.AreEqual(new object[] { "supplied" }, request.Session.Keys.ToArray());
	}

	[TestMethod]
	public void Begin_OfASourceWithoutAPolicy_StartsNothing()
	{
		Assert.IsNull(Begin(CreateCoordinator(withPolicy: false), "x"));
		Assert.IsNull(_hub.Active);
	}

	[TestMethod]
	public void Begin_WhenThePolicyAllowsNoEffect_StartsNothing()
	{
		_policy.AllowedEffects = TransferEffects.None;

		Assert.IsNull(Begin(CreateCoordinator(), "x"));
		Assert.IsNull(_hub.Active);
	}

	[TestMethod]
	public void Begin_WhenThePolicyDragsNothing_StartsNothing()
	{
		_policy.Items = [];
		Assert.IsNull(Begin(CreateCoordinator(), "x"));
	}

	[TestMethod]
	public void Begin_WhileTheHubHoldsADrag_StartsNoSecondDrag()
	{
		DragSourceCoordinator first = CreateCoordinator();
		DragSourceCoordinator second = CreateCoordinator();

		Assert.IsNotNull(Begin(first, "x"));
		Assert.IsNull(Begin(second, "y"));
	}

	[TestMethod]
	public void HandleDragFinished_WithoutADrop_CancelsTheSessionAndFreesTheHub()
	{
		DragSourceCoordinator coordinator = CreateCoordinator();
		SystemDragRequest request = Begin(coordinator, "x")!;

		coordinator.HandleDragFinished(TransferEffects.None);

		Assert.IsNull(_hub.Active);
		Assert.AreEqual(TransferOutcome.Canceled, request.Session.Completion.Result.Outcome);
		Assert.HasCount(1, _policy.Completed);
	}

	[TestMethod]
	public void HandleDragFinished_AfterADropOnAnotherApplication_ReportsTheEffectWithoutNewKeys()
	{
		DragSourceCoordinator coordinator = CreateCoordinator();
		SystemDragRequest request = Begin(coordinator, "x")!;

		coordinator.HandleDragFinished(TransferEffects.Move);

		TransferResult result = request.Session.Completion.Result;

		Assert.IsTrue(result.IsReported);
		Assert.AreEqual(TransferEffects.Move, result.Effect);
		Assert.IsEmpty(result.NewKeys);
	}

	[TestMethod]
	public void HandleDragFinished_WithoutADrag_DoesNothing()
	{
		CreateCoordinator().HandleDragFinished(TransferEffects.Move);
		Assert.IsNull(_hub.Active);
	}

	[TestMethod]
	public void HandleDragFinished_WhenThePolicyThrows_ReportsTheFaultAndEndsTheDrag()
	{
		ThrowingSourcePolicy policy = new();
		DragSourceCoordinator coordinator = new(_hub, policy, _faults.Add);
		SystemDragRequest request = coordinator.Begin(source: "list", items: ["x"], itemType: typeof(string), firstItemLabel: "first")!;

		coordinator.HandleDragFinished(TransferEffects.None);

		Assert.HasCount(1, _faults);
		Assert.IsTrue(request.Session.Completion.IsCompleted);
		Assert.IsNull(_hub.Active);
	}

	private sealed class ThrowingSourcePolicy : IDragSourcePolicy
	{
		public string SourceKind => "things";

		public IReadOnlyList<object> GetItems(DragSourceRequest request) => request.Items;

		public TransferEffects GetAllowedEffects(IReadOnlyList<object> items) => TransferEffects.Move;

		public string? GetDragLabel(IReadOnlyList<object> items) => null;

		public IReadOnlyList<string> GetFilePaths(IReadOnlyList<object> items) => [];

		public void HandleDragCompleted(DragSession session, TransferResult result) => throw new InvalidOperationException("broken");
	}
}
