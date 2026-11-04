using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionTestHelpers;
using TextRange = Nickelony.CodeKit.Text.TextRange;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

/// <summary>
/// Covers the completion window's host-composition and interaction branches: a click on an inline-based item template, the activatable-window option,
/// a bare <see cref="TextArea"/> host without a <see cref="TextEditor"/> wrapper, and a missing or detached document.
/// </summary>
public sealed partial class CompletionPresenterWindowTests
{
	[TestMethod]
	public void CompletionListClick_InlineBasedItemTemplate_SelectsTheClickedItem()
	{
		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample"), CreateItem("second")], TextRange.FromBounds(0, 5)));

					CompletionWindow completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					(ListBox listBox, Run run) = CompletionWindowTestHelpers.PrepareInlineTemplateClick(completionWindow);

					var eventArgs = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
					{
						RoutedEvent = UIElement.PreviewMouseLeftButtonUpEvent,
						Source = run,
					};

					listBox.RaiseEvent(eventArgs);

					// The click selected the clicked item instead of throwing from the non-visual original source.
					Assert.AreEqual("second", (listBox.SelectedItem as ICompletionData)?.Text);
					Assert.IsFalse(eventArgs.Handled);
				}
			}
		}
	}

	[TestMethod]
	public void OpenOrRefresh_ActivatableWindowOption_DoesNotInstallTheExplicitClickSelection()
	{
		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(
				presentation: CompletionTestHelpers.CreatePresentation(CompletionWindowOptions.Default with { PreventActivation = false })
			);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample"), CreateItem("second")], TextRange.FromBounds(0, 5)));

					CompletionWindow completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					(ListBox listBox, Run run) = CompletionWindowTestHelpers.PrepareInlineTemplateClick(completionWindow);
					object? selectionBeforeClick = listBox.SelectedItem;

					var eventArgs = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
					{
						RoutedEvent = UIElement.PreviewMouseLeftButtonUpEvent,
						Source = run,
					};

					listBox.RaiseEvent(eventArgs);

					// With an activatable window the controller installs neither the activation hook nor the
					// explicit click selection; a synthetic click cannot change the selection, so it stays as it
					// was. (The non-activating default selects the clicked item; its click path is pinned by
					// CompletionListClick_InlineBasedItemTemplate_SelectsTheClickedItem.)
					Assert.AreSame(selectionBeforeClick, listBox.SelectedItem);
				}
			}
		}
	}

	[TestMethod]
	public void OpenOrRefresh_BareTextAreaHost_OpensWindow()
	{
		// A TextArea-only host - no TextEditor wrapper - can drive the completion window directly: the
		// presenter and the factory read only text-area state (the document, the dispatcher, and the typography), so a
		// custom control that composes its own TextArea is a supported composition point.
		var textArea = new TextArea { Document = new TextDocument("sample") };

		HostWindow hostWindow = WpfTestHost.ShowInHostWindow(textArea);

		using (hostWindow)
		{
			using var completion = new CompletionPresenter(textArea, CreatePresentation());

			using CompletionController controller = CompletionControllerFactory.Create(
				textArea,
				documentId: TestDocumentId,
				provider: new ScriptedCompletionProvider(),
				presenter: completion,
				options: s_fastOptions
			);

			Assert.IsTrue(completion.OpenOrRefresh([CreateItem("sample")], TextRange.FromBounds(0, 5)));
			Assert.IsNotNull(completion.WindowPresenter.ActiveWindow);
		}
	}

	[TestMethod]
	public void OpenOrRefresh_WithoutDocument_ReportsNoOpAndDoesNotThrow()
	{
		// A bare text area can exist without a document; the controller must treat the call as a no-op
		// instead of dereferencing the missing document.
		var textArea = new TextArea { Document = null };

		HostWindow hostWindow = WpfTestHost.ShowInHostWindow(textArea);

		using (hostWindow)
		{
			using var completion = new CompletionPresenter(textArea, CreatePresentation());

			using CompletionController controller = CompletionControllerFactory.Create(
				textArea,
				documentId: TestDocumentId,
				provider: new ScriptedCompletionProvider(),
				presenter: completion,
				options: s_fastOptions
			);

			Assert.IsNull(textArea.Document);
			Assert.IsFalse(completion.OpenOrRefresh([CreateItem("sample")], TextRange.FromBounds(0, 3)));
			Assert.IsFalse(completion.WindowPresenter.IsWindowOpen);

			// Attaching a document restores the normal open path.
			textArea.Document = new TextDocument("sample");

			Assert.IsTrue(completion.OpenOrRefresh([CreateItem("sample")], TextRange.FromBounds(0, 3)));
			Assert.IsNotNull(completion.WindowPresenter.ActiveWindow);
		}
	}

	[TestMethod]
	public void OpenOrRefresh_NullEntries_AreDropped()
	{
		(
			TextEditor Editor,
			CompletionController Controller,
			CompletionWindowPresenter Presenter,
			HostWindow HostWindow,
			CompletionPresenter Completion
		) hosted = CreateHostedEditorController(text: "sample");

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					// A misbehaving host item factory can surface a null entry; it is dropped instead of being
					// passed to AvalonEdit's filtering and rendering.
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample"), null!, CreateItem("second")], TextRange.FromBounds(0, 3)));

					CompletionWindow completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					Assert.HasCount(2, completionWindow.CompletionList.CompletionData);
				}
			}
		}
	}

	[TestMethod]
	public void OpenOrRefresh_DocumentDetachedBeforeInitialSelection_DoesNotThrow()
	{
		(
			TextEditor Editor,
			CompletionController Controller,
			CompletionWindowPresenter Presenter,
			HostWindow HostWindow,
			CompletionPresenter Completion
		) hosted = CreateHostedEditorController(text: "sample");

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample")], TextRange.FromBounds(0, 3)));

					// The posted initial selection must survive a document that detaches before it runs: the
					// window query falls back to the empty query instead of dereferencing the missing document.
					hosted.Editor.TextArea.Document = null;

					DispatcherTestHelpers.PumpUntilIdle(DispatcherPriority.ApplicationIdle);

					// Reattaching a document restores the normal path before teardown.
					hosted.Editor.TextArea.Document = new TextDocument("sample");

					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample")], TextRange.FromBounds(0, 3)));
				}
			}
		}
	}
}
