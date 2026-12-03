using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Controllers.StickyScroll;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.LanguageFeatures.SignatureHelp;
using Nickelony.CodeKit.Text;
#if AVALONIA
using Avalonia.Automation;
using Avalonia.Controls;
using AvaloniaEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Breadcrumbs;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Hover;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.SignatureHelp;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.StickyScroll;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.AutomationTestHelpers;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionTestHelpers;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionPresenterTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows.Automation;
using System.Windows.Controls;
using ICSharpCode.AvalonEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Breadcrumbs;
using Nickelony.CodeKit.LanguageFeatures.Wpf.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Hover;
using Nickelony.CodeKit.LanguageFeatures.Wpf.SignatureHelp;
using Nickelony.CodeKit.LanguageFeatures.Wpf.StickyScroll;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.AutomationTestHelpers;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionTestHelpers;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionPresenterTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers what each editor popup and bar reports to assistive technology through the automation API of the engine:
/// a name and a role that a screen reader announces, and the text or the items below them.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class AutomationIdentityTests
{
	[TestMethod]
	public void FeaturePopupChrome_IsATooltipNamedByTheTextItShows()
	{
		var chrome = new FeaturePopupChrome { Content = new TextBlock { Text = "A hover about the symbol." } };

		using (TestHost.ShowInHostWindow(chrome))
		{
			Assert.AreEqual("ToolTip", RoleOf(chrome));
			Assert.AreEqual("A hover about the symbol.", NameOf(chrome));

			Assert.Contains("A hover about the symbol.", NamesBelow(PeerOf(chrome)));
		}
	}

	[TestMethod]
	public void FeaturePopupChrome_NamedByTheHost_ReportsThatName()
	{
		var chrome = new FeaturePopupChrome { Content = new TextBlock { Text = "A hover about the symbol." } };

		AutomationProperties.SetName(chrome, "Documentation");

		using (TestHost.ShowInHostWindow(chrome))
			Assert.AreEqual("Documentation", NameOf(chrome));
	}

	[TestMethod]
	public void HoverPopup_ReportsTheTextOfTheHover()
	{
		using var host = new PopupTestHost("first line");

		using var presenter = new HoverPresenter(host.Editor.TextArea, static (_, _) => new TextBlock { Text = "Hover text of the symbol." });

		presenter.Show(new HoverInformation("hover"), null, 0);

		Assert.AreEqual("ToolTip", RoleOf(presenter.Popup.Chrome));
		Assert.AreEqual("Hover text of the symbol.", NameOf(presenter.Popup.Chrome));
	}

	[TestMethod]
	public void SignatureHelpPopup_ReportsTheTextOfTheSignature()
	{
		using var host = new PopupTestHost("first line");

		using var presenter = new SignatureHelpPresenter(
			host.Editor.TextArea,
			static information => new TextBlock { Text = information.ActiveSignature.Label }
		);

		presenter.Show(new SignatureHelpInformation([new SignatureInformation("call(alpha, beta)")]), 0);

		Assert.AreEqual("ToolTip", RoleOf(presenter.Popup.Chrome));
		Assert.AreEqual("call(alpha, beta)", NameOf(presenter.Popup.Chrome));
	}

	[TestMethod]
	public void CompletionList_IsAListNamedCompletionsWhoseItemsAreNamedByLabel_AndExposesTheSelectedItem()
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("alpha"), CreateItem("beta")], TextRange.FromBounds(0, 0)));

					CompletionPopup popup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					AwaitPopulatedList(popup);
					SettleDeferredSelection();

					var list = popup.CompletionList.ListBox;

					RealizeItems(popup);

					list.SelectedIndex = 1;

					Assert.AreEqual("List", RoleOf(list));
					Assert.AreEqual("Completions", NameOf(list));
					Assert.AreEqual("alpha|beta", string.Join("|", NamesWithRole(PeerOf(list), "ListItem")));
					Assert.AreEqual("beta", string.Join("|", SelectedChildNames(PeerOf(list))));
				}
			}
		}
	}

	[TestMethod]
	public void CompletionRows_OfTheDefaultAdapter_AreNamedByLabelAndKind()
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController(presentation: CreatePresentation() with { ShowKind = true });

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					CompletionItem[] items =
					[
						new("function") { Kind = CompletionItemKind.Snippet },
						new("greet") { Kind = CompletionItemKind.Function },
						new("slot") { Kind = CompletionItemKind.EnumMember },
						new("plain"),
					];

					Assert.IsTrue(hosted.Completion.ApplyDirective(CompletionSessionDirective.Open(items, TextRange.FromBounds(0, 0))));

					CompletionPopup popup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					AwaitPopulatedList(popup);
					SettleDeferredSelection();
					RealizeItems(popup);

					Assert.AreEqual(
						"function, snippet|greet, function|slot, enum member|plain",
						string.Join("|", NamesWithRole(PeerOf(popup.CompletionList.ListBox), "ListItem"))
					);
				}
			}
		}
	}

	[TestMethod]
	public void CodeActionMenu_IsAMenuNamedCodeActionsWhoseItemsAreNamedByTitle()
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

		Assert.IsTrue(presenter.TryOpenMenu());

		ContextMenu menu = host.Menus[^1];

		Assert.AreEqual("Menu", RoleOf(menu));
		Assert.AreEqual("Code actions", NameOf(menu));
		Assert.AreEqual("Fix it|Extract expression", string.Join("|", NamesWithRole(PeerOf(menu), "MenuItem")));

		presenter.CloseMenu();
	}

	[TestMethod]
	public void BreadcrumbBar_IsAGroupNamedBreadcrumbsWhoseSegmentsAreButtonsNamedBySymbol()
	{
		DocumentSymbol inner = new("inner", DocumentSymbolKind.Function, TextRange.FromBounds(15, 22));
		DocumentSymbol function = new("f", DocumentSymbolKind.Function, TextRange.FromBounds(0, 30));

		var bar = new BreadcrumbBar();

		bar.SetSegments([new DocumentSymbolPathSegment(function, [function]), new DocumentSymbolPathSegment(inner, [inner])]);

		using (TestHost.ShowInHostWindow(bar))
		{
			Assert.AreEqual("Group", RoleOf(bar));
			Assert.AreEqual("Breadcrumbs", NameOf(bar));

			Button[] segments = [.. bar.SegmentsPanel.Children.OfType<Button>()];

			Assert.AreEqual("f|inner", string.Join("|", segments.Select(NameOf)));
			Assert.IsTrue(segments.All(segment => RoleOf(segment) == "Button"));

			CollectionAssert.IsSubsetOf(new[] { "f", "inner" }, NamesBelow(PeerOf(bar)));
		}
	}

	[TestMethod]
	public void BreadcrumbBar_WithoutAPath_HidesTheRowThatKeepsItsHeightFromAssistiveTechnology()
	{
		var bar = new BreadcrumbBar();

		using (TestHost.ShowInHostWindow(bar))
		{
			Assert.AreEqual("Breadcrumbs", NameOf(bar));

			var gap = bar.SegmentsPanel.Children[0];

#if AVALONIA
			Assert.AreEqual(AccessibilityView.Raw, AutomationProperties.GetAccessibilityView(gap));
#else
			Assert.IsTrue(PeerOf(gap).IsOffscreen());
#endif
		}
	}

	[TestMethod]
	public void BreadcrumbBar_WithAFileName_ReadsTheNameBeforeTheSegments()
	{
		DocumentSymbol function = new("f", DocumentSymbolKind.Function, TextRange.FromBounds(0, 30));

		var bar = new BreadcrumbBar { FileName = "main.lua" };

		bar.SetSegments([new DocumentSymbolPathSegment(function, [function])]);

		using (TestHost.ShowInHostWindow(bar))
		{
			string[] names = NamesBelow(PeerOf(bar));

			Assert.AreEqual("main.lua", names[0]);
			Assert.Contains("f", names);
		}
	}

	[TestMethod]
	public void StickyScrollStrip_IsAGroupNamedStickyScrollWhoseRowsReadAsTheirHeaders()
	{
		var strip = new StickyScrollStrip { RowHeight = 18.0 };
		var symbol = new DocumentSymbol("f", DocumentSymbolKind.Function, TextRange.FromBounds(0, 5));

		strip.SetHeaders([new(symbol, 0, "function f()"), new(symbol, 1, "inner")]);

		using (TestHost.ShowInHostWindow(strip))
		{
			Assert.AreEqual("Group", RoleOf(strip));
			Assert.AreEqual("Sticky scroll", NameOf(strip));

			CollectionAssert.IsSubsetOf(new[] { "function f()", "inner" }, NamesBelow(PeerOf(strip)));
		}
	}

	// The list realizes the containers of its items when it is laid out, which the headless popup does only when asked.
	private static void RealizeItems(CompletionPopup popup)
	{
		var list = popup.CompletionList.ListBox;

#if AVALONIA
		popup.CompletionList.UpdateLayout();
		DispatcherTestHelpers.PumpUntil(() => list.ContainerFromIndex(1) is not null);
#else
		popup.Frame.UpdateLayout();
		DispatcherTestHelpers.PumpUntil(() => list.ItemContainerGenerator.ContainerFromIndex(1) is not null);
#endif
	}
}
