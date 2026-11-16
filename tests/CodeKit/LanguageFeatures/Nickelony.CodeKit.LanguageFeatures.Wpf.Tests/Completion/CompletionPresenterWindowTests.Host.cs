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
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionTestHelpers;
using TextRange = Nickelony.CodeKit.Text.TextRange;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

/// <summary>
/// Covers the completion window's host-composition and interaction branches: a click on an inline-based item template,
/// the activatable-window option, a bare <see cref="TextArea"/> host without a <see cref="TextEditor"/> wrapper,
/// and a missing or detached document.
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

					CompletionPopup completionWindow =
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
				documentUri: TestDocumentUri,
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
				documentUri: TestDocumentUri,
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
	public void LeftClickOnAnItem_SelectsItAndLeavesTheKeyboardFocusInTheEditor()
	{
		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("alpha"), CreateItem("beta")], TextRange.FromBounds(0, 0)));

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					CompletionWindowTestHelpers.HoldFocus(completionWindow);
					completionWindow.Frame.UpdateLayout();

					ListBox listBox = completionWindow.CompletionList.ListBox;
					DispatcherTestHelpers.PumpUntil(() => listBox.ItemContainerGenerator.ContainerFromIndex(1) is not null);

					var item = (ListBoxItem)listBox.ItemContainerGenerator.ContainerFromIndex(1);

					// The pointer presses and releases the item the way the input system reports it: a tunneling and a bubbling event for each.
					foreach (
						RoutedEvent routedEvent in new[]
						{
							Mouse.PreviewMouseDownEvent,
							Mouse.MouseDownEvent,
							Mouse.PreviewMouseUpEvent,
							Mouse.MouseUpEvent,
						}
					)
					{
						item.RaiseEvent(
							new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = routedEvent, Source = item }
						);
					}

					Assert.AreSame(item.DataContext, listBox.SelectedItem);
					Assert.IsTrue(completionWindow.TextArea.IsKeyboardFocused);
					Assert.IsTrue(hosted.Presenter.IsWindowOpen);
				}
			}
		}
	}

	[TestMethod]
	public void TypingWhileTheListIsOpen_FiltersTheListAndKeepsTheKeyboardFocusInTheEditor()
	{
		(
			TextEditor Editor,
			CompletionController Controller,
			CompletionWindowPresenter Presenter,
			HostWindow HostWindow,
			CompletionPresenter Completion
		) hosted = CreateHostedEditorController(text: "al");

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					hosted.Editor.CaretOffset = 2;

					Assert.IsTrue(
						hosted.Completion.OpenOrRefresh([CreateItem("alpha"), CreateItem("alto"), CreateItem("beta")], TextRange.FromBounds(0, 2))
					);

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					CompletionWindowTestHelpers.HoldFocus(completionWindow);

					CompletionInputTestHelpers.TypeThroughInputRoute(hosted.Editor, "p");

					// The typed letter went to the editor, the list followed it, and the popup never took the focus.
					Assert.AreEqual("alp", hosted.Editor.Text);
					Assert.IsTrue(hosted.Presenter.IsWindowOpen);
					Assert.AreEqual(1, completionWindow.CompletionList.ListBox.Items.Count);
					Assert.IsTrue(hosted.Editor.TextArea.IsKeyboardFocused);
					Assert.AreSame(hosted.Editor.TextArea, Keyboard.FocusedElement);
				}
			}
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

					CompletionPopup completionWindow =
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
