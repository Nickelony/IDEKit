#if AVALONIA
using Avalonia;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Wpf.CodeActions;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers a menu that <see cref="CodeActionPresentationOptions.MenuFactory"/> supplies in place of the themed
/// context menu.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class CodeActionPresenterMenuFactoryTests
{
	private static CodeActionPresenterTestHost CreateHost()
	{
		return new()
		{
			RequestCodeActionsAsync = static (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]),
		};
	}

	private static CodeActionPresenter CreatePresenter(CodeActionPresenterTestHost host, CodeActionController controller, RecordingMenu menu) =>
		new(host.Editor.TextArea, controller, new CodeActionPresentationOptions { MenuFactory = _ => menu });

	[TestMethod]
	public void TryOpenMenu_OpensTheReplacementMenuWithTheActionsAndTheAnchor()
	{
		using CodeActionPresenterTestHost host = CreateHost();
		using CodeActionController controller = host.CreateController();
		using var menu = new RecordingMenu();
		using CodeActionPresenter presenter = CreatePresenter(host, controller, menu);

		host.Editor.CaretOffset = 4;
		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());

		Assert.IsTrue(presenter.TryOpenMenu(2, new Point(12.0, 34.0)));
		Assert.IsTrue(presenter.IsMenuOpen);
		Assert.AreEqual(new Point(12.0, 34.0), menu.Anchor);
		Assert.AreEqual("Fix it", menu.Actions.Single().Title);
		Assert.IsEmpty(host.Menus);
	}

	[TestMethod]
	public void TheRunCallback_RunsTheChosenActionThroughTheController()
	{
		using CodeActionPresenterTestHost host = CreateHost();
		using CodeActionController controller = host.CreateController();
		using var menu = new RecordingMenu();
		using CodeActionPresenter presenter = CreatePresenter(host, controller, menu);

		host.Editor.CaretOffset = 4;
		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());

		Assert.IsTrue(presenter.TryOpenMenu(2, new Point(1.0, 1.0)));

		CodeActionPresenterTestHost.RunToCompletion(menu.Invoked!(menu.Actions[0]));

		Assert.AreEqual(CodeActionPresenterTestHost.EditOf("Fix it"), host.Applied.Single());
	}

	[TestMethod]
	public void TheRunCallback_CalledFromAnotherThread_ExecutesOnTheTextAreaThreadAndReportsTheOutcome()
	{
		using CodeActionPresenterTestHost host = CreateHost();
		using CodeActionController controller = host.CreateController();
		using var menu = new RecordingMenu();
		using CodeActionPresenter presenter = CreatePresenter(host, controller, menu);

		host.Editor.CaretOffset = 4;
		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());

		Assert.IsTrue(presenter.TryOpenMenu(2, new Point(1.0, 1.0)));

		int textAreaThread = Environment.CurrentManagedThreadId;
		CodeAction chosen = menu.Actions[0];
		Task<CodeActionRunOutcome> choice = Task.Run(() => menu.Invoked!(chosen));

		DispatcherTestHelpers.PumpUntil(() => choice.IsCompleted);

		Assert.AreEqual(CodeActionRunOutcome.Completed, choice.GetAwaiter().GetResult());
		Assert.AreEqual(CodeActionPresenterTestHost.EditOf("Fix it"), host.Applied.Single());
		Assert.AreEqual(textAreaThread, host.ApplyThreadIds.Single());
	}

	[TestMethod]
	public void CloseMenu_ClosesTheReplacementMenu()
	{
		using CodeActionPresenterTestHost host = CreateHost();
		using CodeActionController controller = host.CreateController();
		using var menu = new RecordingMenu();
		using CodeActionPresenter presenter = CreatePresenter(host, controller, menu);

		host.Editor.CaretOffset = 4;
		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());

		Assert.IsTrue(presenter.TryOpenMenu(2, new Point(1.0, 1.0)));

		presenter.CloseMenu();

		Assert.AreEqual(1, menu.CloseCount);
		Assert.IsFalse(presenter.IsMenuOpen);
	}

	[TestMethod]
	public void RequestAsync_NewSetWithRefreshOpenMenu_ShowsItInTheOpenReplacementMenuWithoutClosingIt()
	{
		using CodeActionPresenterTestHost host = CreateHost();
		using CodeActionController controller = host.CreateController();
		using var menu = new RecordingMenu();

		using var presenter = new CodeActionPresenter(
			host.Editor.TextArea,
			controller,

			new CodeActionPresentationOptions
			{
				MenuFactory = _ => menu,
				MenuOptions = CodeActionMenuOptions.Default with { RefreshOpenMenu = true },
			}
		);

		host.Editor.CaretOffset = 4;
		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		Assert.IsTrue(presenter.TryOpenMenu(2, new Point(1.0, 1.0)));

		host.RequestCodeActionsAsync = static (_, _) =>
			Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Extract")]);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());

		Assert.AreEqual(1, menu.RefreshCount);
		Assert.AreEqual(0, menu.CloseCount);
		Assert.IsTrue(presenter.IsMenuOpen);
		Assert.AreEqual("Extract", menu.Actions.Single().Title);
	}

	[TestMethod]
	public void RequestAsync_NewSetWithRefreshOpenMenu_ClosesAReplacementMenuThatCannotRefresh()
	{
		using CodeActionPresenterTestHost host = CreateHost();
		using CodeActionController controller = host.CreateController();
		using var menu = new RecordingMenu { CanRefresh = false };

		using var presenter = new CodeActionPresenter(
			host.Editor.TextArea,
			controller,

			new CodeActionPresentationOptions
			{
				MenuFactory = _ => menu,
				MenuOptions = CodeActionMenuOptions.Default with { RefreshOpenMenu = true },
			}
		);

		host.Editor.CaretOffset = 4;
		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		Assert.IsTrue(presenter.TryOpenMenu(2, new Point(1.0, 1.0)));

		host.RequestCodeActionsAsync = static (_, _) =>
			Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Extract")]);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());

		Assert.AreEqual(0, menu.RefreshCount);
		Assert.AreEqual(1, menu.CloseCount);
		Assert.IsFalse(presenter.IsMenuOpen);
	}

	[TestMethod]
	public void Dispose_DisposesTheReplacementMenu()
	{
		using CodeActionPresenterTestHost host = CreateHost();
		using CodeActionController controller = host.CreateController();
		using var menu = new RecordingMenu();

		CodeActionPresenter presenter = CreatePresenter(host, controller, menu);

		presenter.Dispose();

		Assert.IsTrue(menu.IsDisposed);
	}

	[TestMethod]
	public void Constructor_FactoryReturnsNull_Throws()
	{
		using CodeActionPresenterTestHost host = CreateHost();
		using CodeActionController controller = host.CreateController();

		var presentation = new CodeActionPresentationOptions { MenuFactory = static _ => null! };

		Assert.ThrowsExactly<InvalidOperationException>(() => new CodeActionPresenter(host.Editor.TextArea, controller, presentation));
	}

	[TestMethod]
	public void MenuFactory_Default_IsNullSoThePresenterBuildsTheThemedMenu() => Assert.IsNull(CodeActionPresentationOptions.Default.MenuFactory);

	private sealed class RecordingMenu : ICodeActionMenu
	{
		public IReadOnlyList<CodeAction> Actions { get; private set; } = [];

		public Point Anchor { get; private set; }

		public Func<CodeAction, Task<CodeActionRunOutcome>>? Invoked { get; private set; }

		public int CloseCount { get; private set; }

		public int RefreshCount { get; private set; }

		public bool CanRefresh { get; init; } = true;

		public bool IsDisposed { get; private set; }

		public bool IsOpen { get; private set; }

		public bool TryOpen(IReadOnlyList<CodeAction> actions, Point anchor, Func<CodeAction, Task<CodeActionRunOutcome>> runAsync)
		{
			Actions = actions;
			Anchor = anchor;
			Invoked = runAsync;
			IsOpen = true;

			return true;
		}

		public bool TryRefresh(IReadOnlyList<CodeAction> actions)
		{
			if (!IsOpen || !CanRefresh)
				return false;

			Actions = actions;
			RefreshCount++;

			return true;
		}

		public void Close()
		{
			CloseCount++;
			IsOpen = false;
		}

		public void Dispose() => IsDisposed = true;
	}
}
