using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Core;

namespace Nickelony.Toolkit.Docking.Dock.Avalonia.Tests;

[TestClass]
public sealed class DockedPanelTests
{
	private static readonly JsonSerializerOptions s_camelCase = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

	[TestMethod]
	public async Task APanel_StandsInAToolDockOnItsSide_AndKeepsItsContent()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();
			var content = new TextBlock { Text = "explorer" };

			scene.Presenter.AddPanel(
				new DockedPanel
				{
					Id = "explorer",
					Title = "Explorer",
					Content = content,
					Side = DockedPanelSide.Left,
				}
			);

			DockTestHost.Settle();

			Tool tool = Assert.ContainsSingle(scene.Tools);
			ToolDock dock = Assert.IsInstanceOfType<ToolDock>(tool.Owner);

			Assert.AreEqual("Explorer", tool.Title);
			Assert.AreSame(content, tool.Content);
			Assert.AreEqual(Alignment.Left, dock.Alignment);
			Assert.IsTrue(scene.Presenter.IsPanelVisible("explorer"));
		});
	}

	[TestMethod]
	public async Task AHiddenPanel_LeavesTheFrame_AndComesBackWithTheSameContent()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();
			var content = new TextBlock { Text = "lists" };

			scene.Presenter.AddPanel(
				new DockedPanel
				{
					Id = "lists",
					Title = "Lists",
					Content = content,
					Side = DockedPanelSide.Bottom,
				}
			);

			scene.Presenter.HidePanel("lists");
			DockTestHost.Settle();

			Assert.IsFalse(scene.Presenter.IsPanelVisible("lists"));
			Assert.IsEmpty(scene.Tools);

			scene.Presenter.ShowPanel("lists");
			DockTestHost.Settle();

			Assert.AreSame(content, Assert.ContainsSingle(scene.Tools).Content);
		});
	}

	[TestMethod]
	public async Task CapturePanels_ThenRestorePanels_PutsEachPanelBackWhereItStood()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			scene.Presenter.AddPanel(
				new DockedPanel
				{
					Id = "explorer",
					Title = "Explorer",
					Content = new TextBlock(),
					Side = DockedPanelSide.Left,
					Share = 0.2,
				}
			);

			scene.Presenter.AddPanel(
				new DockedPanel
				{
					Id = "lists",
					Title = "Lists",
					Content = new TextBlock(),
					Side = DockedPanelSide.Bottom,
					Share = 0.25,
				}
			);

			scene.Presenter.RestorePanels([
				new DockedPanelState
				{
					Id = "explorer",
					Side = DockedPanelSide.Right,
					Share = 0.3,
					IsVisible = true,
				},

				new DockedPanelState
				{
					Id = "lists",
					Side = DockedPanelSide.Bottom,
					Share = 0.4,
					IsVisible = false,
				},

				new DockedPanelState
				{
					Id = "missing",
					Side = DockedPanelSide.Left,
					Share = 0.1,
					IsVisible = true,
				},
			]);

			IReadOnlyList<DockedPanelState> saved = scene.Presenter.CapturePanels();

			Assert.HasCount(2, saved);
			Assert.AreEqual(DockedPanelSide.Right, saved.Single(static state => state.Id == "explorer").Side);
			Assert.AreEqual(0.3, saved.Single(static state => state.Id == "explorer").Share, 0.001);
			Assert.IsFalse(saved.Single(static state => state.Id == "lists").IsVisible);
			Assert.IsFalse(scene.Presenter.IsPanelVisible("lists"));
		});
	}

	[TestMethod]
	[DataRow(false, false)]
	[DataRow(true, false)]
	[DataRow(false, true)]
	[DataRow(true, true)]
	public async Task RestorePanels_AStateSavedUnderTheFormerSizeKey_TakesItsValueAsTheShare(bool alsoHoldsShare, bool camelCase)
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			scene.Presenter.AddPanel(
				new DockedPanel { Id = "explorer", Title = "Explorer", Content = new TextBlock(), Side = DockedPanelSide.Left, Share = 0.2 }
			);

			// The Avalonia sample stores its state with camelCase keys.
			JsonSerializerOptions options = camelCase ? s_camelCase : JsonSerializerOptions.Default;
			var state = new DockedPanelState
			{
				Id = "explorer",
				Side = DockedPanelSide.Left,
				Share = 0.3,
				Size = 0.4,
			};

			JsonNode file = JsonSerializer.SerializeToNode(state, options)!;

			if (!alsoHoldsShare)
				_ = file.AsObject().Remove(camelCase ? "share" : "Share");

			Assert.IsNotNull(file[camelCase ? "size" : "Size"]);

			// A file that holds both keys is read by the former one, as the file of a version before the rename holds only that.
			scene.Presenter.RestorePanels([JsonSerializer.Deserialize<DockedPanelState>(file.ToJsonString(), options)!]);

			Assert.AreEqual(0.4, scene.Presenter.CapturePanels().Single(static state => state.Id == "explorer").Share, 0.001);
		});
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task CapturePanels_NeverWritesTheFormerSizeKey_EvenAfterARestoreOfAFileThatHeldIt(bool camelCase)
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			scene.Presenter.AddPanel(
				new DockedPanel { Id = "explorer", Title = "Explorer", Content = new TextBlock(), Side = DockedPanelSide.Left, Share = 0.2 }
			);

			scene.Presenter.RestorePanels([new DockedPanelState { Id = "explorer", Side = DockedPanelSide.Left, Size = 0.4 }]);

			string saved = JsonSerializer.Serialize(scene.Presenter.CapturePanels(), camelCase ? s_camelCase : JsonSerializerOptions.Default);

			Assert.Contains(camelCase ? "\"share\":" : "\"Share\":", saved);
			Assert.DoesNotContain(camelCase ? "\"size\":" : "\"Size\":", saved);
		});
	}

	[TestMethod]
	public async Task TheOrderThatAPersonGivesTheTabsOfAToolDock_SurvivesARebuildAndIsCaptured()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			scene.Presenter.AddPanel(
				new DockedPanel
				{
					Id = "first",
					Title = "First",
					Content = new TextBlock(),
				}
			);

			scene.Presenter.AddPanel(
				new DockedPanel
				{
					Id = "second",
					Title = "Second",
					Content = new TextBlock(),
				}
			);

			DockTestHost.Settle();

			Tool first = scene.Tools.Single(static tool => tool.Id == "first");
			IList<IDockable> tabs = Assert.IsInstanceOfType<ToolDock>(first.Owner).VisibleDockables!;

			tabs.RemoveAt(0);
			tabs.Add(first);

			scene.Presenter.AddPanel(
				new DockedPanel
				{
					Id = "third",
					Title = "Third",
					Content = new TextBlock(),
				}
			);

			DockTestHost.Settle();

			Assert.AreSequenceEqual(["second", "first", "third"], scene.Tools.Select(static tool => tool.Id));
			Assert.AreSequenceEqual(["second", "first", "third"], scene.Presenter.CapturePanels().Select(static state => state.Id));
		});
	}

	[TestMethod]
	public async Task RestorePanels_PutsTheSavedOrderOfTheTabsOfADockBack()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			scene.Presenter.AddPanel(
				new DockedPanel
				{
					Id = "first",
					Title = "First",
					Content = new TextBlock(),
				}
			);

			scene.Presenter.AddPanel(
				new DockedPanel
				{
					Id = "second",
					Title = "Second",
					Content = new TextBlock(),
				}
			);

			scene.Presenter.AddPanel(
				new DockedPanel
				{
					Id = "bottom",
					Title = "Bottom",
					Content = new TextBlock(),
					Side = DockedPanelSide.Bottom,
				}
			);

			scene.Presenter.RestorePanels([
				new DockedPanelState { Id = "second", Side = DockedPanelSide.Left },
				new DockedPanelState { Id = "first", Side = DockedPanelSide.Left },
			]);

			DockTestHost.Settle();

			Assert.AreSequenceEqual(["second", "first"], scene.Tools.Where(static tool => tool.Id != "bottom").Select(static tool => tool.Id));
			Assert.AreSequenceEqual(["second", "first", "bottom"], scene.Presenter.CapturePanels().Select(static state => state.Id));
		});
	}

	[TestMethod]
	public async Task AnAddedPanelThatAsksForTooMuchRoom_IsKeptInTheBoundsOfARestoredOne()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			scene.Presenter.AddPanel(
				new DockedPanel
				{
					Id = "wide",
					Title = "Wide",
					Content = new TextBlock(),
					Side = DockedPanelSide.Left,
					Share = 5,
				}
			);

			DockTestHost.Settle();

			Assert.AreEqual(0.8, Assert.IsInstanceOfType<ToolDock>(Assert.ContainsSingle(scene.Tools).Owner).Proportion, 1e-9);
		});
	}

	[TestMethod]
	public async Task AnAddedPanelWithNoShareThatIsANumber_TakesTheDefaultShare()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			scene.Presenter.AddPanel(
				new DockedPanel
				{
					Id = "unmeasured",
					Title = "Unmeasured",
					Content = new TextBlock(),
					Side = DockedPanelSide.Left,
					Share = double.NaN,
				}
			);

			DockTestHost.Settle();

			Assert.AreEqual(0.2, Assert.IsInstanceOfType<ToolDock>(Assert.ContainsSingle(scene.Tools).Owner).Proportion, 1e-9);
		});
	}

	[TestMethod]
	public async Task APanelWithTheIdOfAnotherPanel_IsRefused()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			scene.Presenter.AddPanel(
				new DockedPanel
				{
					Id = "explorer",
					Title = "Explorer",
					Content = new TextBlock(),
				}
			);

			_ = Assert.ThrowsExactly<ArgumentException>(() =>
				scene.Presenter.AddPanel(
					new DockedPanel
					{
						Id = "explorer",
						Title = "Again",
						Content = new TextBlock(),
					}
				)
			);
		});
	}

	[TestMethod]
	public async Task AnIdThatNamesNoPanel_ChangesNothing()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			scene.Presenter.ShowPanel("missing");
			scene.Presenter.HidePanel("missing");

			Assert.IsFalse(scene.Presenter.IsPanelVisible("missing"));
			Assert.IsEmpty(scene.Presenter.CapturePanels());
		});
	}
}
