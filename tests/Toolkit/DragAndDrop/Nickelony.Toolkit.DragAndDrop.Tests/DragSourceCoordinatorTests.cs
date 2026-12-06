using Nickelony.Toolkit.Localization;

namespace Nickelony.Toolkit.DragAndDrop.Tests;

[TestClass]
public sealed class DragSourceCoordinatorTests
{
	private readonly DragHub _hub = new();
	private readonly ScriptedSourcePolicy _policy = new();
	private readonly List<Exception> _faults = [];

	private DragSourceCoordinator CreateCoordinator(bool withPolicy = true) => new(_hub, withPolicy ? _policy : null, reportFault: _faults.Add);

	private static SystemDragRequest? StartDrag(DragSourceCoordinator coordinator, params object[] items) =>
		coordinator.StartDrag(source: "list", items, itemType: typeof(string), firstItemLabel: "first");

	[TestMethod]
	public void TheConstructor_TakesTheOptionsBeforeTheFaultHook_AsTheTargetCoordinatorDoes()
	{
		string?[] names = [.. typeof(DragSourceCoordinator).GetConstructors().Single().GetParameters().Select(static parameter => parameter.Name)];

		Assert.AreSequenceEqual(["hub", "policy", "options", "reportFault"], names);
	}

	[TestMethod]
	public void Begin_CreatesASessionOfTheItemsInTheirOrder_AndOffersItToTheHub()
	{
		DragSourceCoordinator coordinator = CreateCoordinator();

		SystemDragRequest? request = coordinator.StartDrag(
			source: "list",
			items: ["x", "y"],
			itemType: typeof(string),
			firstItemLabel: "first",
			keys: [1, 2],
			origin: "the list"
		);

		Assert.IsNotNull(request);

		Assert.AreSequenceEqual(["x", "y"], request.Session.Items.ToArray());
		Assert.AreSequenceEqual([1, 2], request.Session.Keys.ToArray());

		Assert.AreEqual("things", request.Session.SourceKind);
		Assert.AreEqual(typeof(string), request.Session.ItemType);
		Assert.AreEqual("the list", request.Session.Origin);
		Assert.AreEqual(coordinator.SourceId, request.Session.SourceId);
		Assert.AreSame(request.Session, _hub.Active);
		Assert.AreSame(request.Session, _hub.ReadPayload(request.DescriptorText, [], null).Session);
	}

	[TestMethod]
	public void Begin_OfSeveralItems_LabelsThePreviewWithTheFormatOfTheOptions()
	{
		DragSourceCoordinator coordinator = new(
			hub: _hub,
			policy: _policy,
			reportFault: _faults.Add,

			options: DragOptions.Default with
			{
				ItemCountFormat = new PluralText("de", "{0} Dateien"),
			}
		);

		Assert.AreEqual("2 Dateien", StartDrag(coordinator, "x", "y")?.Label);
	}

	[TestMethod]
	[DataRow(2, "2 elementy")]
	[DataRow(5, "5 elementow")]
	[DataRow(22, "22 elementy")]
	[DataRow(25, "25 elementow")]
	public void Begin_OfSeveralItemsInAPluralLanguage_LabelsThePreviewWithTheFormOfTheCount(int count, string expected)
	{
		DragSourceCoordinator coordinator = new(
			hub: _hub,
			policy: _policy,
			reportFault: _faults.Add,

			options: DragOptions.Default with
			{
				ItemCountFormat = new PluralText("pl", "{0} elementu")
				{
					One = "{0} element",
					Few = "{0} elementy",
					Many = "{0} elementow",
				},
			}
		);

		object[] items = [.. Enumerable.Range(0, count).Select(index => (object)("item" + index))];

		Assert.AreEqual(expected, StartDrag(coordinator, items)?.Label);
	}

	[TestMethod]
	public void Begin_WithoutKeys_UsesTheItemsAsTheirOwnKeys()
	{
		SystemDragRequest? request = StartDrag(CreateCoordinator(), "x", "y");
		Assert.AreSequenceEqual(["x", "y"], request!.Session.Keys.ToArray());
	}

	[TestMethod]
	public void Begin_UsesTheLabelOfTheSingleItemTheCountOrThePolicy()
	{
		DragSourceCoordinator coordinator = CreateCoordinator();

		Assert.AreEqual("first", StartDrag(coordinator, "x")?.Label);
		coordinator.HandleDragFinished(TransferEffects.None);

		Assert.AreEqual("2 items", StartDrag(coordinator, "x", "y")?.Label);
		coordinator.HandleDragFinished(TransferEffects.None);

		_policy.Label = "Custom";

		Assert.AreEqual("Custom", StartDrag(coordinator, "x")?.Label);
	}

	[TestMethod]
	public void Begin_CarriesTheFilePathsAndTheAllowedEffectsOfThePolicy()
	{
		_policy.Files = ["C:\\a.txt"];
		_policy.AllowedEffects = TransferEffects.Copy;

		SystemDragRequest? request = StartDrag(CreateCoordinator(), "x");

		Assert.AreSequenceEqual(["C:\\a.txt"], [.. request!.FilePaths]);

		Assert.AreEqual(TransferEffects.Copy, request.AllowedEffects);
		Assert.AreEqual(TransferEffects.Copy, request.Session.AllowedEffects);
	}

	[TestMethod]
	public void Begin_DragsTheItemsThatThePolicySupplies_AndKeysThemByThemselves()
	{
		_policy.Items = ["supplied"];

		SystemDragRequest? request = CreateCoordinator()
			.StartDrag(source: "list", items: ["found"], itemType: typeof(string), firstItemLabel: "first", keys: ["key"]);

		Assert.AreSequenceEqual(["supplied"], request!.Session.Items.ToArray());
		Assert.AreSequenceEqual(["supplied"], request.Session.Keys.ToArray());
	}

	[TestMethod]
	public void Begin_OfASourceWithoutAPolicy_StartsNothing()
	{
		Assert.IsNull(StartDrag(CreateCoordinator(withPolicy: false), "x"));
		Assert.IsNull(_hub.Active);
	}

	[TestMethod]
	public void Begin_WhenThePolicyAllowsNoEffect_StartsNothing()
	{
		_policy.AllowedEffects = TransferEffects.None;

		Assert.IsNull(StartDrag(CreateCoordinator(), "x"));
		Assert.IsNull(_hub.Active);
	}

	[TestMethod]
	public void Begin_WhenThePolicyDragsNothing_StartsNothing()
	{
		_policy.Items = [];
		Assert.IsNull(StartDrag(CreateCoordinator(), "x"));
	}

	[TestMethod]
	public void Begin_WhileTheHubHoldsADrag_StartsNoSecondDrag()
	{
		DragSourceCoordinator first = CreateCoordinator();
		DragSourceCoordinator second = CreateCoordinator();

		Assert.IsNotNull(StartDrag(first, "x"));
		Assert.IsNull(StartDrag(second, "y"));
	}

	[TestMethod]
	public void HandleDragFinished_WithoutADrop_CancelsTheSessionAndFreesTheHub()
	{
		DragSourceCoordinator coordinator = CreateCoordinator();
		SystemDragRequest request = StartDrag(coordinator, "x")!;

		coordinator.HandleDragFinished(TransferEffects.None);

		Assert.IsNull(_hub.Active);
		Assert.AreEqual(TransferOutcome.Canceled, request.Session.Completion.Result.Outcome);
		Assert.HasCount(1, _policy.Completed);
	}

	[TestMethod]
	public void HandleDragFinished_AfterADropOnAnotherApplication_ReportsTheEffectWithoutNewKeys()
	{
		DragSourceCoordinator coordinator = CreateCoordinator();
		SystemDragRequest request = StartDrag(coordinator, "x")!;

		coordinator.HandleDragFinished(TransferEffects.Move);

		TransferResult result = request.Session.Completion.Result;

		Assert.AreEqual(TransferOutcome.Reported, result.Outcome);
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
		DragSourceCoordinator coordinator = new(_hub, policy, reportFault: _faults.Add);
		SystemDragRequest request = coordinator.StartDrag(source: "list", items: ["x"], itemType: typeof(string), firstItemLabel: "first")!;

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

		public void OnDragCompleted(DragSession session, TransferResult result) => throw new InvalidOperationException("broken");
	}
}
