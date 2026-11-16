#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.Text;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionTestHelpers;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionWindowTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using Nickelony.CodeKit.Text;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionTestHelpers;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionWindowTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers whether a single click on a completion item inserts it, which <c>AcceptOnSingleClick</c> sets.
/// </summary>
public sealed partial class CompletionPresenterWindowTests
{
	[TestMethod]
	public void ClickOnAnItem_ByDefault_SelectsItAndLeavesTheWindowOpen()
	{
		(
			TextEditor Editor,
			CompletionController Controller,
			CompletionWindowPresenter Presenter,
			HostWindow HostWindow,
			CompletionPresenter Completion
		) hosted = CreateHostedEditorController();

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample"), CreateItem("second")], TextRange.FromBounds(0, 6)));

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					RaiseItemContainerClick(completionWindow, 1);

					Assert.AreEqual("second", completionWindow.CompletionList.SelectedItem?.Text);
					Assert.IsTrue(hosted.Presenter.IsWindowOpen);
					Assert.AreEqual("sample", hosted.Editor.Text);
				}
			}
		}
	}

	[TestMethod]
	public void ClickOnAnItem_WithAcceptOnSingleClick_InsertsItAndClosesTheWindow()
	{
		(
			TextEditor Editor,
			CompletionController Controller,
			CompletionWindowPresenter Presenter,
			HostWindow HostWindow,
			CompletionPresenter Completion
		) hosted = CreateHostedEditorController(presentation: CreatePresentation() with { AcceptOnSingleClick = true });

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample"), CreateItem("second")], TextRange.FromBounds(0, 6)));

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					RaiseItemContainerClick(completionWindow, 1);

					Assert.AreEqual("second", hosted.Editor.Text);
					Assert.IsFalse(hosted.Presenter.IsWindowOpen);
				}
			}
		}
	}
}
