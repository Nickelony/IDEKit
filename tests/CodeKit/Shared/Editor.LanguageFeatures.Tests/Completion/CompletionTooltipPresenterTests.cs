using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.LanguageFeatures.Markup;
#if AVALONIA
using Avalonia.Controls;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using Nickelony.Toolkit.AsyncCoordination.Wpf;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the tooltip presenter's lifecycle branches: the stale-popup guards that keep an update or a late resolve
/// from writing into a tooltip whose popup is not the tracked one.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class CompletionTooltipPresenterTests
{
	[TestMethod]
	public void RunUpdate_WhenTheActivePopupIsNoLongerTracked_DoesNotWriteTheTooltip()
	{
		var logger = new RecordingLogger();
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("sample");

		using (hostWindow)
		{
			var completionPopup = new CompletionPopup(editor.TextArea);
			completionPopup.CompletionList.CompletionData.Add(new StubCompletionData("sample", "description"));
			completionPopup.Show();

			CompletionPopup? activePopup = completionPopup;
			var tooltipStates = new List<(object? Content, bool Visible)>();
			CompletionTooltipPresenterContext context = CreateContext(editor, () => activePopup, tooltipStates);

			using var presenter = new CompletionTooltipPresenter(
				context,
				placement: PlacementMode.Right,
				horizontalOffset: 10.0,
				hooks: null,
				resolveDebounceDelay: CreateFastDelay(),
				logger
			);

			presenter.Attach(completionPopup);

			CompletionPresenterTestHelpers.SelectItem(completionPopup, "sample");
			Assert.IsTrue(presenter.IsUpdatePending, "Selecting an item must schedule the debounced tooltip update.");

			// The selection change showed the description at once. The tracked popup vanishes before the debounce runs, and the update must
			// not write into its tooltip.
			(object? Content, bool Visible)[] shownAtOnce = [.. tooltipStates];
			activePopup = null;

			DispatcherTestHelpers.PumpUntil(() => !presenter.IsUpdatePending);

			Assert.AreSequenceEqual(shownAtOnce, tooltipStates, "An update whose popup is no longer tracked must not report tooltip state.");

			completionPopup.Close();
		}
	}

	[TestMethod]
	public void SelectionChange_WhenThePopupIsNotTheTrackedOne_BuildsNoMarkdown()
	{
		var logger = new RecordingLogger();
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("sample");

		using (hostWindow)
		{
			var completionPopup = new CompletionPopup(editor.TextArea);

			completionPopup.CompletionList.CompletionData.Add(
				new CompletionItemAdapter(new CompletionItem("sample") { Documentation = new MarkupContent("**docs**", MarkupKind.Markdown) })
			);

			completionPopup.Show();

			var markdownInputs = new List<string>();

			CompletionPopup? activePopup = null;
			CompletionTooltipPresenterContext context = CreateContext(editor, () => activePopup, []);

			using var presenter = new CompletionTooltipPresenter(
				context,
				placement: PlacementMode.Right,
				horizontalOffset: 10.0,

				hooks: new CompletionPresenterHooks
				{
					BuildMarkdownContent = markdown =>
					{
						markdownInputs.Add(markdown);
						return new Border();
					},
				},

				resolveDebounceDelay: CreateFastDelay(),
				logger
			);

			presenter.Attach(completionPopup);

			// The popup opens its list before it is tracked, so a selection change then belongs to no tracked popup's tooltip.
			CompletionPresenterTestHelpers.SelectItem(completionPopup, "sample");

			Assert.IsEmpty(markdownInputs);

			activePopup = completionPopup;

			completionPopup.CompletionList.ListBox.SelectedItem = null;
			completionPopup.CompletionList.ListBox.SelectedItem = completionPopup.CompletionList.CompletionData[0];

			Assert.HasCount(1, markdownInputs);

			completionPopup.Close();
		}
	}

	[TestMethod]
	public void RunUpdate_WhenTheActivePopupWasReplaced_DropsTheLateResolvedContent()
	{
		var logger = new RecordingLogger();

		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("sample");
		(TextEditor replacementEditor, HostWindow replacementHostWindow) = TestHost.ShowHostedEditor("sample");

		using (hostWindow)
		{
			using (replacementHostWindow)
			{
				var completionPopup = new CompletionPopup(editor.TextArea);
				completionPopup.CompletionList.CompletionData.Add(new StubCompletionData("sample", description: null));
				completionPopup.Show();

				// The replacement popup only needs to be a distinct tracked popup; the guard short-circuits on
				// the identity comparison before it reads anything from it.
				var replacementPopup = new CompletionPopup(replacementEditor.TextArea);

				var resolution = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
				CompletionPopup? activePopup = completionPopup;
				var tooltipStates = new List<(object? Content, bool Visible)>();
				CompletionTooltipPresenterContext context = CreateContext(editor, () => activePopup, tooltipStates);

				using var presenter = new CompletionTooltipPresenter(
					context,
					placement: PlacementMode.Right,
					horizontalOffset: 10.0,
					hooks: new CompletionPresenterHooks { ResolveDescriptionAsync = (_, _) => resolution.Task },
					resolveDebounceDelay: CreateFastDelay(),
					logger
				);

				presenter.Attach(completionPopup);

				CompletionPresenterTestHelpers.SelectItem(completionPopup, "sample");
				DispatcherTestHelpers.PumpUntil(() => !presenter.IsUpdatePending);

				// The null description already reported a hide decision, so the resolve is now in flight.
				Assert.HasCount(1, tooltipStates);
				Assert.IsNull(tooltipStates[0].Content);
				Assert.IsFalse(tooltipStates[0].Visible);

				// The tracked popup is replaced while the resolve is in flight; the late content must not be
				// written into the replaced popup's tooltip.
				activePopup = replacementPopup;
				resolution.TrySetResult("late resolved description");
				DispatcherTestHelpers.PumpUntilIdle();

				Assert.HasCount(1, tooltipStates, "A late resolve for a replaced popup must not write tooltip state.");

				completionPopup.Close();
			}
		}
	}

	[TestMethod]
	public void RunUpdate_ItemWithoutAResolveCallback_ResolvesNothingAndWritesTheTooltipOnce()
	{
		var logger = new RecordingLogger();
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("sample");

		using (hostWindow)
		{
			var completionPopup = new CompletionPopup(editor.TextArea);
			var plain = new CompletionItemAdapter(new CompletionItem("plain") { Documentation = "Plain text." });

			var resolvable = new CompletionItemAdapter(
				new CompletionItem("resolvable")
				{
					ResolveCallbackAsync = _ => Task.FromResult(new CompletionItem("resolvable") { Documentation = "Resolved text." }),
				}
			);

			completionPopup.CompletionList.CompletionData.Add(plain);
			completionPopup.CompletionList.CompletionData.Add(resolvable);

			completionPopup.Show();

			var tooltipStates = new List<(object? Content, bool Visible)>();
			CompletionTooltipPresenterContext context = CreateContext(editor, () => completionPopup, tooltipStates);

			using var presenter = new CompletionTooltipPresenter(
				context,
				placement: PlacementMode.Right,
				horizontalOffset: 10.0,
				hooks: null,
				resolveDebounceDelay: CreateFastDelay(),
				logger
			);

			presenter.Attach(completionPopup);

			completionPopup.CompletionList.ListBox.SelectedItem = plain;
			DispatcherTestHelpers.PumpUntil(() => !presenter.IsUpdatePending);
			DispatcherTestHelpers.PumpUntilIdle();

			// An item without a callback would only resolve to itself, so its update writes the tooltip once.
			Assert.HasCount(1, tooltipStates);
			Assert.AreEqual("Plain text.", tooltipStates[0].Content);

			tooltipStates.Clear();
			completionPopup.CompletionList.ListBox.SelectedItem = resolvable;

			DispatcherTestHelpers.PumpUntil(() => !presenter.IsUpdatePending);
			DispatcherTestHelpers.PumpUntil(() => tooltipStates.Count > 0 && tooltipStates[^1].Visible);

			DispatcherTestHelpers.PumpUntilIdle();

			// An item with one resolves, and the tooltip ends on the resolved text.
			Assert.AreEqual(("Resolved text.", true), tooltipStates[^1]);

			completionPopup.Close();
		}
	}

	private static TimeSpan CreateFastDelay() => TimeSpan.FromMilliseconds(1.0);

	private static CompletionTooltipPresenterContext CreateContext(
		TextEditor editor,
		Func<CompletionPopup?> getActivePopup,
		List<(object? Content, bool Visible)> tooltipStates
	)
	{
		return new(
			Dispatcher: UiDispatcher.From(editor.TextArea.Dispatcher),
			getActivePopup,
			SetTooltipState: (content, visible) => tooltipStates.Add((content, visible))
		);
	}
}
