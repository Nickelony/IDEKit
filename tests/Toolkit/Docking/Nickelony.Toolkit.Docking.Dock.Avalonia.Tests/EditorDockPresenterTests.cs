using Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Settings;
using Microsoft.Extensions.Logging;
using Nickelony.Toolkit.EditorGroups;

namespace Nickelony.Toolkit.Docking.Dock.Avalonia.Tests;

[TestClass]
public sealed class EditorDockPresenterTests
{
	[TestMethod]
	public async Task TheTabsOfTheLayout_AreTheDocumentsOfOneDocumentDockForEachGroup()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			EditorTab a = scene.Open("a");

			_ = scene.Open("b");
			_ = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "c", documentUri: TestDocumentUris.Of("c"));

			DockTestHost.Settle();

			Assert.AreEqual("[a b] [c]", scene.ShowGroups());
			Assert.HasCount(2, scene.DocumentDocks);
			Assert.HasCount(3, scene.Documents);
			Assert.AreSame(scene.DockOf("a"), scene.DockOf("b"));
			Assert.AreNotSame(scene.DockOf("a"), scene.DockOf("c"));
		});
	}

	[TestMethod]
	public async Task ASplitOfTheLayout_IsAProportionalDockWithASplitterBetweenItsDocumentDocks()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			EditorTab a = scene.Open("a");

			_ = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Down, tag: "b", documentUri: TestDocumentUris.Of("b"));

			DockTestHost.Settle();

			IProportionalDock split = Assert.IsInstanceOfType<IProportionalDock>(Assert.ContainsSingle(scene.Area.VisibleDockables!));
			IDockable[] children = [.. split.VisibleDockables!];

			Assert.HasCount(3, children);
			Assert.IsInstanceOfType<IDocumentDock>(children[0]);
			Assert.IsInstanceOfType<IProportionalDockSplitter>(children[1]);
			Assert.IsInstanceOfType<IDocumentDock>(children[2]);
			Assert.AreEqual(Orientation.Vertical, split.Orientation);
		});
	}

	[TestMethod]
	public async Task TheContentOfATab_IsAskedForOnce_AndStaysWhenTheTabChangesGroup()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			EditorTab a = scene.Open("a");
			EditorTab b = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "b", documentUri: TestDocumentUris.Of("b"));

			DockTestHost.Settle();

			object? before = scene.DocumentOf("a").Content;

			scene.Layout.Move(a, b.Group!);
			DockTestHost.Settle();

			Assert.AreEqual(2, scene.Created.Count);
			Assert.AreSame(before, scene.DocumentOf("a").Content);
			Assert.AreSame(scene.DockOf("a"), scene.DockOf("b"));
		});
	}

	[TestMethod]
	public async Task Refresh_GivesTheDocumentTheTitleAndTheUnsavedMarkerThatTheHostAnswersNow()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			EditorTab a = scene.Open("a");

			DockTestHost.Settle();

			Assert.IsFalse(scene.DocumentOf("a").IsModified);

			_ = scene.Dirty.Add(a);

			scene.Layout.SetTag(a, "renamed");
			scene.Presenter.Refresh();

			Assert.IsTrue(scene.DocumentOf("renamed").IsModified);
		});
	}

	[TestMethod]
	public async Task TheActiveTabOfTheLayout_IsTheActiveDocumentOfItsDock()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			EditorTab a = scene.Open("a");

			_ = scene.Open("b");

			DockTestHost.Settle();

			Assert.AreSame(scene.DocumentOf("b"), scene.DockOf("b").ActiveDockable);

			scene.Layout.Activate(a);
			DockTestHost.Settle();

			Assert.AreSame(scene.DocumentOf("a"), scene.DockOf("a").ActiveDockable);
		});
	}

	[TestMethod]
	public async Task ADocumentThatTheLibraryShowedInNoDockForAMoment_ComesBackWithItsContent()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			_ = scene.Open("a");

			EditorTab b = scene.Open("b");

			DockTestHost.Settle();

			object? content = scene.DocumentOf("b").Content;

			_ = Assert.IsInstanceOfType<IDock>(scene.DockOf("b")).VisibleDockables!.Remove(scene.DocumentOf("b"));

			scene.Factory.SetFocusedDockable(scene.RootDock, scene.DocumentOf("a"));
			DockTestHost.Settle();

			Assert.IsTrue(b.IsOpen);
			Assert.AreEqual("[a b]", scene.ShowGroups());
			Assert.AreSame(content, scene.DocumentOf("b").Content, "The tab keeps the control that the host made for it.");
			Assert.HasCount(2, scene.Created);
		});
	}

	[TestMethod]
	public async Task TheFocusMovingToAPanel_KeepsTheDocksOfTheEditorAreaAndTheFocusOfThePanel()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			EditorTab a = scene.Open("a");

			_ = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "b", documentUri: TestDocumentUris.Of("b"));

			scene.Presenter.AddPanel(
				new DockedPanel
				{
					Id = "explorer",
					Title = "Explorer",
					Content = new TextBlock(),
					Side = DockedPanelSide.Left,
				}
			);

			DockTestHost.Settle();

			IDockable split = Assert.ContainsSingle(scene.Area.VisibleDockables!);
			Tool tool = Assert.ContainsSingle(scene.Tools);

			scene.Factory.SetFocusedDockable(scene.RootDock, tool);
			DockTestHost.Settle();

			Assert.AreSame(
				split,
				Assert.ContainsSingle(scene.Area.VisibleDockables!),
				"The docks of the editor area are not replaced by a click in a panel."
			);

			Assert.AreSame(tool, scene.RootDock.FocusedDockable);
			Assert.AreEqual("[a] [b]", scene.ShowGroups());
		});
	}

	[TestMethod]
	public async Task AnotherGroupMadeActiveWhileAPanelHasTheFocus_TakesTheFocusOfTheLibrary()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			EditorTab a = scene.Open("a");

			EditorTab b = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "b", documentUri: TestDocumentUris.Of("b"));

			_ = scene.Open("c", b.Group);

			scene.Presenter.AddPanel(
				new DockedPanel
				{
					Id = "explorer",
					Title = "Explorer",
					Content = new TextBlock(),
					Side = DockedPanelSide.Left,
				}
			);

			DockTestHost.Settle();

			Tool tool = Assert.ContainsSingle(scene.Tools);

			scene.Factory.SetFocusedDockable(scene.RootDock, scene.DocumentOf("b"));
			DockTestHost.Settle();
			scene.Factory.SetFocusedDockable(scene.RootDock, tool);
			DockTestHost.Settle();

			scene.Layout.Activate(a);
			DockTestHost.Settle();

			Assert.AreSame(
				scene.DocumentOf("a"),
				scene.RootDock.FocusedDockable,
				"The editor area takes the focus from the panel for the group that became active."
			);

			Assert.AreEqual("[a] [b c]", scene.ShowGroups());
		});
	}

	[TestMethod]
	public async Task TheDocumentSelectorOfTheLibrary_IsOffWhileThePresenterLives_AndTheValueItFoundReturnsWhenItIsDisposed()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			bool before = DockSettings.SelectorEnabled;

			try
			{
				DockSettings.SelectorEnabled = true;

				await using var scene = new DockTestHost();

				Assert.IsFalse(DockSettings.SelectorEnabled);

				scene.Presenter.Dispose();

				Assert.IsTrue(DockSettings.SelectorEnabled);

				scene.Presenter.Dispose();

				Assert.IsTrue(DockSettings.SelectorEnabled, "A second disposal changes nothing.");
			}
			finally
			{
				DockSettings.SelectorEnabled = before;
			}
		});
	}

	[TestMethod]
	public async Task TheDocumentSelectorOfTheLibrary_StaysOffWhileAnyPresenterLives_AndTheLastToDisposeRestoresTheValueTheFirstFound()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			bool before = DockSettings.SelectorEnabled;

			try
			{
				DockSettings.SelectorEnabled = true;

				await using var first = new DockTestHost();
				await using var second = new DockTestHost();

				Assert.IsFalse(DockSettings.SelectorEnabled);

				first.Presenter.Dispose();

				Assert.IsFalse(DockSettings.SelectorEnabled, "The second presenter still needs the selector off.");

				first.Presenter.Dispose();

				Assert.IsFalse(DockSettings.SelectorEnabled, "A second disposal of the first presenter changes nothing.");

				second.Presenter.Dispose();

				Assert.IsTrue(DockSettings.SelectorEnabled, "The last presenter restores the value the first one found.");
			}
			finally
			{
				DockSettings.SelectorEnabled = before;
			}
		});
	}

	[TestMethod]
	public async Task ACloseThatTheLibraryAskedForAndThatFaults_IsLoggedAndTheTabStaysOpen()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			using var logger = new RecordingLogger();
			await using var scene = new DockTestHost(logger);

			_ = scene.Open("a");

			EditorTab b = scene.Open("b");

			DockTestHost.Settle();

			scene.Closer.Dispose();
			scene.Factory.CloseDockable(scene.DocumentOf("b"));

			await HeadlessTestHelpers.WaitUntilAsync(
				() =>
				{
					DockTestHost.Settle();
					return logger.HasEntryAtLeast(LogLevel.Error);
				},

				"The fault of the close was not reported."
			);

			Assert.IsTrue(b.IsOpen);
		});
	}

	[TestMethod]
	public async Task AfterDispose_TheDockStopsFollowingTheLayout()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			_ = scene.Open("a");

			DockTestHost.Settle();
			scene.Presenter.Dispose();

			_ = scene.Open("b");

			DockTestHost.Settle();

			Assert.HasCount(1, scene.Documents);
		});
	}
}
