using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
#if AVALONIAEDIT
using Avalonia;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Nickelony.CodeKit.Text;
using CompletionPopup = AvaloniaEdit.CodeCompletion.CompletionWindow;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIAEDIT

/// <summary>Verifies the argument validation of the completion presenter, its presentation options and the completion themes.</summary>
[STATestClass]
#if !AVALONIAEDIT
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class CompletionPresenterValidationTests
{
	[TestMethod]
	public void PresentationOptions_NullMembers_ThrowAtAssignment()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => CompletionPresentationOptions.Default with { WindowTheme = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => CompletionPresentationOptions.Default with { WindowOptions = null! });
#if !AVALONIAEDIT
		Assert.ThrowsExactly<ArgumentNullException>(() => CompletionPresentationOptions.Default with { TooltipTheme = null! });
#endif
	}

	[TestMethod]
	public void PresentationOptions_Default_PinsTheDocumentedValues()
	{
		// The defaults are pinned so the option values and their XML docs cannot drift apart.
		CompletionPresentationOptions options = CompletionPresentationOptions.Default;

		Assert.IsTrue(options.AcceptOnCommitCharacters);
		Assert.AreEqual(TimeSpan.FromMilliseconds(250.0), options.CommitResolveTimeout);
#if !AVALONIAEDIT
		Assert.AreEqual(TimeSpan.FromMilliseconds(120.0), options.TooltipResolveDelay);
#endif
	}

	[TestMethod]
	public void PresentationOptions_NegativeCommitResolveTimeout_ThrowsAtAssignment()
	{
		ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			CompletionPresentationOptions.Default with
			{
				CommitResolveTimeout = TimeSpan.FromMilliseconds(-1.0),
			}
		);

		Assert.AreEqual("CommitResolveTimeout", exception.ParamName);
	}

	[TestMethod]
	public void PresentationOptions_ZeroCommitResolveTimeout_IsAccepted()
	{
		CompletionPresentationOptions options = CompletionPresentationOptions.Default with { CommitResolveTimeout = TimeSpan.Zero };
		Assert.AreEqual(TimeSpan.Zero, options.CommitResolveTimeout);
	}

#if !AVALONIAEDIT
	[TestMethod]
	public void PresentationOptions_NegativeTooltipResolveDelay_ThrowsAtAssignment()
	{
		ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			CompletionPresentationOptions.Default with
			{
				TooltipResolveDelay = TimeSpan.FromMilliseconds(-1.0),
			}
		);

		Assert.AreEqual("TooltipResolveDelay", exception.ParamName);
	}

	[TestMethod]
	public void PresentationOptions_ZeroTooltipResolveDelay_IsAccepted()
	{
		CompletionPresentationOptions options = CompletionPresentationOptions.Default with { TooltipResolveDelay = TimeSpan.Zero };
		Assert.AreEqual(TimeSpan.Zero, options.TooltipResolveDelay);
	}
#endif // !AVALONIAEDIT

	[TestMethod]
	public void Constructor_MaxWidthBelowMinWidth_ThrowsArgumentOutOfRangeException()
	{
		// The relationship between the two width limits can only be checked when the controller is created, because a
		// with expression assigns the members one at a time.
		CompletionPresentationOptions presentation = CompletionTestHelpers.CreatePresentation(
			CompletionWindowOptions.Default with
			{
				MinWidth = 500,
				MaxWidth = 400,
			}
		);

		ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CreateController(presentation));

		Assert.AreEqual("presentation", exception.ParamName);
	}

	[TestMethod]
	public void Constructor_OffEditorThread_ThrowsInvalidOperationException()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor();

		// The controller verifies the editor thread up front, so constructing it elsewhere fails fast with
		// the dispatcher's threading error instead of misbehaving later.
		Exception? captured = TestThreads.CaptureFailure(() => _ = CompletionTestHelpers.CreateController(editor));

		Assert.IsInstanceOfType<InvalidOperationException>(captured);
	}

	[TestMethod]
	public void Dismiss_OffEditorThread_ThrowsInvalidOperationException() => AssertOffEditorThreadThrows(completion => completion.Dismiss());

	[TestMethod]
	public void OpenOrRefresh_OffEditorThread_ThrowsInvalidOperationException() =>
		AssertOffEditorThreadThrows(completion => completion.OpenOrRefresh([new StubCompletionData("sample")], TextRange.FromBounds(0, 0)));

	[TestMethod]
	public void ApplyDirective_OffEditorThread_ThrowsInvalidOperationException() =>
		AssertOffEditorThreadThrows(completion => completion.ApplyDirective(CompletionSessionDirective.NoMatches));

	[TestMethod]
	public void WindowTheme_AssignedOffEditorThread_ThrowsInvalidOperationException() =>
		AssertOffEditorThreadThrows(completion => completion.WindowTheme = CompletionPresentationOptions.Default.WindowTheme);

#if !AVALONIAEDIT
	[TestMethod]
	public void TooltipTheme_AssignedOffEditorThread_ThrowsInvalidOperationException() =>
		AssertOffEditorThreadThrows(completion => completion.TooltipTheme = CompletionPresentationOptions.Default.TooltipTheme);

	[TestMethod]
	public void CancelTooltipUpdate_OffEditorThread_ThrowsInvalidOperationException() =>
		AssertOffEditorThreadThrows(completion => completion.CancelTooltipUpdate());
#endif

	[TestMethod]
	public void OpenOrRefresh_NullItems_ThrowsArgumentNullException()
	{
		CompletionTestHelpers.CompletionSession session = CreateController();

		using (session)
		{
			ArgumentNullException exception = Assert.ThrowsExactly<ArgumentNullException>(() =>
				session.Completion.OpenOrRefresh(null!, TextRange.FromBounds(0, 5))
			);

			Assert.AreEqual("items", exception.ParamName);
		}
	}

	[TestMethod]
	public void OpenOrRefresh_OffsetsBeyondDocumentEnd_AreClampedToTheDocument()
	{
		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(text: "sample");

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					// The document has six characters; the replacement range is clamped instead of reaching
					// past the document end.
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([new StubCompletionData("sample")], TextRange.FromBounds(3, 99)));

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					Assert.AreEqual(3, completionWindow.StartOffset);
					Assert.AreEqual(6, completionWindow.EndOffset);
				}
			}
		}
	}

	[TestMethod]
	public void OpenOrRefresh_RangeBeyondTheDocument_IsAcceptedAsAClampedEmptyRange()
	{
		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(text: "sample");

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([new StubCompletionData("sample")], TextRange.FromBounds(60, 100)));

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					Assert.AreEqual(6, completionWindow.StartOffset);
					Assert.AreEqual(6, completionWindow.EndOffset);
				}
			}
		}
	}

	[TestMethod]
	public void CompletionItemAdapter_NullItem_ThrowsArgumentNullException()
	{
		ArgumentNullException exception = Assert.ThrowsExactly<ArgumentNullException>(() => new CompletionItemAdapter(null!));
		Assert.AreEqual("item", exception.ParamName);
	}

	[TestMethod]
	public void Constructor_NullTextArea_ThrowsArgumentNullException()
	{
		ArgumentNullException exception = Assert.ThrowsExactly<ArgumentNullException>(() =>
			new CompletionPresenter(textArea: null!, presentation: CompletionTestHelpers.CreatePresentation())
		);

		Assert.AreEqual("textArea", exception.ParamName);
	}

	[TestMethod]
	public void Constructor_WithoutPresentation_UsesTheDefaultPresentation()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor();

		using var completion = new CompletionPresenter(editor.TextArea);

		Assert.AreEqual(CompletionPresentationOptions.Default.WindowTheme, completion.WindowPresenter.Theme);
	}

	// The presenter touches the editor's windows and timers, so a member called from another thread fails fast with the dispatcher's
	// threading error; a dedicated thread leaves the editor thread, which a pool work item on the headless dispatcher might not.
	private static void AssertOffEditorThreadThrows(Action<CompletionPresenter> member)
	{
		using CompletionTestHelpers.CompletionSession session = CreateController();

		Exception? captured = TestThreads.CaptureFailure(() => member(session.Completion));

		Assert.IsInstanceOfType<InvalidOperationException>(captured);
	}

	private static CompletionTestHelpers.CompletionSession CreateController(CompletionPresentationOptions? presentation = null)
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor();
		return CompletionTestHelpers.CreateController(editor, presentation: presentation);
	}
}
