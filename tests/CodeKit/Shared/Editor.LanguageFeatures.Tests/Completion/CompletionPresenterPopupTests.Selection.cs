#if AVALONIA
using Avalonia.Controls;
using Avalonia.Threading;
using AvaloniaEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.Text;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionTestHelpers;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionPresenterTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows.Controls;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using Nickelony.CodeKit.Text;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionTestHelpers;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionPresenterTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the completion popup's initial-selection policy and the close-when-empty behavior: which item becomes
/// selected for the window query, how preselection overrides the best-match ranking, and when an empty filtered list
/// closes the window.
/// </summary>
public sealed partial class CompletionPresenterPopupTests
{
	[TestMethod]
	public void ScheduleDismissWhenEmpty_WhenListIsEmpty_ClosesPopup()
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(text: "sample");

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample")], TextRange.FromBounds(0, 5)));

					CompletionPopup completionPopup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					completionPopup.CompletionList.CompletionData.Clear();
					hosted.Completion.ScheduleDismissWhenEmpty();

					DispatcherTestHelpers.PumpUntil(() => !hosted.Presenter.IsPopupOpen);

					Assert.IsFalse(hosted.Controller.CurrentPresentation.IsListVisible);
				}
			}
		}
	}

	[TestMethod]
	public void OpenOrRefresh_PostedInitialSelection_EmptyFilteredList_ClosesThePopup()
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					// The replacement range spells "sample"; no item matches it, so the posted initial selection
					// empties the filtered list and the automatic close path must close the empty window.
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("zeta")], TextRange.FromBounds(0, 6)));

					CompletionPopup completionPopup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					// The initial selection is posted at context-idle priority; pumping below that priority lets
					// the posted close run before the pump exits.
					DispatcherTestHelpers.PumpUntil(
						() => !hosted.Presenter.IsPopupOpen,
						timeout: null,
						priority: DispatcherPriority.ApplicationIdle
					);

					Assert.IsFalse(hosted.Controller.CurrentPresentation.IsListVisible);
					Assert.IsFalse(IsShown(completionPopup));
				}
			}
		}
	}

	[TestMethod]
	public void OpenOrRefresh_DismissWhenEmptyDisabled_KeepsTheEmptyPopupOpen()
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(
				presentation: CompletionTestHelpers.CreatePresentation(CompletionPopupOptions.Default with { DismissWhenEmpty = false })
			);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("zeta")], TextRange.FromBounds(0, 6)));

					CompletionPopup completionPopup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					ListBox listBox = completionPopup.CompletionList.ListBox;

					// Wait for the posted context-idle selection to run and filter the list empty; with
					// DismissWhenEmpty disabled the window must stay open instead of closing itself.
					DispatcherTestHelpers.PumpUntil(() => listBox.Items.Count == 0, priority: DispatcherPriority.ApplicationIdle);

					Assert.IsTrue(hosted.Presenter.IsPopupOpen);
					Assert.IsTrue(hosted.Controller.CurrentPresentation.IsListVisible);
				}
			}
		}
	}

	[TestMethod]
	public void OpenOrRefresh_ASubsequenceMatch_IsHiddenByTheEngineByDefault()
	{
		int count = CountListedItemsForSubsequenceQuery(
			CompletionTestHelpers.CreatePresentation(CompletionPopupOptions.Default with { DismissWhenEmpty = false })
		);

		Assert.AreEqual(0, count);
	}

	[TestMethod]
	public void OpenOrRefresh_FiltersListDisabled_KeepsTheSubsequenceMatchTheKernelKept()
	{
		CompletionPresentationOptions presentation = CompletionTestHelpers.CreatePresentation(
			CompletionPopupOptions.Default with
			{
				DismissWhenEmpty = false,
			}
		);

		int count = CountListedItemsForSubsequenceQuery(presentation with { FiltersList = false });

		Assert.AreEqual(1, count);
	}

	[TestMethod]
	public void OpenOrRefresh_FiltersListDisabled_SelectsTheFirstItemWhenTheEngineMatchesNone()
	{
		CompletionPresentationOptions presentation = CompletionTestHelpers.CreatePresentation(
			CompletionPopupOptions.Default with
			{
				DismissWhenEmpty = false,
			}
		) with
		{
			FiltersList = false,
		};

		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(presentation: presentation);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(
						hosted.Completion.OpenOrRefresh([CreateItem("s_a_m_p_l_e"), CreateItem("xsxaxmxpxlxe")], TextRange.FromBounds(0, 6))
					);

					CompletionPopup completionPopup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					DispatcherTestHelpers.PumpUntilIdle(DispatcherPriority.ApplicationIdle);

					ListBox listBox = completionPopup.CompletionList.ListBox;

					Assert.AreEqual(2, listBox.Items.Count);
					Assert.AreEqual("s_a_m_p_l_e", (listBox.SelectedItem as ICompletionData)?.Text);
				}
			}
		}
	}

	[TestMethod]
	public void OpenOrRefresh_FiltersListDisabled_AnInPlaceRefreshSelectsTheFirstItemWhenTheEngineMatchesNone()
	{
		CompletionPresentationOptions presentation = CompletionTestHelpers.CreatePresentation(
			CompletionPopupOptions.Default with
			{
				DismissWhenEmpty = false,
			}
		) with
		{
			FiltersList = false,
		};

		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(presentation: presentation);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample")], TextRange.FromBounds(0, 6)));

					CompletionPopup completionPopup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					DispatcherTestHelpers.PumpUntilIdle(DispatcherPriority.ApplicationIdle);

					Assert.IsTrue(
						hosted.Completion.OpenOrRefresh([CreateItem("s_a_m_p_l_e"), CreateItem("xsxaxmxpxlxe")], TextRange.FromBounds(0, 6))
					);

					ListBox listBox = completionPopup.CompletionList.ListBox;

					Assert.AreEqual(2, listBox.Items.Count);
					Assert.AreEqual("s_a_m_p_l_e", (listBox.SelectedItem as ICompletionData)?.Text);
				}
			}
		}
	}

	[TestMethod]
	public void OpenOrRefresh_FiltersListEnabled_TheEngineSelectsTheItemItKept()
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController();

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample"), CreateItem("zebra")], TextRange.FromBounds(0, 6)));

					CompletionPopup completionPopup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					DispatcherTestHelpers.PumpUntilIdle(DispatcherPriority.ApplicationIdle);

					// The engine narrowed the list to the item it matches and selected it.
					Assert.AreEqual("sample", (completionPopup.CompletionList.ListBox.SelectedItem as ICompletionData)?.Text);
				}
			}
		}
	}

	// Opens a window over the text "sample" with an item that holds the text only as a subsequence, and counts the items the list shows once the
	// posted initial selection ran.
	private static int CountListedItemsForSubsequenceQuery(CompletionPresentationOptions presentation)
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(presentation: presentation);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("s_a_m_p_l_e")], TextRange.FromBounds(0, 6)));

					CompletionPopup completionPopup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					// The initial selection is posted at context-idle priority; pumping below that priority lets it run before the count is read.
					DispatcherTestHelpers.PumpUntilIdle(DispatcherPriority.ApplicationIdle);

					return completionPopup.CompletionList.ListBox.Items.Count;
				}
			}
		}
	}

	[TestMethod]
	public void OpenOrRefresh_ScheduledInitialSelection_SelectsTheBestMatchForThePopupQuery()
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample"), CreateItem("second")], TextRange.FromBounds(0, 5)));

					CompletionPopup completionPopup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					// The initial selection is posted at context-idle priority so it applies after the window's
					// layout; pumping below that priority lets the posted selection run before the pump exits.
					DispatcherTestHelpers.PumpUntil(
						() => completionPopup.CompletionList.ListBox.SelectedItem is ICompletionData { Text: "sample" },
						timeout: null,
						priority: DispatcherPriority.ApplicationIdle
					);

					Assert.IsTrue(hosted.Presenter.IsPopupOpen);
				}
			}
		}
	}

	[TestMethod]
	public void OpenOrRefresh_PreselectedItem_IsSelectedOverTheBestMatch()
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					// The higher priority makes the first item the engine's best match; the provider's
					// preselection hint on the second item is the policy's preferred selection.
					var items = new ICompletionData[]
					{
						new CompletionItemAdapter(new CompletionItem("sample") { Priority = 10.0 }),
						new CompletionItemAdapter(new CompletionItem("second") { IsPreselected = true }),
					};

					Assert.IsTrue(hosted.Completion.OpenOrRefresh(items, TextRange.FromBounds(0, 1)));

					CompletionPopup completionPopup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					AssertOpenPathPreselection(hosted.Presenter, completionPopup, items[1]);
				}
			}
		}
	}

	[TestMethod]
	public void OpenOrRefresh_CustomDataImplementingThePreselectionInterface_IsSelectedOverTheBestMatch()
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					// A host item type opts into preselection through the interface, so the policy is not limited
					// to the package's default completion-data adapter.
					var items = new ICompletionData[]
					{
						new StubCompletionData("sample"),
						new StubCompletionData("second") { IsPreselected = true },
					};

					Assert.IsTrue(hosted.Completion.OpenOrRefresh(items, TextRange.FromBounds(0, 1)));

					CompletionPopup completionPopup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					AssertOpenPathPreselection(hosted.Presenter, completionPopup, items[1]);
				}
			}
		}
	}

	[TestMethod]
	public void OpenOrRefresh_PreselectedItemBeyondTheViewport_IsScrolledIntoView()
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					// The window caps at its configured height, so an item at the end of a long list starts outside
					// the visible window; the preselection must scroll it into view instead of selecting an item the
					// user cannot see (the engine's selected-item setter does not scroll).
					ICompletionData[] items =
					[
						.. Enumerable
							.Range(0, 60)
							.Select(index =>
								(ICompletionData)new CompletionItemAdapter(new CompletionItem($"item{index:00}") { IsPreselected = index == 59 })
							),
					];

					Assert.IsTrue(hosted.Completion.OpenOrRefresh(items, TextRange.FromBounds(0, 0)));

					CompletionPopup completionPopup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					AssertPreselectedItemScrolledIntoView(presenter: hosted.Presenter, window: completionPopup, items, preselectedIndex: 59);
				}
			}
		}
	}
}
