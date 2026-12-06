#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;
using FontWeights = Avalonia.Media.FontWeight;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Wpf.CodeActions;
using FontWeights = System.Windows.FontWeights;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the code-action presenter: opening the menu
/// for the controller's actions, anchoring it, closing it when the published set goes stale, and the guards
/// of its public members. The controller coordination is covered by the controller tests, which run without an editor.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class CodeActionPresenterTests
{
	[TestMethod]
	public void TryOpenMenu_WithActions_OpensTheMenuWithTheKeyedLookAndItems()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) =>
				Task.FromResult<IReadOnlyList<CodeAction>>([
					CodeActionPresenterTestHost.CreateItem("Fix it", isPreferred: true),
					CodeActionPresenterTestHost.CreateItem("Extract expression", kind: "refactor.extract"),
				]),
		};

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());

		Assert.IsTrue(presenter.TryOpenMenu());
		Assert.IsTrue(presenter.IsMenuOpen);
		Assert.IsTrue(host.ConfigureMenuInvoked);

		ContextMenu menu = host.Menus[^1];

		Assert.AreSame(host.Editor.TextArea, menu.PlacementTarget);
		Assert.AreEqual(CodeActionMenuOptions.Default.MaxHeight, menu.MaxHeight);

		CodeActionTestHelpers.AssertMenuDismissesOnOutsideInteraction(menu);
		Assert.AreEqual(2, menu.Items.Count);

		var preferredItem = (MenuItem)menu.Items[0]!;
		var plainItem = (MenuItem)menu.Items[1]!;

		Assert.AreEqual("Fix it", ((TextBlock)preferredItem.Header!).Text);
		Assert.AreEqual(FontWeights.Bold, ((TextBlock)preferredItem.Header!).FontWeight);
		Assert.AreEqual("Extract expression", ((TextBlock)plainItem.Header!).Text);
		Assert.AreEqual(FontWeights.Normal, ((TextBlock)plainItem.Header!).FontWeight);

		presenter.CloseMenu();

		Assert.IsFalse(presenter.IsMenuOpen);
	}

	[TestMethod]
	public void OpenMenuAsync_RequestsTheActionsFirst_AndOpensTheMenuAtTheIndicator()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) =>
				Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]),
		};

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		Assert.IsFalse(controller.HasActions);

		Assert.IsTrue(Run(presenter.OpenMenuAsync()));
		Assert.IsNotEmpty(host.Requests);
		Assert.IsTrue(presenter.IsMenuOpen);

		presenter.CloseMenu();
	}

	[TestMethod]
	public void OpenMenuAsync_TokenCanceledWhileTheRequestRuns_OpensNothing()
	{
		using var cancellation = new CancellationTokenSource();

		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = (_, _) =>
			{
				// The token is canceled after the controller read it and before the presenter opens the menu.
				cancellation.Cancel();

				return Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]);
			},
		};

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		Task<bool> opened = presenter.OpenMenuAsync(cancellation.Token);

		DispatcherTestHelpers.PumpUntil(() => opened.IsCompleted);

		Assert.IsTrue(opened.IsCanceled);
		Assert.IsFalse(presenter.IsMenuOpen);
		Assert.IsEmpty(host.Menus);
	}

	[TestMethod]
	public void OpenMenuAsync_WithoutActions_OpensNothing()
	{
		using var host = new CodeActionPresenterTestHost();

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		Assert.IsFalse(Run(presenter.OpenMenuAsync()));
		Assert.IsNotEmpty(host.Requests);
		Assert.IsFalse(presenter.IsMenuOpen);
	}

	[TestMethod]
	public void OpenMenuAsync_ForACanceledToken_EndsCanceledAndOpensNothing()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) =>
				Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]),
		};

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);
		using var cancellation = new CancellationTokenSource();

		cancellation.Cancel();

		Task<bool> opened = presenter.OpenMenuAsync(cancellation.Token);

		DispatcherTestHelpers.PumpUntil(() => opened.IsCompleted);

		Assert.IsTrue(opened.IsCanceled);
		Assert.IsFalse(presenter.IsMenuOpen);
	}

	[TestMethod]
	public void OpenMenuAsync_AfterDisposal_ReturnsFalseAndOpensNothing()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) =>
				Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]),
		};

		using CodeActionController controller = host.CreateController();
		CodeActionPresenter presenter = host.CreatePresenter(controller);

		presenter.Dispose();

		Assert.IsFalse(Run(presenter.OpenMenuAsync()));
		Assert.IsEmpty(host.Menus);
	}

	[TestMethod]
	public void TryOpenMenu_AfterTheMenuHookThrew_OpensTheMenuWithOnlyTheItemsOfThatOpen()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) =>
				Task.FromResult<IReadOnlyList<CodeAction>>([
					CodeActionPresenterTestHost.CreateItem("Fix it"),
					CodeActionPresenterTestHost.CreateItem("Extract expression", kind: "refactor.extract"),
				]),
		};

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());

		host.ConfigureMenu = static _ => throw new InvalidOperationException("The host menu hook failed.");

		Assert.Throws<InvalidOperationException>(() => presenter.TryOpenMenu());

		// The failed open left no menu tracked, so its items must not stay and double the next menu.
		host.ConfigureMenu = null;

		Assert.IsTrue(presenter.TryOpenMenu());
		Assert.AreEqual(2, host.Menus[^1].Items.Count);

		presenter.CloseMenu();
	}

	[TestMethod]
	public void TryOpenMenu_NamesEachItemByItsTitleForAutomation()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) =>
				Task.FromResult<IReadOnlyList<CodeAction>>([
					CodeActionPresenterTestHost.CreateItem("Fix it", isPreferred: true),
					CodeActionPresenterTestHost.CreateItem("Rename my_variable"),
				]),
		};

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		Assert.IsTrue(presenter.TryOpenMenu());

		ContextMenu menu = host.Menus[^1];

		// A title is text, not a caption with an access key, so an underscore in it stays.
		Assert.AreEqual("Fix it", CodeActionTestHelpers.GetItemAutomationName((MenuItem)menu.Items[0]!));
		Assert.AreEqual("Rename my_variable", CodeActionTestHelpers.GetItemAutomationName((MenuItem)menu.Items[1]!));
	}

	[TestMethod]
	public void MenuItemClick_ReportsTheOutcomeToTheActionRunHook_OnTheTextAreaThread()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]),
		};

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		Assert.IsTrue(presenter.TryOpenMenu());

		((MenuItem)host.Menus[^1].Items[0]!).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
		DispatcherTestHelpers.PumpUntil(() => host.ActionRuns.Count == 1);

		(CodeAction action, CodeActionRunOutcome outcome, int threadId) = host.ActionRuns[0];

		Assert.AreEqual("Fix it", action.Title);
		Assert.AreEqual(CodeActionRunOutcome.Completed, outcome);
		Assert.AreEqual(Environment.CurrentManagedThreadId, threadId);
	}

	[TestMethod]
	public void MenuItemClick_ARefusedEdit_ReportsEditRefusedToTheActionRunHook()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]),
			ApplyEditAsync = static _ => Task.FromResult(false),
		};

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		Assert.IsTrue(presenter.TryOpenMenu());

		((MenuItem)host.Menus[^1].Items[0]!).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
		DispatcherTestHelpers.PumpUntil(() => host.ActionRuns.Count == 1);

		Assert.AreEqual(CodeActionRunOutcome.EditRefused, host.ActionRuns[0].Outcome);
	}

	[TestMethod]
	public void MenuItemClick_AfterThePresenterWasDisposed_DoesNotCallTheActionRunHook()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]),
		};

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		Assert.IsTrue(presenter.TryOpenMenu());

		var menuItem = (MenuItem)host.Menus[^1].Items[0]!;

		presenter.Dispose();
		menuItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

		// A disposed presenter runs nothing, and its menu has nothing to tell the host.
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsEmpty(host.ActionRuns);
		Assert.IsEmpty(host.Applied);
	}

	[TestMethod]
	public void MenuItemClick_InvokesTheApplyEditHookWithTheEditOfTheItem()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]),
		};

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		Assert.IsTrue(presenter.TryOpenMenu());

		var menuItem = (MenuItem)host.Menus[^1].Items[0]!;

		menuItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

		Assert.HasCount(1, host.Applied);
		Assert.AreEqual(CodeActionPresenterTestHost.EditOf("Fix it"), host.Applied[0]);
	}

	[TestMethod]
	public void TryOpenMenu_WithAnActionThatHasChildren_ShowsASubmenuWhoseItemsRunTheirActions()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = (_, _) =>
				Task.FromResult<IReadOnlyList<CodeAction>>([
					new CodeAction("Suppress or configure issues")
					{
						Children =
						[
							new CodeAction("Suppress CS0168") { Children = [CodeActionPresenterTestHost.CreateItem("in Source")] },
							CodeActionPresenterTestHost.CreateItem("Configure severity"),
						],
					},
				]),
		};

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		Assert.IsTrue(presenter.TryOpenMenu());

		var root = (MenuItem)host.Menus[^1].Items[0]!;

		Assert.AreEqual(2, root.Items.Count);
		Assert.AreEqual("Suppress or configure issues", CodeActionTestHelpers.GetItemAutomationName(root));

		var group = (MenuItem)root.Items[0]!;
		var leaf = (MenuItem)group.Items[0]!;

		Assert.AreEqual("Suppress CS0168", CodeActionTestHelpers.GetItemAutomationName(group));
		Assert.AreEqual("in Source", CodeActionTestHelpers.GetItemAutomationName(leaf));

		// Choosing a submenu opens it and runs nothing; only the item without children runs its action.
		root.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
		group.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

		Assert.IsEmpty(host.Applied);
		Assert.IsEmpty(host.ActionRuns);

		leaf.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

		Assert.AreEqual(CodeActionPresenterTestHost.EditOf("in Source"), Assert.ContainsSingle(host.Applied));

		DispatcherTestHelpers.PumpUntil(() => host.ActionRuns.Count == 1);

		Assert.AreEqual("in Source", host.ActionRuns[0].Action.Title);
	}

	[TestMethod]
	public void MenuItemClick_ThrowingApplyEditHook_IsContainedAndLogged()
	{
		var logger = new RecordingLogger();

		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]),
			ApplyEditAsync = static _ => throw new InvalidOperationException("Execute failed."),
		};

		using CodeActionController controller = host.CreateController(logger: logger);
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		Assert.IsTrue(presenter.TryOpenMenu());

		// Invoke the action through the real menu item so the execute pipeline runs.
		var menuItem = (MenuItem)host.Menus[^1].Items[0]!;

		menuItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, menuItem));

		DispatcherTestHelpers.PumpUntil(() => logger.Entries.Count > 0);

		Assert.HasCount(1, host.Applied);
		Assert.AreEqual(1031, logger.Entries[^1].EventId.Id);
	}

	[TestMethod]
	public void TryOpenMenu_Twice_ReplacesTheOpenMenu()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]),
		};

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());

		Assert.IsTrue(presenter.TryOpenMenu());
		Assert.IsTrue(presenter.TryOpenMenu());

		Assert.HasCount(2, host.Menus);
		Assert.IsFalse(host.Menus[0].IsOpen);
		Assert.IsTrue(host.Menus[1].IsOpen);
		Assert.IsTrue(presenter.IsMenuOpen);
	}

	[TestMethod]
	public void TryOpenMenu_WithoutActions_ReturnsFalse()
	{
		using var host = new CodeActionPresenterTestHost();

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		Assert.IsFalse(presenter.TryOpenMenu());
		Assert.IsFalse(presenter.IsMenuOpen);
	}

	[TestMethod]
	public void TryOpenMenu_EditorNotConnectedToPresentationSource_ReturnsFalse()
	{
		var editor = TestHost.CreateEditor("one");

		using CodeActionController controller = CodeActionPresenterTestHost.CreateUnhostedController(
			editor,
			static (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")])
		);

		using var presenter = new CodeActionPresenter(editor.TextArea, controller, CodeActionPresenterTestHost.CreatePresentation());

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		Assert.IsTrue(controller.HasActions);

		Assert.IsFalse(presenter.TryOpenMenu());
		Assert.IsFalse(presenter.IsMenuOpen);
	}

	[TestMethod]
	public void TryOpenMenuAtAnchor_EditorNotConnectedToPresentationSource_ReturnsFalse()
	{
		var editor = TestHost.CreateEditor("one");

		using CodeActionController controller = CodeActionPresenterTestHost.CreateUnhostedController(
			editor,
			static (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")])
		);

		using var presenter = new CodeActionPresenter(editor.TextArea, controller, CodeActionPresenterTestHost.CreatePresentation());

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		Assert.IsTrue(controller.HasActions);

		Assert.IsFalse(presenter.TryOpenMenu(1, new Point(0.0, 0.0)));
		Assert.IsFalse(presenter.IsMenuOpen);
	}

	[TestMethod]
	public void TryOpenMenuAtAnchor_IndicatorLine_OpensTheMenuAtTheAnchor()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]),
		};

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());

		var anchor = new Point(12.0, 34.0);

		Assert.IsTrue(presenter.TryOpenMenu(1, anchor));
		Assert.IsTrue(presenter.IsMenuOpen);

		ContextMenu menu = host.Menus[^1];

		Assert.AreSame(host.Editor.TextArea, menu.PlacementTarget);
		CodeActionTestHelpers.AssertMenuPlacedAtAnchor(menu);

		Assert.AreEqual(12.0, menu.HorizontalOffset);
		Assert.AreEqual(34.0, menu.VerticalOffset);
	}

	[TestMethod]
	public void TryOpenMenuAtPoint_WithActions_OpensTheMenuAtThePointWhateverLineTheActionsBelongTo()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]),
		};

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		host.Editor.CaretOffset = 4;
		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());

		Assert.IsTrue(presenter.TryOpenMenu(new Point(12.0, 34.0)));

		ContextMenu menu = host.Menus[^1];

		Assert.AreEqual(12.0, menu.HorizontalOffset);
		Assert.AreEqual(34.0, menu.VerticalOffset);
	}

	[TestMethod]
	public void TryOpenMenuAtPoint_WithoutActions_ReturnsFalse()
	{
		using var host = new CodeActionPresenterTestHost();
		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		Assert.IsFalse(presenter.TryOpenMenu(new Point(1.0, 1.0)));
		Assert.IsFalse(presenter.IsMenuOpen);
	}

	[TestMethod]
	public void TryOpenMenuAtAnchor_LineWithoutIndicator_ReturnsFalse()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]),
		};

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		Assert.IsTrue(controller.HasActions);

		// The caret is on line 1, so the indicator belongs to line 1; a host anchor for line 2 is stale.
		Assert.IsFalse(presenter.TryOpenMenu(2, new Point(0.0, 0.0)));
		Assert.IsFalse(presenter.IsMenuOpen);
	}

	[TestMethod]
	public void TryOpenMenu_WithConfigureMenuItemHook_ConfiguresEveryCreatedItem()
	{
		using var host = new CodeActionPresenterTestHost();
		host.ConfigureMenuItem = static (menuItem, item) => CodeActionTestHelpers.SetItemTooltip(menuItem, item.Title);

		host.RequestCodeActionsAsync = static (_, _) =>
			Task.FromResult<IReadOnlyList<CodeAction>>([
				CodeActionPresenterTestHost.CreateItem("Fix it", isPreferred: true),
				CodeActionPresenterTestHost.CreateItem("Extract expression"),
			]);

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		Assert.IsTrue(presenter.TryOpenMenu());

		ContextMenu menu = host.Menus[^1];

		Assert.IsTrue(host.ConfigureMenuItemInvoked);
		Assert.AreEqual(2, menu.Items.Count);
		Assert.AreEqual("Fix it", CodeActionTestHelpers.GetItemTooltip((MenuItem)menu.Items[0]!));
		Assert.AreEqual("Extract expression", CodeActionTestHelpers.GetItemTooltip((MenuItem)menu.Items[1]!));
	}

	[TestMethod]
	public void TryOpenMenu_CustomAnchorOptions_MoveTheMenuByTheConfiguredDelta()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]),
		};

		using CodeActionController controller = host.CreateController();

		Point baselineAnchor;

		using (CodeActionPresenter baseline = host.CreatePresenter(controller))
		{
			CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
			Assert.IsTrue(baseline.TryOpenMenu());

			ContextMenu baselineMenu = host.Menus[^1];
			baselineAnchor = new Point(baselineMenu.HorizontalOffset, baselineMenu.VerticalOffset);
		}

		CodeActionMenuOptions menuOptions = CodeActionMenuOptions.Default with { AnchorHorizontalOffset = 12.0, CaretAnchorVerticalOffset = 7.0 };

		using CodeActionPresenter presenter = host.CreatePresenter(controller, menuOptions);

		Assert.IsTrue(presenter.TryOpenMenu());

		ContextMenu menu = host.Menus[^1];

		// The configured offsets move the menu by the delta to the defaults, independent of the layout math
		// that produced the baseline position.
		Assert.AreEqual(baselineAnchor.X + 10.0, menu.HorizontalOffset, 1e-6);
		Assert.AreEqual(baselineAnchor.Y + 5.0, menu.VerticalOffset, 1e-6);
	}

	[TestMethod]
	public void ExternalMenuClose_UntracksTheMenuAndAllowsReopening()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]),
		};

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());

		Assert.IsTrue(presenter.TryOpenMenu());
		Assert.IsTrue(presenter.IsMenuOpen);

		// The menu closes itself (Escape, focus loss, or a click elsewhere) without the presenter asking.
		CodeActionTestHelpers.CloseFromOutside(host.Menus[^1]);

		// The external close reaches the presenter through the menu's Closed event.
		DispatcherTestHelpers.PumpUntil(() => !presenter.IsMenuOpen);

		// The presenter untracked the closed menu, so the next open opens a fresh one.
		Assert.IsTrue(presenter.TryOpenMenu());
		Assert.IsTrue(presenter.IsMenuOpen);
	}

	[TestMethod]
	public void CloseMenu_RestoresTheFocusTheEditorHadBeforeTheMenuOpened()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]),
		};

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());

		host.Editor.Focus();

		Assert.IsTrue(presenter.TryOpenMenu());
		Assert.IsTrue(presenter.IsMenuOpen);

		presenter.CloseMenu();

		Assert.IsFalse(presenter.IsMenuOpen);

		// The editor keeps working after the menu closes: keyboard focus returned to the element that had it
		// before the menu opened.
		Assert.IsTrue(host.Editor.IsKeyboardFocusWithin);
	}

	[TestMethod]
	public void ContextChange_ToDifferentLine_ClosesTheOpenMenu()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]),
		};

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		Assert.IsTrue(presenter.TryOpenMenu());

		ContextMenu menu = host.Menus[^1];

		// The caret moves to a line without actions; clearing the state must not leave an open menu whose
		// items belong to the previous line.
		host.Editor.CaretOffset = 4;

		Assert.IsFalse(controller.HasActions);
		Assert.IsFalse(presenter.IsMenuOpen);
		Assert.IsFalse(menu.IsOpen);
	}

	[TestMethod]
	public void RequestAsync_ReplacedActions_ClosesTheOpenMenu()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]),
		};

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		Assert.IsTrue(presenter.TryOpenMenu());

		ContextMenu menu = host.Menus[^1];
		CodeAction replacement = CodeActionPresenterTestHost.CreateItem("Extract expression");

		host.RequestCodeActionsAsync = (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([replacement]);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());

		// The published snapshot was replaced, so the menu that presented the previous snapshot closes and
		// only the new items stay available.
		Assert.IsFalse(presenter.IsMenuOpen);
		Assert.IsFalse(menu.IsOpen);
		Assert.AreSame(replacement, controller.Actions[0]);
	}

	[TestMethod]
	public void RequestAsync_ReplacedActionsWithRefreshOpenMenu_ReplacesTheItemsOfTheOpenMenuInPlace()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]),
		};

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller, CodeActionMenuOptions.Default with { RefreshOpenMenu = true });

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		Assert.IsTrue(presenter.TryOpenMenu());

		ContextMenu openMenu = host.Menus[^1];
		var openOffsets = new Point(openMenu.HorizontalOffset, openMenu.VerticalOffset);
		CodeAction replacement = CodeActionPresenterTestHost.CreateItem("Extract expression");

		host.RequestCodeActionsAsync = (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([replacement]);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());

		Assert.IsTrue(presenter.IsMenuOpen);
		Assert.HasCount(1, host.Menus);
		Assert.AreEqual(1, openMenu.Items.Count);
		Assert.AreEqual("Extract expression", ((TextBlock)((MenuItem)openMenu.Items[0]!).Header!).Text);
		Assert.AreEqual(openOffsets, new Point(openMenu.HorizontalOffset, openMenu.VerticalOffset));
		Assert.AreSame(replacement, controller.Actions[0]);
	}

	[TestMethod]
	public void RequestAsync_ReplacedActionsWithRefreshOpenMenu_RunsTheNewActionWhenItsItemIsClicked()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]),
		};

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller, CodeActionMenuOptions.Default with { RefreshOpenMenu = true });

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		Assert.IsTrue(presenter.TryOpenMenu());

		CodeAction replacement = CodeActionPresenterTestHost.CreateItem("Extract expression");

		host.RequestCodeActionsAsync = (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([replacement]);
		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());

		((MenuItem)host.Menus[^1].Items[0]!).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
		DispatcherTestHelpers.PumpUntil(() => host.Applied.Count == 1);

		Assert.AreSame(replacement.Edit, host.Applied[0]);
	}

	[TestMethod]
	public void RequestAsync_ReplacedActionsWithRefreshOpenMenu_MovesNoKeyboardFocusToTheEditorAndKeepsItInTheMenu()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) =>
				Task.FromResult<IReadOnlyList<CodeAction>>([
					CodeActionPresenterTestHost.CreateItem("Fix it"),
					CodeActionPresenterTestHost.CreateItem("Extract expression"),
				]),
		};

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller, CodeActionMenuOptions.Default with { RefreshOpenMenu = true });

		TestWindowActivation.Activate(host.HostWindow);
		host.Editor.TextArea.Focus();

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		Assert.IsTrue(presenter.TryOpenMenu());

		ContextMenu menu = host.Menus[^1];

		DispatcherTestHelpers.PumpUntilIdle();
		CodeActionTestHelpers.FocusItem((MenuItem)menu.Items[1]!);

		Func<int> editorFocusGains = CodeActionTestHelpers.CountEditorFocusGains(host.Editor);

		host.RequestCodeActionsAsync = static (_, _) =>
			Task.FromResult<IReadOnlyList<CodeAction>>([
				CodeActionPresenterTestHost.CreateItem("Inline variable"),
				CodeActionPresenterTestHost.CreateItem("Extract expression"),
			]);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsTrue(presenter.IsMenuOpen);
		Assert.AreEqual(0, editorFocusGains());
		Assert.AreEqual("Extract expression", CodeActionTestHelpers.FocusedItemTitle(menu));
	}

	[TestMethod]
	public void RequestAsync_ReplacedActionsWithRefreshOpenMenu_KeepsTheHighlightedActionByItsTitle()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) =>
				Task.FromResult<IReadOnlyList<CodeAction>>([
					CodeActionPresenterTestHost.CreateItem("Fix it"),
					CodeActionPresenterTestHost.CreateItem("Extract expression"),
					CodeActionPresenterTestHost.CreateItem("Inline variable"),
				]),
		};

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller, CodeActionMenuOptions.Default with { RefreshOpenMenu = true });

		TestWindowActivation.Activate(host.HostWindow);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		Assert.IsTrue(presenter.TryOpenMenu());

		ContextMenu menu = host.Menus[^1];

		DispatcherTestHelpers.PumpUntilIdle();
		CodeActionTestHelpers.FocusItem((MenuItem)menu.Items[2]!);

		Assert.AreEqual("Inline variable", CodeActionTestHelpers.FocusedItemTitle(menu));

		host.RequestCodeActionsAsync = static (_, _) =>
			Task.FromResult<IReadOnlyList<CodeAction>>([
				CodeActionPresenterTestHost.CreateItem("Move to file"),
				CodeActionPresenterTestHost.CreateItem("Inline variable"),
				CodeActionPresenterTestHost.CreateItem("Fix it"),
			]);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual("Inline variable", CodeActionTestHelpers.FocusedItemTitle(menu));
	}

	[TestMethod]
	public void RequestAsync_ReplacedActionsWithRefreshOpenMenu_FocusesTheFirstItemWhenItsTitleIsGone()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) =>
				Task.FromResult<IReadOnlyList<CodeAction>>([
					CodeActionPresenterTestHost.CreateItem("Fix it"),
					CodeActionPresenterTestHost.CreateItem("Extract expression"),
				]),
		};

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller, CodeActionMenuOptions.Default with { RefreshOpenMenu = true });

		TestWindowActivation.Activate(host.HostWindow);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		Assert.IsTrue(presenter.TryOpenMenu());

		ContextMenu menu = host.Menus[^1];

		DispatcherTestHelpers.PumpUntilIdle();
		CodeActionTestHelpers.FocusItem((MenuItem)menu.Items[1]!);

		host.RequestCodeActionsAsync = static (_, _) =>
			Task.FromResult<IReadOnlyList<CodeAction>>([
				CodeActionPresenterTestHost.CreateItem("Move to file"),
				CodeActionPresenterTestHost.CreateItem("Inline variable"),
			]);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual("Move to file", CodeActionTestHelpers.FocusedItemTitle(menu));
	}

	[TestMethod]
	public void RequestAsync_ReplacedActionsWithRefreshOpenMenu_KeepsTheItemsThatTheMenuHookAdded()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]),
			ConfigureMenu = static menu => menu.Items.Add(new MenuItem { Header = "Settings" }),
		};

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller, CodeActionMenuOptions.Default with { RefreshOpenMenu = true });

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		Assert.IsTrue(presenter.TryOpenMenu());

		host.RequestCodeActionsAsync = static (_, _) =>
			Task.FromResult<IReadOnlyList<CodeAction>>([
				CodeActionPresenterTestHost.CreateItem("Extract expression"),
				CodeActionPresenterTestHost.CreateItem("Inline variable"),
			]);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());

		ContextMenu menu = host.Menus[^1];

		Assert.AreEqual(3, menu.Items.Count);
		Assert.AreEqual("Extract expression", ((TextBlock)((MenuItem)menu.Items[0]!).Header!).Text);
		Assert.AreEqual("Inline variable", ((TextBlock)((MenuItem)menu.Items[1]!).Header!).Text);
		Assert.AreEqual("Settings", ((MenuItem)menu.Items[2]!).Header);
	}

	[TestMethod]
	public void RequestAsync_EmptyResultWithRefreshOpenMenu_StillClosesTheOpenMenu()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]),
		};

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller, CodeActionMenuOptions.Default with { RefreshOpenMenu = true });

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		Assert.IsTrue(presenter.TryOpenMenu());

		host.RequestCodeActionsAsync = static (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([]);
		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());

		Assert.IsFalse(presenter.IsMenuOpen);
	}

	[TestMethod]
	public void RequestAsync_EmptyResult_ClosesTheOpenMenu()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]),
		};

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		Assert.IsTrue(presenter.TryOpenMenu());

		ContextMenu menu = host.Menus[^1];

		host.RequestCodeActionsAsync = static (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([]);
		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());

		Assert.IsFalse(controller.HasActions);
		Assert.IsFalse(presenter.IsMenuOpen);
		Assert.IsFalse(menu.IsOpen);
	}

	[TestMethod]
	public void Changed_HandlerThatReopenedTheMenuWithTheNewActions_KeepsTheReopenedMenu()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]),
		};

		using CodeActionController controller = host.CreateController();

		CodeActionPresenter? presenter = null;

		// This handler subscribes before the presenter does, so it runs first: it reopens the menu with the set the controller published.
		controller.Changed += (_, _) => presenter?.TryOpenMenu();

		presenter = host.CreatePresenter(controller);

		using (presenter)
		{
			CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());

			Assert.IsTrue(presenter.IsMenuOpen);

			ContextMenu firstMenu = host.Menus[^1];

			// A second publish replaces the set; the earlier handler reopens the menu for it, and the presenter must keep that menu open.
			host.RequestCodeActionsAsync = static (_, _) =>
				Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it again")]);

			CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());

			Assert.IsTrue(presenter.IsMenuOpen);
			Assert.HasCount(2, host.Menus);
			Assert.IsFalse(firstMenu.IsOpen);
			Assert.IsTrue(host.Menus[^1].IsOpen);
		}
	}

	[TestMethod]
	public void ControllerDisposal_WhenMenuOpen_ClosesTheMenuAndOpensNoneAfterwards()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]),
		};

		CodeActionController controller = host.CreateController();

		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		Assert.IsTrue(presenter.TryOpenMenu());

		controller.Dispose();

		Assert.IsFalse(presenter.IsMenuOpen);
		Assert.IsFalse(presenter.TryOpenMenu());
	}

	[TestMethod]
	public void ControllerDisposalOnAnotherThread_WhenMenuOpen_PostsTheCloseToTheTextAreaThread()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]),
		};

		CodeActionController controller = host.CreateController();

		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		Assert.IsTrue(presenter.TryOpenMenu());

		// The disposal raises the controller's change notification on the worker thread, which must not touch the menu from there.
		var thread = new Thread(controller.Dispose);

		thread.Start();
		thread.Join();

		DispatcherTestHelpers.PumpUntil(() => !presenter.IsMenuOpen);

		Assert.IsFalse(presenter.IsMenuOpen);
	}

	[TestMethod]
	public void Dispose_WhenMenuOpen_ClosesTheMenuAndLeavesTheControllerRunning()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]),
		};

		using CodeActionController controller = host.CreateController();

		CodeActionPresenter presenter = host.CreatePresenter(controller);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		Assert.IsTrue(presenter.TryOpenMenu());

		presenter.Dispose();

		Assert.IsFalse(presenter.IsMenuOpen);
		Assert.IsFalse(presenter.TryOpenMenu());
		Assert.IsFalse(presenter.TryOpenMenu(1, new Point(0.0, 0.0)));

		// The presenter does not own the controller: the controller keeps its actions and keeps working.
		Assert.IsTrue(controller.HasActions);

		host.RequestCodeActionsAsync = static (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([]);
		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());

		Assert.IsFalse(controller.HasActions);
	}

	[TestMethod]
	public void PublicOperations_AfterDisposal_ReturnSafeDefaultsAndDoNotThrow()
	{
		using var host = new CodeActionPresenterTestHost();

		using CodeActionController controller = host.CreateController();

		CodeActionPresenter presenter = host.CreatePresenter(controller);

		presenter.Dispose();

		presenter.CloseMenu();
		presenter.Dispose();

		Assert.IsFalse(presenter.IsMenuOpen);
		Assert.IsFalse(presenter.TryOpenMenu());
		Assert.IsFalse(presenter.TryOpenMenu(1, new Point(0.0, 0.0)));
	}

	[TestMethod]
	public void PublicOperations_FromAnotherThreadAfterDisposal_AreQuietNoOps()
	{
		using var host = new CodeActionPresenterTestHost();

		using CodeActionController controller = host.CreateController();

		CodeActionPresenter presenter = host.CreatePresenter(controller);

		presenter.Dispose();

		Exception? failure = null;

		bool opened = true;
		bool openedAtAnchor = true;

		var thread = new Thread(() =>
		{
			try
			{
				opened = presenter.TryOpenMenu();
				openedAtAnchor = presenter.TryOpenMenu(1, new Point(0.0, 0.0));

				presenter.CloseMenu();
				presenter.Dispose();
			}
			catch (Exception exception)
			{
				failure = exception;
			}
		});

		thread.Start();
		thread.Join();

		// After disposal every open member returns before the thread check, so the calls are safe from any thread.
		Assert.IsNull(failure);
		Assert.IsFalse(opened);
		Assert.IsFalse(openedAtAnchor);
	}

	[TestMethod]
	public void TryOpenMenu_MenuHookThatDisposesTheController_LeavesNoMenuOpen()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]),
		};

		CodeActionController controller = host.CreateController();

		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());

		// The hook runs while the menu opens, before the presenter tracks the menu, so the change notification of the disposal finds nothing to close.
		host.ConfigureMenu = _ => controller.Dispose();

		Assert.IsFalse(presenter.TryOpenMenu());
		Assert.IsFalse(presenter.IsMenuOpen);
		Assert.IsFalse(host.Menus[^1].IsOpen);
	}

	[TestMethod]
	public void Constructor_NullArguments_ThrowArgumentNullException()
	{
		using var host = new CodeActionPresenterTestHost();

		using CodeActionController controller = host.CreateController();

		var textArea = host.Editor.TextArea;

		CodeActionPresentationOptions presentation = CodeActionPresenterTestHost.CreatePresentation();

		ArgumentNullException textAreaFailure = Assert.ThrowsExactly<ArgumentNullException>(() =>
			new CodeActionPresenter(textArea: null!, controller, presentation)
		);

		ArgumentNullException controllerFailure = Assert.ThrowsExactly<ArgumentNullException>(() =>
			new CodeActionPresenter(textArea, controller: null!, presentation)
		);

		// Each guard names its own parameter, so a missing argument is not reported by a collaborator that happens to reject it later.
		Assert.AreEqual("textArea", textAreaFailure.ParamName);
		Assert.AreEqual("controller", controllerFailure.ParamName);
	}

	[TestMethod]
	public void Constructor_WithoutPresentation_CreatesAPresenterWithNoOpenMenu()
	{
		using var host = new CodeActionPresenterTestHost();

		using CodeActionController controller = host.CreateController();
		using var presenter = new CodeActionPresenter(host.Editor.TextArea, controller);

		Assert.IsFalse(presenter.IsMenuOpen);
	}

	[TestMethod]
	public void Constructor_OffTheTextAreaThread_ThrowsInvalidOperationException()
	{
		using var host = new CodeActionPresenterTestHost();

		using CodeActionController controller = host.CreateController();

		var textArea = host.Editor.TextArea;

		CodeActionPresentationOptions presentation = CodeActionPresenterTestHost.CreatePresentation();

		Exception? failure = null;

		var thread = new Thread(() =>
		{
			try
			{
				new CodeActionPresenter(textArea, controller, presentation).Dispose();
			}
			catch (Exception exception)
			{
				failure = exception;
			}
		});

		thread.Start();
		thread.Join();

		Assert.IsInstanceOfType<InvalidOperationException>(failure);
	}

	[TestMethod]
	public void InteractiveMembers_OffTheTextAreaThread_ThrowInvalidOperationException()
	{
		using var host = new CodeActionPresenterTestHost();

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		Exception? openFailure = null;
		Exception? anchoredFailure = null;
		Exception? closeFailure = null;

		var thread = new Thread(() =>
		{
			try
			{
				_ = presenter.TryOpenMenu();
			}
			catch (Exception exception)
			{
				openFailure = exception;
			}

			try
			{
				_ = presenter.TryOpenMenu(1, new Point(0.0, 0.0));
			}
			catch (Exception exception)
			{
				anchoredFailure = exception;
			}

			try
			{
				presenter.CloseMenu();
			}
			catch (Exception exception)
			{
				closeFailure = exception;
			}
		});

		thread.Start();
		thread.Join();

		Assert.IsInstanceOfType<InvalidOperationException>(openFailure);
		Assert.IsInstanceOfType<InvalidOperationException>(anchoredFailure);
		Assert.IsInstanceOfType<InvalidOperationException>(closeFailure);
	}

	private static bool Run(Task<bool> task)
	{
		DispatcherTestHelpers.PumpUntil(() => task.IsCompleted);
		return task.GetAwaiter().GetResult();
	}
}
