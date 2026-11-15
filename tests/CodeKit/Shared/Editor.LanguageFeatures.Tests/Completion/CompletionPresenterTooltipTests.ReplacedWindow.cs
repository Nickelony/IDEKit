using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.Text;
#if AVALONIA
using Avalonia.Controls;
using AvaloniaEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows.Controls;
using ICSharpCode.AvalonEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

public sealed partial class CompletionPresenterTooltipTests
{
	[TestMethod]
	public void Tooltip_SelectionChangeOnAReplacedWindowsListBox_DoesNotScheduleStaleTooltipWork()
	{
		int resolveCount = 0;

		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(
				hooks: new CompletionPresenterHooks
				{
					ResolveDescriptionAsync = (_, _) =>
					{
						resolveCount++;
						return Task.FromResult<object?>(null);
					},
				}
			);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					// The description is null, so only the controller's own debounced path would resolve one.
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample", description: null)], TextRange.FromBounds(0, 0)));

					CompletionPopup replacedWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The first completion window was not tracked.");

					ToolTip replacedTooltip = GetCompletionTooltip(replacedWindow);

					// A different replacement start closes the first window and opens a new one in its place.
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample", description: null)], TextRange.FromBounds(1, 6)));
					Assert.AreNotSame(replacedWindow, hosted.Presenter.ActiveWindow);

					// The list of the new window may apply a selection of its own after the open, which resolves for the new window and settles first.
					CompletionWindowTestHelpers.SettleDeferredSelection();
					DispatcherTestHelpers.PumpUntil(() => !hosted.Completion.IsTooltipUpdatePending);
					resolveCount = 0;

					// The replaced window's list box must stop scheduling tooltip work: its selection handler
					// is detached when the window closes, so a queued selection change cannot arm the debounce.
					CompletionWindowTestHelpers.SelectItem(replacedWindow, "sample");

					Assert.IsFalse(hosted.Completion.IsTooltipUpdatePending);

					DispatcherTestHelpers.PumpFrames(TimeSpan.FromMilliseconds(20.0));

					// Nothing scheduled means the description resolver never ran for the stale window, and the
					// replaced tooltip was not reopened.
					Assert.AreEqual(0, resolveCount);
					Assert.IsFalse(replacedWindow.IsTooltipOpen);
					Assert.IsFalse(hosted.Controller.CurrentPresentation.IsTooltipVisible);
				}
			}
		}
	}
}
