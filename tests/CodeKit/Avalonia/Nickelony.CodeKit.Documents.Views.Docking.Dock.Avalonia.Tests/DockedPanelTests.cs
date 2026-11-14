using Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Core;

namespace Nickelony.CodeKit.Documents.Views.Docking.Dock.Avalonia.Tests;

[TestClass]
public sealed class DockedPanelTests
{
	[TestMethod]
	public async Task APanel_StandsInAToolDockOnItsSide_AndKeepsItsContent()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();
			var content = new TextBlock { Text = "explorer" };

			scene.Presenter.AddPanel(new DockedPanel { Id = "explorer", Title = "Explorer", Content = content, Side = DockedPanelSide.Left });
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

			scene.Presenter.AddPanel(new DockedPanel { Id = "lists", Title = "Lists", Content = content, Side = DockedPanelSide.Bottom });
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

			scene.Presenter.AddPanel(new DockedPanel { Id = "explorer", Title = "Explorer", Content = new TextBlock(), Side = DockedPanelSide.Left, Size = 0.2 });
			scene.Presenter.AddPanel(new DockedPanel { Id = "lists", Title = "Lists", Content = new TextBlock(), Side = DockedPanelSide.Bottom, Size = 0.25 });

			scene.Presenter.RestorePanels(
				[
					new DockedPanelState { Id = "explorer", Side = DockedPanelSide.Right, Size = 0.3, IsVisible = true },
					new DockedPanelState { Id = "lists", Side = DockedPanelSide.Bottom, Size = 0.4, IsVisible = false },
					new DockedPanelState { Id = "missing", Side = DockedPanelSide.Left, Size = 0.1, IsVisible = true },
				]
			);

			IReadOnlyList<DockedPanelState> saved = scene.Presenter.CapturePanels();

			Assert.HasCount(2, saved);
			Assert.AreEqual(DockedPanelSide.Right, saved.Single(static state => state.Id == "explorer").Side);
			Assert.AreEqual(0.3, saved.Single(static state => state.Id == "explorer").Size, 0.001);
			Assert.IsFalse(saved.Single(static state => state.Id == "lists").IsVisible);
			Assert.IsFalse(scene.Presenter.IsPanelVisible("lists"));
		});
	}

	[TestMethod]
	public async Task APanelWithTheIdOfAnotherPanel_IsRefused()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			scene.Presenter.AddPanel(new DockedPanel { Id = "explorer", Title = "Explorer", Content = new TextBlock() });

			_ = Assert.ThrowsExactly<ArgumentException>(() =>
				scene.Presenter.AddPanel(new DockedPanel { Id = "explorer", Title = "Again", Content = new TextBlock() })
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
