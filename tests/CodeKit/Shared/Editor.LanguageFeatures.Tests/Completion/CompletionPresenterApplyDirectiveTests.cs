#if AVALONIA
using Avalonia.Media;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.Text;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows.Media;
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using Nickelony.CodeKit.Text;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class CompletionPresenterApplyDirectiveTests
{
	[TestMethod]
	public void ApplyDirective_ItemListEmptiedAfterConstruction_ReturnsFalseWithoutLogging()
	{
		var logger = new RecordingLogger();
		CompletionSession session = CreateController(CreateEditor(), logger: logger);

		try
		{
			// A caller-owned decision list can be emptied after construction; the controller must treat an
			// empty item list as a no-op without logging.
			var items = new List<CompletionItem> { new("stale") };
			var decision = new CompletionSessionDirective(false, items, new TextRange(0, 5));

			items.Clear();

			Assert.IsFalse(session.Completion.ApplyDirective(decision));

			Assert.IsEmpty(logger.Messages);
		}
		finally
		{
			session.Dispose();
		}
	}

	[TestMethod]
	public void ApplyDirective_NonEmptyItemsWithoutMapper_OpensPopupWithTheDefaultAdapter()
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					var item = new CompletionItem("sample") { Documentation = "Sample documentation." };
					var decision = CompletionSessionDirective.Open([item], TextRange.FromBounds(0, 5));

					// Without a host mapper the decision items go through the package's default adapter, so the
					// standard scenario needs no host glue.
					Assert.IsTrue(hosted.Completion.ApplyDirective(decision));

					CompletionPopup completionPopup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					CompletionItemAdapter[] adapters = [.. completionPopup.CompletionList.CompletionData.OfType<CompletionItemAdapter>()];

					Assert.HasCount(1, adapters);
					Assert.AreSame(item, adapters[0].Item);
					Assert.AreEqual("sample", adapters[0].Text);
					Assert.AreEqual("Sample documentation.", adapters[0].Description);
					Assert.AreEqual(0.0, adapters[0].Priority);
				}
			}
		}
	}

	[TestMethod]
	public void ApplyDirective_DefaultAdapter_CommitsTheInsertionText()
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(text: "sample");

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					var item = new CompletionItem("sample") { InsertText = "sample_insert" };
					Assert.IsTrue(hosted.Completion.ApplyDirective(CompletionSessionDirective.Open([item], TextRange.FromBounds(0, 6))));

					CompletionItemAdapter[] adapters =
					[
						.. hosted.Presenter.ActivePopup!.CompletionList.CompletionData.OfType<CompletionItemAdapter>(),
					];

					// Committing replaces the completion segment with the explicit insertion text.
					var segment = new TextSegment { StartOffset = 0, Length = 6 };
					adapters[0].Complete(hosted.Completion.PopupPresenter.ActivePopup!.TextArea, segment, EventArgs.Empty);
					Assert.AreEqual("sample_insert", hosted.Completion.PopupPresenter.ActivePopup!.TextArea.Document.Text);
				}
			}
		}
	}

	[TestMethod]
	public void ApplyDirective_PresentationCommitResolveTimeout_ReachesTheDefaultAdapters()
	{
		// A zero timeout never waits, so an item whose resolve is still pending commits as listed at once.
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(
				text: "sample",

				presentation: CompletionTestHelpers.CreatePresentation() with
				{
					CommitResolveTimeout = TimeSpan.Zero,
				}
			);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					var pending = new TaskCompletionSource<CompletionItem>(TaskCreationOptions.RunContinuationsAsynchronously);

					var item = new CompletionItem("sample")
					{
						InsertText = "sample_insert",
						ResolveBeforeCommit = true,
						ResolveCallbackAsync = _ => pending.Task,
					};

					Assert.IsTrue(hosted.Completion.ApplyDirective(CompletionSessionDirective.Open([item], TextRange.FromBounds(0, 6))));

					CompletionPopup popup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					CompletionItemAdapter[] adapters = [.. popup.CompletionList.CompletionData.OfType<CompletionItemAdapter>()];

					adapters[0].Complete(popup.TextArea, new TextSegment { StartOffset = 0, Length = 6 }, EventArgs.Empty);
					Assert.AreEqual("sample_insert", popup.TextArea.Document.Text);
				}
			}
		}
	}

	[TestMethod]
	public void ApplyDirective_ItemAdapterHooks_ShowTheHookImageAndAdjustTheCommit()
	{
		var image = new DrawingImage();

		var hooks = new CompletionPresenterHooks
		{
			ItemAdapterHooks = new CompletionItemAdapterHooks
			{
				GetImage = _ => image,
				AdjustInsertion = static (_, _, insertion) => insertion with { Text = insertion.Text + "()" },
			},
		};

		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(hooks, text: "sample");

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					var item = new CompletionItem("sample") { InsertText = "sample_insert" };
					Assert.IsTrue(hosted.Completion.ApplyDirective(CompletionSessionDirective.Open([item], TextRange.FromBounds(0, 6))));

					CompletionPopup popup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					CompletionItemAdapter[] adapters = [.. popup.CompletionList.CompletionData.OfType<CompletionItemAdapter>()];

					// The controller hands the hooks to each default adapter, so the popup shows the hook's image and the
					// commit goes through the hook's adjustment.
					Assert.HasCount(1, adapters);
					Assert.AreSame(image, adapters[0].Image);

					adapters[0].Complete(popup.TextArea, new TextSegment { StartOffset = 0, Length = 6 }, EventArgs.Empty);
					Assert.AreEqual("sample_insert()", popup.TextArea.Document.Text);
				}
			}
		}
	}

	[TestMethod]
	public void ApplyDirective_ItemAdapterHooks_GiveTheCommandOfACommittedItemATokenThatTheDisposalOfThePresenterCancels()
	{
		var tokens = new List<CancellationToken>();

		var hooks = new CompletionPresenterHooks
		{
			ItemAdapterHooks = new CompletionItemAdapterHooks
			{
				TryRunCommandAsync = (_, token) =>
				{
					tokens.Add(token);
					return Task.FromResult(true);
				},
			},
		};

		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(hooks, text: "sample");

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					var item = new CompletionItem("sample") { InsertText = "sample_insert", Command = new CodeActionCommand("Hint", "server.hint") };
					Assert.IsTrue(hosted.Completion.ApplyDirective(CompletionSessionDirective.Open([item], TextRange.FromBounds(0, 6))));

					CompletionPopup popup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					CompletionItemAdapter[] adapters = [.. popup.CompletionList.CompletionData.OfType<CompletionItemAdapter>()];

					adapters[0].Complete(popup.TextArea, new TextSegment { StartOffset = 0, Length = 6 }, EventArgs.Empty);

					CancellationToken token = Assert.ContainsSingle(tokens);

					Assert.IsTrue(token.CanBeCanceled);
					Assert.IsFalse(token.IsCancellationRequested);

					hosted.Completion.Dispose();

					Assert.IsTrue(token.IsCancellationRequested);
				}
			}
		}
	}

	[TestMethod]
	public void ApplyDirective_DefaultAdapter_WithoutInsertionText_CommitsTheLabel()
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(text: "sample");

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					var item = new CompletionItem("sample");
					Assert.IsTrue(hosted.Completion.ApplyDirective(CompletionSessionDirective.Open([item], TextRange.FromBounds(0, 6))));

					CompletionItemAdapter[] adapters =
					[
						.. hosted.Presenter.ActivePopup!.CompletionList.CompletionData.OfType<CompletionItemAdapter>(),
					];

					// Without an explicit insertion text the label is the insertion text.
					var segment = new TextSegment { StartOffset = 0, Length = 6 };
					adapters[0].Complete(hosted.Completion.PopupPresenter.ActivePopup!.TextArea, segment, EventArgs.Empty);
					Assert.AreEqual("sample", hosted.Completion.PopupPresenter.ActivePopup!.TextArea.Document.Text);
				}
			}
		}
	}

	[TestMethod]
	public void ApplyDirective_CloseDecision_ClosesOpenPopupAndReturnsFalse()
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([new StubCompletionData("sample")], TextRange.FromBounds(0, 5)));
					Assert.IsTrue(hosted.Controller.CurrentPresentation.IsListVisible);

					Assert.IsFalse(hosted.Completion.ApplyDirective(CompletionSessionDirective.Close));

					// A close decision closes the popup without opening a new one.
					Assert.IsFalse(hosted.Controller.CurrentPresentation.IsListVisible);
					Assert.IsNull(hosted.Presenter.ActivePopup);
				}
			}
		}
	}

	[TestMethod]
	public void ApplyDirective_CloseWithItems_ClosesTheOldPopupAndOpensTheNewOne()
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			using (hosted.Controller)
			{
				Assert.IsTrue(hosted.Completion.OpenOrRefresh([new StubCompletionData("sample")], TextRange.FromBounds(0, 5)));

				CompletionPopup oldPopup =
					hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

				// A decision can both close and open; the close is applied first, so the previous popup is
				// closed even though the replacement uses the same replacement start.
				var decision = new CompletionSessionDirective(
					shouldClose: true,
					items: [new CompletionItem("second")],
					replacementRange: new TextRange(0, 5)
				);

				Assert.IsTrue(hosted.Completion.ApplyDirective(decision));

				CompletionPopup newPopup =
					hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The replacement completion popup was not tracked.");

				Assert.AreNotSame(oldPopup, newPopup);
				Assert.IsFalse(oldPopup.IsOpen);
				Assert.IsTrue(newPopup.IsOpen);
			}
		}
	}

	[TestMethod]
	public void ApplyDirective_ItemFactoryHookReturningNull_ThrowsInvalidOperationException()
	{
		CompletionSession session = CompletionTestHelpers.CreateController(
			CompletionTestHelpers.CreateEditor(),
			hooks: new CompletionPresenterHooks { CompletionDataFactory = _ => null! }
		);

		try
		{
			var decision = CompletionSessionDirective.Open([new CompletionItem("sample")], TextRange.FromBounds(0, 5));

			// A null factory result violates the factory contract rather than a parameter, so the failure is
			// reported as an invalid operation that names the offending item.
			InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => session.Completion.ApplyDirective(decision));

			Assert.Contains("sample", exception.Message);
		}
		finally
		{
			session.Dispose();
		}
	}

	[TestMethod]
	public void ApplyDirective_ItemsWithHookMapper_OpensPopupWithMappedItems()
	{
		var mappedItem = new StubCompletionData("sample");

		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(hooks: new CompletionPresenterHooks { CompletionDataFactory = _ => mappedItem });

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					var decision = CompletionSessionDirective.Open([new CompletionItem("sample")], TextRange.FromBounds(0, 5));

					// The hook is the controller's only item-mapping hook, so the mapped instance is what the
					// popup displays.
					Assert.IsTrue(hosted.Completion.ApplyDirective(decision));

					CompletionPopup completionPopup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					Assert.HasCount(1, completionPopup.CompletionList.CompletionData);
					Assert.AreSame(mappedItem, completionPopup.CompletionList.CompletionData[0]);
				}
			}
		}
	}
}
