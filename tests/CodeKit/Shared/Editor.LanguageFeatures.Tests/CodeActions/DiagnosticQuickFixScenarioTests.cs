using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Nickelony.CodeKit.Editor.Avalonia;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeActions;
using Nickelony.Testing;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using Nickelony.CodeKit.Editor.Wpf;
using Nickelony.CodeKit.LanguageFeatures.Wpf.CodeActions;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the quick fixes of a diagnostic over a real editor: that the factory serves an editor, and that a diagnostic
/// away from the caret offers its fixes in a menu of the presenter and runs the chosen one without moving the caret.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class DiagnosticQuickFixScenarioTests
{
	private static readonly Diagnostic s_diagnostic = new(DiagnosticSeverity.Warning, "Second line", new TextRange(4, 3)) { Code = "W1" };

	[TestMethod]
	public void Create_NullArguments_Throw()
	{
		using var host = new CodeActionPresenterTestHost();

		Func<WorkspaceEdit, CancellationToken, Task<bool>> execute = static (_, _) => Task.FromResult(true);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			DiagnosticQuickFixControllerFactory.Create(
				editor: null!,
				provider: host,
				documentUri: CodeActionPresenterTestHost.DocumentUri,
				applyEditAsync: execute
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			DiagnosticQuickFixControllerFactory.Create(
				editor: host.Editor.GetCodeEditor(),
				provider: null!,
				documentUri: CodeActionPresenterTestHost.DocumentUri,
				applyEditAsync: execute
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			DiagnosticQuickFixControllerFactory.Create(
				editor: host.Editor.GetCodeEditor(),
				provider: host,
				documentUri: null!,
				applyEditAsync: execute
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			DiagnosticQuickFixControllerFactory.Create(
				editor: host.Editor.GetCodeEditor(),
				provider: host,
				documentUri: CodeActionPresenterTestHost.DocumentUri,
				applyEditAsync: null!
			)
		);
	}

	[TestMethod]
	public void Create_OffTheEditorThread_ThrowsInvalidOperationException()
	{
		using var host = new CodeActionPresenterTestHost();

		Exception? failure = TestThreads.CaptureFailure(() =>
			_ = DiagnosticQuickFixControllerFactory.Create(
				editor: host.Editor.GetCodeEditor(),
				provider: host,
				documentUri: CodeActionPresenterTestHost.DocumentUri,
				applyEditAsync: static (_, _) => Task.FromResult(true)
			)
		);

		Assert.IsInstanceOfType<InvalidOperationException>(failure);
	}

	[TestMethod]
	public void DiagnosticAwayFromTheCaret_OffersItsQuickFixesInAMenuAndRunsTheChosenOne()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) =>
				Task.FromResult<IReadOnlyList<CodeAction>>([
					CodeActionPresenterTestHost.CreateItem("Trim it", isPreferred: true),
					CodeActionPresenterTestHost.CreateItem("Remove the line"),
				]),
		};

		// The arguments are positional on purpose: the editor, the document, the provider, and then the hook.
		using DiagnosticQuickFixController quickFixes = DiagnosticQuickFixControllerFactory.Create(
			host.Editor.GetCodeEditor(),
			CodeActionPresenterTestHost.DocumentUri,
			host,
			(edit, _) =>
			{
				host.Applied.Add(edit);
				return Task.FromResult(true);
			}
		);

		using CodeActionPresenter presenter = host.CreatePresenter(quickFixes.Controller);

		Assert.AreEqual(0, host.Editor.CaretOffset);

		Assert.IsTrue(Run(quickFixes.RequestAsync(s_diagnostic)));

		CodeActionRequest request = host.Requests.Single();

		Assert.AreEqual(new TextRange(4, 3), request.Range);
		Assert.AreSequenceEqual([s_diagnostic], [.. request.Diagnostics!]);
		Assert.AreSequenceEqual(["quickfix"], [.. request.Only!]);

		Assert.IsTrue(presenter.TryOpenMenu(new Point(12.0, 34.0)));

		ContextMenu menu = host.Menus[^1];

		Assert.AreEqual(2, menu.Items.Count);
		Assert.AreEqual(12.0, menu.HorizontalOffset);
		Assert.AreEqual(34.0, menu.VerticalOffset);

		((MenuItem)menu.Items[1]!).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
		DispatcherTestHelpers.PumpUntil(() => host.Applied.Count == 1);

		Assert.AreEqual(CodeActionPresenterTestHost.EditOf("Remove the line"), host.Applied.Single());
		Assert.AreEqual(0, host.Editor.CaretOffset);
	}

	[TestMethod]
	public void DiagnosticQuickFixPresenter_Hooks_FindTheFixesAndOpenTheMenuWherePopupWas()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) =>
				Task.FromResult<IReadOnlyList<CodeAction>>([
					CodeActionPresenterTestHost.CreateItem("Trim it", isPreferred: true),
					CodeActionPresenterTestHost.CreateItem("Remove the line"),
				]),
		};

		using DiagnosticQuickFixController quickFixes = DiagnosticQuickFixControllerFactory.Create(
			editor: host.Editor.GetCodeEditor(),
			provider: host,
			documentUri: CodeActionPresenterTestHost.DocumentUri,
			applyEditAsync: static (_, _) => Task.FromResult(true)
		);

		var menus = new List<ContextMenu>();

		using var presenter = new DiagnosticQuickFixPresenter(
			host.Editor.TextArea,
			quickFixes,
			menuHooks: new CodeActionMenuHooks { ConfigureMenu = menus.Add }
		);

		Assert.IsEmpty(menus);
		Assert.IsTrue(Run(presenter.Hooks.HasQuickFixesAsync(s_diagnostic, CancellationToken.None)));
		Assert.AreSequenceEqual([s_diagnostic], [.. host.Requests.Single().Diagnostics!]);

		Assert.IsTrue(presenter.Hooks.TryOpenQuickFixes(s_diagnostic, new Point(12.0, 34.0)));

		ContextMenu menu = menus.Single();

		Assert.IsTrue(menu.IsOpen);

		Assert.AreEqual(2, menu.Items.Count);
		Assert.AreEqual(12.0, menu.HorizontalOffset);
		Assert.AreEqual(34.0, menu.VerticalOffset);
		Assert.AreEqual(0, host.Editor.CaretOffset);
	}

	[TestMethod]
	public void DiagnosticQuickFixPresenter_AfterDisposal_OpensNothing()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (_, _) =>
				Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Trim it")]),
		};

		using DiagnosticQuickFixController quickFixes = DiagnosticQuickFixControllerFactory.Create(
			editor: host.Editor.GetCodeEditor(),
			provider: host,
			documentUri: CodeActionPresenterTestHost.DocumentUri,
			applyEditAsync: static (_, _) => Task.FromResult(true)
		);

		var menus = new List<ContextMenu>();

		var presenter = new DiagnosticQuickFixPresenter(
			host.Editor.TextArea,
			quickFixes,
			menuHooks: new CodeActionMenuHooks { ConfigureMenu = menus.Add }
		);

		Assert.IsTrue(Run(presenter.Hooks.HasQuickFixesAsync(s_diagnostic, CancellationToken.None)));
		Assert.IsTrue(presenter.Hooks.TryOpenQuickFixes(s_diagnostic, new Point(1.0, 2.0)));

		presenter.Dispose();

		Assert.IsFalse(menus.Single().IsOpen);
		Assert.IsFalse(presenter.Hooks.TryOpenQuickFixes(s_diagnostic, new Point(1.0, 2.0)));
		Assert.HasCount(1, menus);
	}

	[TestMethod]
	public void DiagnosticQuickFixPresenter_DefaultMenu_ReplacesItsItemsInPlaceWhenTheFixesChange()
	{
		int answers = 0;

		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = (_, _) =>
				Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem($"Fix {++answers}")]),
		};

		using DiagnosticQuickFixController quickFixes = DiagnosticQuickFixControllerFactory.Create(
			editor: host.Editor.GetCodeEditor(),
			provider: host,
			documentUri: CodeActionPresenterTestHost.DocumentUri,
			applyEditAsync: static (_, _) => Task.FromResult(true)
		);

		var menus = new List<ContextMenu>();

		using var presenter = new DiagnosticQuickFixPresenter(
			host.Editor.TextArea,
			quickFixes,
			menuHooks: new CodeActionMenuHooks { ConfigureMenu = menus.Add }
		);

		Assert.IsTrue(Run(presenter.Hooks.HasQuickFixesAsync(s_diagnostic, CancellationToken.None)));
		Assert.IsTrue(presenter.Hooks.TryOpenQuickFixes(s_diagnostic, new Point(1.0, 2.0)));

		ContextMenu menu = menus.Single();

		Assert.AreEqual("Fix 1", ((TextBlock)((MenuItem)menu.Items[0]!).Header!).Text);

		// The provider answers the same diagnostic again with other fixes: they replace the items of the open menu, which stays
		// open, because the default presentation refreshes it.
		Assert.IsTrue(Run(presenter.Hooks.HasQuickFixesAsync(s_diagnostic, CancellationToken.None)));

		Assert.IsTrue(menu.IsOpen);
		Assert.HasCount(1, menu.Items);
		Assert.AreEqual("Fix 2", ((TextBlock)((MenuItem)menu.Items[0]!).Header!).Text);
	}

	[TestMethod]
	public void DiagnosticQuickFixPresenter_NullArguments_Throw()
	{
		using var host = new CodeActionPresenterTestHost();

		using DiagnosticQuickFixController quickFixes = DiagnosticQuickFixControllerFactory.Create(
			editor: host.Editor.GetCodeEditor(),
			provider: host,
			documentUri: CodeActionPresenterTestHost.DocumentUri,
			applyEditAsync: static (_, _) => Task.FromResult(true)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new DiagnosticQuickFixPresenter(null!, quickFixes));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new DiagnosticQuickFixPresenter(host.Editor.TextArea, null!));
	}

	[TestMethod]
	public void DiagnosticAwayFromTheCaret_LeavesTheActionsOfTheCaretAlone()
	{
		using var host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (request, _) =>
				Task.FromResult<IReadOnlyList<CodeAction>>([
					CodeActionPresenterTestHost.CreateItem(request.Only is null ? "Caret action" : "Quick fix"),
				]),
		};

		using CodeActionController caret = host.CreateController();

		using DiagnosticQuickFixController quickFixes = DiagnosticQuickFixControllerFactory.Create(
			editor: host.Editor.GetCodeEditor(),
			provider: host,
			documentUri: CodeActionPresenterTestHost.DocumentUri,
			applyEditAsync: static (_, _) => Task.FromResult(true)
		);

		CodeActionPresenterTestHost.RunToCompletion(caret.RequestAsync());
		Assert.IsTrue(Run(quickFixes.RequestAsync(s_diagnostic)));

		Assert.AreEqual("Caret action", caret.Actions.Single().Title);
		Assert.AreEqual("Quick fix", quickFixes.Controller.Actions.Single().Title);
		Assert.AreSequenceEqual([1], [.. caret.GetMarkedLineNumbers()]);
		Assert.AreSequenceEqual([2], [.. quickFixes.Controller.GetMarkedLineNumbers()]);
	}

	private static bool Run(Task<bool> task)
	{
		DispatcherTestHelpers.PumpUntil(() => task.IsCompleted);
		return task.GetAwaiter().GetResult();
	}
}
