#if AVALONIA
using Avalonia;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.Text;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionPresenterTestHelpers;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using Nickelony.CodeKit.Text;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionPresenterTestHelpers;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the completion popup's sizing and host-configuration hooks; the initial-selection policy
/// lives in the <c>CompletionPresenterPopupTests.Selection.cs</c> partial, and each binding's
/// <c>CompletionPresenterPopupTests.Host.cs</c> partial holds the host-composition branches.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed partial class CompletionPresenterPopupTests
{
	[TestMethod]
	public void OpenOrRefresh_SizesPopupToContentWithinConfiguredCap()
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample")], TextRange.FromBounds(0, 5)));

					CompletionPopup smallPopup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					CompletionPopupOptions defaultOptions = CompletionPopupOptions.Default;

					// The completion popup sizes to its content: a single item needs less than the minimum width, so the
					// popup takes the minimum.
					AssertSizedToContent(smallPopup, defaultOptions);

					Assert.AreEqual(defaultOptions.MinWidth, GetFrameElement(smallPopup).Width);

					ICompletionData[] tallItemSet = [.. Enumerable.Range(0, 60).Select(index => CreateItem($"pawn{index}"))];

					// The replacement start moves, so the presenter opens a replacement popup instead of
					// refreshing the open one in place.
					Assert.IsTrue(hosted.Completion.OpenOrRefresh(tallItemSet, TextRange.FromBounds(1, 5)));

					CompletionPopup tallPopup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The replacement completion popup was not tracked.");

					Assert.AreNotSame(smallPopup, tallPopup);

					// A tall item set grows towards the configured cap instead of exceeding it.
					AssertGrowsTowardsCap(tallPopup, smallPopup, defaultOptions);
				}
			}
		}
	}

	[TestMethod]
	public void OpenOrRefresh_ThrowingConfigurePopup_ClosesCreatedPopupAndKeepsStateClosed()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("sample");

		using (hostWindow)
		{
			using CompletionTestHelpers.CompletionSession session = CompletionTestHelpers.CreateController(
				editor,
				hooks: new CompletionPresenterHooks { ConfigurePopup = _ => throw new InvalidOperationException("Popup configuration failed.") }
			);

			Assert.ThrowsExactly<InvalidOperationException>(() =>
				session.Completion.OpenOrRefresh([CreateItem("sample")], TextRange.FromBounds(0, 6))
			);

			// The created popup must not be stranded or tracked after the hook failure.
			Assert.IsNull(session.Completion.PopupPresenter.ActivePopup);
			Assert.IsFalse(session.Completion.PopupPresenter.IsPopupOpen);
			Assert.IsFalse(session.Controller.CurrentPresentation.IsListVisible);
		}
	}

#if !AVALONIA
	[TestMethod]
	public void OpenOrRefresh_ThrowingConfigureTooltip_ClosesCreatedPopupAndKeepsStateClosed()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("sample");

		using (hostWindow)
		{
			using CompletionTestHelpers.CompletionSession session = CompletionTestHelpers.CreateController(
				editor,
				hooks: new CompletionPresenterHooks { ConfigureTooltip = _ => throw new InvalidOperationException("Tooltip configuration failed.") }
			);

			// The tooltip hook runs inside the same rollback scope as the popup hook.
			Assert.ThrowsExactly<InvalidOperationException>(() =>
				session.Completion.OpenOrRefresh([CreateItem("sample")], TextRange.FromBounds(0, 6))
			);

			Assert.IsNull(session.Completion.PopupPresenter.ActivePopup);
			Assert.IsFalse(session.Completion.PopupPresenter.IsPopupOpen);
			Assert.IsFalse(session.Controller.CurrentPresentation.IsListVisible);
		}
	}
#endif // !AVALONIA

	[TestMethod]
	public void IsOpen_IsTrueWhileThePopupIsShown_AndFalseAfterItClosesAndAfterDisposal()
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		{
			using (hosted.Controller)
			{
				Assert.IsFalse(hosted.Completion.IsOpen);

				Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample")], TextRange.FromBounds(0, 5)));
				Assert.IsTrue(hosted.Completion.IsOpen);

				hosted.Completion.Dismiss();
				Assert.IsFalse(hosted.Completion.IsOpen);

				Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample")], TextRange.FromBounds(0, 5)));
				Assert.IsTrue(hosted.Completion.IsOpen);

				hosted.Completion.Dispose();
				Assert.IsFalse(hosted.Completion.IsOpen);
			}
		}
	}

	[TestMethod]
	public void OpenOrRefresh_EqualMinAndMaxWidth_PinsThePopupWidth()
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(
				presentation: CompletionTestHelpers.CreatePresentation(CompletionPopupOptions.Default with { MinWidth = 333.0, MaxWidth = 333.0 })
			);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem(new string('m', 80))], TextRange.FromBounds(0, 0)));

					CompletionPopup completionPopup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					Assert.AreEqual(333.0, GetFrameElement(completionPopup).Width);
				}
			}
		}
	}

	[TestMethod]
	public void OpenOrRefresh_PopupWidth_MatchesTheListThatShowsTheItems()
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(
				presentation: CompletionTestHelpers.CreatePresentation(CompletionPopupOptions.Default with { MinWidth = 1.0 })
			);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					ICompletionData[] items = [CreateItem(new string('m', 5)), CreateItem(new string('m', 40)), CreateItem(new string('m', 12))];

					Assert.IsTrue(hosted.Completion.OpenOrRefresh(items, TextRange.FromBounds(0, 0)));

					CompletionPopup completionPopup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					AwaitPopulatedList(completionPopup);

					// The list that shows the three items asks for exactly the width the presenter gave the popup, so the widest item fits.
					Assert.AreEqual(GetNaturalWidth(completionPopup), GetFrameElement(completionPopup).Width, 0.5);
				}
			}
		}
	}

	[TestMethod]
	public void OpenOrRefresh_PopupWidth_MatchesTheListThatShowsALongLabelBehindAThickBorder()
	{
		CompletionPresentationOptions presentation = CreatePresentation(CompletionPopupOptions.Default with { MinWidth = 1.0 });

		// A host that widens the border overrides the key of the thickness, here on the frame itself.
		var hooks = new CompletionPresenterHooks
		{
			ConfigurePopup = popup =>
				GetFrameElement(popup).Resources[LanguageFeaturesResourceKeys.CompletionPresenterPopupBorderThickness] = new Thickness(8.0),
		};

		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(hooks, presentation: presentation);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem(new string('m', 40)), CreateItem("b")], TextRange.FromBounds(0, 0)));

					CompletionPopup completionPopup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					AwaitPopulatedList(completionPopup);

					// The border of the frame is part of the width, so the label is not cut however thick the border is.
					Assert.AreEqual(GetNaturalWidth(completionPopup), GetFrameElement(completionPopup).Width, 0.5);
				}
			}
		}
	}

	[TestMethod]
	public void OpenOrRefresh_ConfigurePopupHook_RunsBeforeSizingSoTheFontOfTheHookReachesTheWidth()
	{
		double defaultFontWidth = OpenAndGetWidth(hooks: null);
		double largerFontWidth = OpenAndGetWidth(new CompletionPresenterHooks { ConfigurePopup = popup => SetFontSize(popup, 30.0) });

		Assert.IsGreaterThan(defaultFontWidth, largerFontWidth);
	}

	[TestMethod]
	public void OpenOrRefresh_ConfigurePopupHook_ItemTemplateOfTheHookSizesThePopup()
	{
		double width = OpenAndGetWidth(new CompletionPresenterHooks { ConfigurePopup = popup => SetFixedWidthItemTemplate(popup, 600.0) });

		// The template is 600 wide whatever the label, and the chrome of the popup comes on top of it.
		Assert.IsGreaterThanOrEqualTo(600.0, width);
		Assert.IsLessThan(640.0, width);
	}

	[TestMethod]
	public void OpenOrRefresh_InPlaceRefreshWithWiderItems_WidensThePopup()
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(
				presentation: CompletionTestHelpers.CreatePresentation(CompletionPopupOptions.Default with { MinWidth = 1.0 })
			);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("mm")], TextRange.FromBounds(0, 0)));

					CompletionPopup completionPopup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					double narrowWidth = GetFrameElement(completionPopup).Width;

					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem(new string('m', 60))], TextRange.FromBounds(0, 0)));

					// The refresh keeps the open popup and sizes it again for the replaced items.
					Assert.AreSame(completionPopup, hosted.Presenter.ActivePopup);
					Assert.IsGreaterThan(narrowWidth, GetFrameElement(completionPopup).Width);
				}
			}
		}
	}

	[TestMethod]
	public void OpenOrRefresh_ConfigurePopupHook_CanConfigureThePopup()
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(hooks: new CompletionPresenterHooks { ConfigurePopup = popup => SetFontSize(popup, 42.0) });

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample")], TextRange.FromBounds(0, 5)));

					CompletionPopup completionPopup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					// The successful configuration path leaves the host's customizations in place.
					Assert.AreEqual(42.0, GetFontSize(completionPopup));
				}
			}
		}
	}

	[TestMethod]
	public void OpenOrRefresh_MoreItemsThanTheMeasuredLimit_RanksEachItemThroughTheDisplayInfoHook()
	{
		int calls = 0;

		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(
				hooks: new CompletionPresenterHooks
				{
					GetDisplayInfo = item =>
					{
						calls++;
						return (item.Text, null);
					},
				}
			);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					int itemCount = CompletionPopupSizing.MaxMeasuredItems + 8;
					ICompletionData[] items = [.. Enumerable.Range(0, itemCount).Select(index => CreateItem($"item{index}"))];

					Assert.IsTrue(hosted.Completion.OpenOrRefresh(items, TextRange.FromBounds(0, 0)));

					// The hook decides which items the measurement lays out, so it answers once for every item of a list that exceeds the limit.
					Assert.AreEqual(itemCount, calls);
				}
			}
		}
	}

	private static double OpenAndGetWidth(CompletionPresenterHooks? hooks)
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(
				hooks,
				presentation: CompletionTestHelpers.CreatePresentation(CompletionPopupOptions.Default with { MinWidth = 1.0 })
			);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("a very long item name")], TextRange.FromBounds(0, 0)));

					CompletionPopup completionPopup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					return GetFrameElement(completionPopup).Width;
				}
			}
		}
	}
}
