#if AVALONIAEDIT
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.Text;
using CompletionPopup = AvaloniaEdit.CodeCompletion.CompletionWindow;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionTestHelpers;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionWindowTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using Nickelony.CodeKit.Text;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionTestHelpers;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionWindowTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIAEDIT

/// <summary>
/// Covers the completion window's sizing and host-configuration hooks; the initial-selection policy lives
/// in the <c>CompletionPresenterWindowTests.Selection.cs</c> partial, and each binding's <c>CompletionPresenterWindowTests.Host.cs</c> partial holds
/// the host-composition branches.
/// </summary>
[STATestClass]
#if !AVALONIAEDIT
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed partial class CompletionPresenterWindowTests
{
	[TestMethod]
	public void WindowTheme_AssignedAfterConstruction_ChromesTheNextWindow()
	{
		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					var theme = new CompletionWindowTheme
					{
						Background = Brushes.Navy,
						Foreground = Brushes.Yellow,
						BorderBrush = Brushes.Red,
					};

					// A theme switch assigns the theme in place, so the presenter and its session state survive it.
					hosted.Completion.WindowTheme = theme;

					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample")], TextRange.FromBounds(0, 5)));

					CompletionPopup window =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					Assert.AreSame(theme, hosted.Completion.WindowTheme);
					Assert.AreSame(Brushes.Navy, GetFrameElement(window).Background);
					Assert.AreSame(Brushes.Red, GetFrameElement(window).BorderBrush);
				}
			}
		}
	}

	[TestMethod]
	public void WindowTheme_NullValue_ThrowsArgumentNullException()
	{
		TextEditor editor = CreateEditor();

		using CompletionSession session = CreateController(editor);

		Assert.ThrowsExactly<ArgumentNullException>(() => session.Completion.WindowTheme = null!);
	}

	[TestMethod]
	public void OpenOrRefresh_SizesWindowToContentWithinConfiguredCap()
	{
		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample")], TextRange.FromBounds(0, 5)));

					CompletionPopup smallWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					CompletionWindowOptions defaultOptions = CompletionWindowOptions.Default;

					// The completion window sizes to its content: a single item needs less than the minimum width, so the
					// window takes the minimum.
					AssertSizedToContent(smallWindow, defaultOptions);

					Assert.AreEqual(defaultOptions.MinWidth, GetFrameElement(smallWindow).Width);

					ICompletionData[] tallItemSet = [.. Enumerable.Range(0, 60).Select(index => CreateItem($"pawn{index}"))];

					// The replacement start moves, so the presenter opens a replacement window instead of
					// refreshing the open one in place.
					Assert.IsTrue(hosted.Completion.OpenOrRefresh(tallItemSet, TextRange.FromBounds(1, 5)));

					CompletionPopup tallWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The replacement completion window was not tracked.");

					Assert.AreNotSame(smallWindow, tallWindow);

					// A tall item set grows towards the configured cap instead of exceeding it.
					AssertGrowsTowardsCap(tallWindow, smallWindow, defaultOptions);
				}
			}
		}
	}

	[TestMethod]
	public void OpenOrRefresh_ThrowingConfigureWindow_ClosesCreatedWindowAndKeepsStateClosed()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("sample");

		using (hostWindow)
		{
			using CompletionTestHelpers.CompletionSession session = CompletionTestHelpers.CreateController(
				editor,
				hooks: new CompletionPresenterHooks { ConfigureWindow = _ => throw new InvalidOperationException("Window configuration failed.") }
			);

			Assert.ThrowsExactly<InvalidOperationException>(() =>
				session.Completion.OpenOrRefresh([CreateItem("sample")], TextRange.FromBounds(0, 6))
			);

			// The created window must not be stranded or tracked after the hook failure.
			Assert.IsNull(session.Completion.WindowPresenter.ActiveWindow);
			Assert.IsFalse(session.Completion.WindowPresenter.IsWindowOpen);
			Assert.IsFalse(session.Controller.CurrentPresentation.IsListVisible);
		}
	}

#if !AVALONIAEDIT
	[TestMethod]
	public void OpenOrRefresh_ThrowingConfigureTooltip_ClosesCreatedWindowAndKeepsStateClosed()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("sample");

		using (hostWindow)
		{
			using CompletionTestHelpers.CompletionSession session = CompletionTestHelpers.CreateController(
				editor,
				hooks: new CompletionPresenterHooks { ConfigureTooltip = _ => throw new InvalidOperationException("Tooltip configuration failed.") }
			);

			// The tooltip hook runs inside the same rollback scope as the window hook.
			Assert.ThrowsExactly<InvalidOperationException>(() =>
				session.Completion.OpenOrRefresh([CreateItem("sample")], TextRange.FromBounds(0, 6))
			);

			Assert.IsNull(session.Completion.WindowPresenter.ActiveWindow);
			Assert.IsFalse(session.Completion.WindowPresenter.IsWindowOpen);
			Assert.IsFalse(session.Controller.CurrentPresentation.IsListVisible);
		}
	}
#endif // !AVALONIAEDIT

	[TestMethod]
	public void OpenOrRefresh_EqualMinAndMaxWidth_PinsTheWindowWidth()
	{
		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(
				presentation: CompletionTestHelpers.CreatePresentation(CompletionWindowOptions.Default with { MinWidth = 333.0, MaxWidth = 333.0 })
			);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem(new string('m', 80))], TextRange.FromBounds(0, 0)));

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					Assert.AreEqual(333.0, GetFrameElement(completionWindow).Width);
				}
			}
		}
	}

	[TestMethod]
	public void OpenOrRefresh_WindowWidth_MatchesTheListThatShowsTheItems()
	{
		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(
				presentation: CompletionTestHelpers.CreatePresentation(CompletionWindowOptions.Default with { MinWidth = 1.0 })
			);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					ICompletionData[] items = [CreateItem(new string('m', 5)), CreateItem(new string('m', 40)), CreateItem(new string('m', 12))];

					Assert.IsTrue(hosted.Completion.OpenOrRefresh(items, TextRange.FromBounds(0, 0)));

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					AwaitPopulatedList(completionWindow);

					// The list that shows the three items asks for exactly the width the presenter gave the window, so the widest item fits.
					Assert.AreEqual(GetNaturalWidth(completionWindow), GetFrameElement(completionWindow).Width, 0.5);
				}
			}
		}
	}

	[TestMethod]
	public void OpenOrRefresh_WindowWidth_MatchesTheListThatShowsALongLabelBehindAThickBorder()
	{
		CompletionPresentationOptions presentation =
			CreatePresentation(CompletionWindowOptions.Default with { MinWidth = 1.0 })
			with
			{
				WindowTheme = new CompletionWindowTheme
				{
					BorderBrush = Brushes.Gray,
					Background = Brushes.Black,
					Foreground = Brushes.White,
					BorderThickness = 8.0,
				},
			};

		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(presentation: presentation);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem(new string('m', 40)), CreateItem("b")], TextRange.FromBounds(0, 0)));

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					AwaitPopulatedList(completionWindow);

					// The border of the frame is part of the width, so the label is not cut however thick the border is.
					Assert.AreEqual(GetNaturalWidth(completionWindow), GetFrameElement(completionWindow).Width, 0.5);
				}
			}
		}
	}

	[TestMethod]
	public void OpenOrRefresh_ConfigureWindowHook_RunsBeforeSizingSoTheFontOfTheHookReachesTheWidth()
	{
		double defaultFontWidth = OpenAndGetWidth(hooks: null);
		double largerFontWidth = OpenAndGetWidth(new CompletionPresenterHooks { ConfigureWindow = window => SetFontSize(window, 30.0) });

		Assert.IsGreaterThan(defaultFontWidth, largerFontWidth);
	}

	[TestMethod]
	public void OpenOrRefresh_ConfigureWindowHook_ItemTemplateOfTheHookSizesTheWindow()
	{
		double width = OpenAndGetWidth(new CompletionPresenterHooks { ConfigureWindow = window => SetFixedWidthItemTemplate(window, 600.0) });

		// The template is 600 wide whatever the label, and the chrome of the window comes on top of it.
		Assert.IsGreaterThanOrEqualTo(600.0, width);
		Assert.IsLessThan(640.0, width);
	}

	[TestMethod]
	public void OpenOrRefresh_InPlaceRefreshWithWiderItems_WidensTheWindow()
	{
		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(
				presentation: CompletionTestHelpers.CreatePresentation(CompletionWindowOptions.Default with { MinWidth = 1.0 })
			);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("mm")], TextRange.FromBounds(0, 0)));

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					double narrowWidth = GetFrameElement(completionWindow).Width;

					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem(new string('m', 60))], TextRange.FromBounds(0, 0)));

					// The refresh keeps the open window and sizes it again for the replaced items.
					Assert.AreSame(completionWindow, hosted.Presenter.ActiveWindow);
					Assert.IsGreaterThan(narrowWidth, GetFrameElement(completionWindow).Width);
				}
			}
		}
	}

	[TestMethod]
	public void OpenOrRefresh_ConfigureWindowHook_CanConfigureTheWindow()
	{
		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(
				hooks: new CompletionPresenterHooks { ConfigureWindow = window => SetFontSize(window, 42.0) }
			);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample")], TextRange.FromBounds(0, 5)));

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					// The successful configuration path leaves the host's customizations in place.
					Assert.AreEqual(42.0, GetFontSize(completionWindow));
				}
			}
		}
	}

	[TestMethod]
	public void OpenOrRefresh_MoreItemsThanTheMeasuredLimit_RanksEachItemThroughTheDisplayInfoHook()
	{
		int calls = 0;

		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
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
					int itemCount = CompletionWindowSizing.MaxMeasuredItemCount + 8;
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
		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(
				hooks,
				presentation: CompletionTestHelpers.CreatePresentation(CompletionWindowOptions.Default with { MinWidth = 1.0 })
			);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("a very long item name")], TextRange.FromBounds(0, 0)));

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					return GetFrameElement(completionWindow).Width;
				}
			}
		}
	}
}