using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
#if AVALONIA
using Avalonia;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionPresenterTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionPresenterTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>Covers the completion popup presenter's lifecycle and closure reporting.</summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class CompletionPopupPresenterTests
{
	[TestMethod]
	public void Create_WithHeightCap_CreatesUntrackedPopupWithHeightCap()
	{
		(CompletionPopupPresenter presenter, HostWindow hostWindow) = CreateHostedPresenter();

		using (hostWindow)
		{
			CompletionPopup window = presenter.Create(CompletionPopupOptions.Default.MaxHeight);

			// A created but not yet shown window is not tracked.
			Assert.IsFalse(presenter.IsPopupOpen);
			Assert.IsNull(presenter.ActivePopup);

			// The window is created with the shared completion popup height cap; the controller sizes the
			// width from the measured items before showing the window, so the initial width is the engine's
			// metadata (deliberately not pinned here, because this package does not own it).
			Assert.AreEqual(300.0, GetFrameElement(window).MaxHeight);

			presenter.Show();

			Assert.IsTrue(presenter.IsPopupOpen);
			Assert.AreSame(window, presenter.ActivePopup);

			presenter.Close();

			Assert.IsFalse(presenter.IsPopupOpen);
			Assert.IsNull(presenter.ActivePopup);
		}
	}

	[TestMethod]
	public void Create_GivesTheFrameTheHeightCapAndTheKeyedLook()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor();

		var presenter = new CompletionPopupPresenter(editor.TextArea);

		using (hostWindow)
		{
			CompletionPopup window = presenter.Create(maxHeight: 250.0);

			var frame = GetFrameElement(window);

			Assert.AreEqual(250.0, frame.MaxHeight);
#if AVALONIA
			Assert.IsTrue(frame.Classes.Contains(LanguageFeaturesResourceKeys.CompletionPresenterPopupStyleClass));
#else
			Assert.IsNotNull(frame.Style);
#endif
		}
	}

	[TestMethod]
	public void IsPopupOpen_TracksPopupUntilItClosesItself()
	{
		(CompletionPopupPresenter presenter, HostWindow hostWindow) = CreateHostedPresenter();

		using (hostWindow)
		{
			CompletionPopup window = presenter.Create(CompletionPopupOptions.Default.MaxHeight);

			Assert.IsFalse(presenter.IsPopupOpen);

			presenter.Show();

			Assert.IsTrue(presenter.IsPopupOpen);
			Assert.AreSame(window, presenter.ActivePopup);
			Assert.IsTrue(IsShown(window));

			window.Close();

			// A window that closed itself is dropped from tracking.
			Assert.IsFalse(presenter.IsPopupOpen);
			Assert.IsNull(presenter.ActivePopup);
		}
	}

	[TestMethod]
	public void Close_WithTrackedPopup_ClosesItAndClearsTracking()
	{
		(CompletionPopupPresenter presenter, HostWindow hostWindow) = CreateHostedPresenter();

		using (hostWindow)
		{
			CompletionPopup window = presenter.Create(CompletionPopupOptions.Default.MaxHeight);
			presenter.Show();

			presenter.Close();

			Assert.IsFalse(presenter.IsPopupOpen);
			Assert.IsNull(presenter.ActivePopup);
			Assert.IsFalse(IsShown(window));
		}
	}

	[TestMethod]
	public void Create_TwiceWithoutShow_ClosesTheUnshownPopupAndCreatesANewOne()
	{
		(CompletionPopupPresenter presenter, HostWindow hostWindow) = CreateHostedPresenter();

		using (hostWindow)
		{
			CompletionPopup first = presenter.Create(CompletionPopupOptions.Default.MaxHeight);
			Func<bool> firstClosed = ObserveClosure(first);

			CompletionPopup second = presenter.Create(CompletionPopupOptions.Default.MaxHeight);

			// The created-but-unshown window is closed by the replacement instead of being stranded
			// untracked, and the replacement stays usable.
			Assert.AreNotSame(first, second);
			Assert.IsTrue(firstClosed(), "The created-but-unshown window must be closed by the replacement.");
			Assert.IsFalse(presenter.IsPopupOpen);
			Assert.IsNull(presenter.ActivePopup);

			presenter.Show();

			Assert.IsTrue(presenter.IsPopupOpen);
			Assert.AreSame(second, presenter.ActivePopup);

			presenter.Close();
		}
	}

	[TestMethod]
	public void Create_WhilePopupTracked_ClosesAndReportsItExactlyOnce()
	{
		(CompletionPopupPresenter presenter, HostWindow hostWindow) = CreateHostedPresenter();

		using (hostWindow)
		{
			int firstClosedCalls = 0;
			presenter.PopupClosed += (_, _) => firstClosedCalls++;
			CompletionPopup first = presenter.Create(CompletionPopupOptions.Default.MaxHeight);
			presenter.Show();

			// Replacing the tracked window closes it and raises the event for it exactly once.
			CompletionPopup second = presenter.Create(250.0);

			Assert.IsFalse(IsShown(first));
			Assert.AreEqual(1, firstClosedCalls, "Replacing a window raises the window-closed event exactly once.");
			Assert.AreEqual(250.0, GetFrameElement(second).MaxHeight);
			Assert.IsFalse(presenter.IsPopupOpen);

			presenter.Show();
			presenter.Close();
		}
	}

	[TestMethod]
	public void Show_PopupClosesItself_ReportsOnce()
	{
		(CompletionPopupPresenter presenter, HostWindow hostWindow) = CreateHostedPresenter();

		using (hostWindow)
		{
			int closedCalls = 0;
			presenter.PopupClosed += (_, _) => closedCalls++;
			CompletionPopup window = presenter.Create(CompletionPopupOptions.Default.MaxHeight);
			presenter.Show();

			window.Close();

			Assert.AreEqual(1, closedCalls);
			Assert.IsFalse(presenter.IsPopupOpen);
		}
	}

	[TestMethod]
	public void Close_TrackedPopup_ReportsThroughTheEventExactlyOnce()
	{
		(CompletionPopupPresenter presenter, HostWindow hostWindow) = CreateHostedPresenter();

		using (hostWindow)
		{
			int closedCalls = 0;
			presenter.PopupClosed += (_, _) => closedCalls++;
			CompletionPopup window = presenter.Create(CompletionPopupOptions.Default.MaxHeight);
			presenter.Show();

			presenter.Close();

			Assert.AreEqual(1, closedCalls);
			Assert.IsFalse(IsShown(window));

			// Closing again with nothing tracked is a no-op that reports nothing more.
			presenter.Close();

			Assert.AreEqual(1, closedCalls);
		}
	}

	[TestMethod]
	public void Close_ThrowingSubscriber_PropagatesToTheCloser()
	{
		(CompletionPopupPresenter presenter, HostWindow hostWindow) = CreateHostedPresenter();

		using (hostWindow)
		{
			presenter.PopupClosed += (_, _) => throw new InvalidOperationException("Subscriber failed.");
			presenter.Create(CompletionPopupOptions.Default.MaxHeight);
			presenter.Show();

			// The documented contract: a throwing subscriber propagates to whoever closed the window,
			// exactly like a throwing host callback on the close path, while the window stays untracked.
			InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(presenter.Close);

			Assert.AreEqual("Subscriber failed.", exception.Message);
			Assert.IsFalse(presenter.IsPopupOpen);
			Assert.IsNull(presenter.ActivePopup);
		}
	}

	[TestMethod]
	public void Show_WithoutCreatedPopup_IsANoOp()
	{
		(CompletionPopupPresenter presenter, HostWindow hostWindow) = CreateHostedPresenter();

		using (hostWindow)
		{
			int closedCalls = 0;
			presenter.PopupClosed += (_, _) => closedCalls++;

			presenter.Show();

			Assert.IsFalse(presenter.IsPopupOpen);
			Assert.IsNull(presenter.ActivePopup);

			// A second show with the same window still tracked keeps it tracked and reports nothing.
			CompletionPopup window = presenter.Create(CompletionPopupOptions.Default.MaxHeight);

			presenter.Show();
			presenter.Show();

			Assert.IsTrue(presenter.IsPopupOpen);
			Assert.AreSame(window, presenter.ActivePopup);
			Assert.AreEqual(0, closedCalls);

			// Close the created window so the test does not leave a live popup behind.
			presenter.Close();
			Assert.IsFalse(presenter.IsPopupOpen);
		}
	}

	[TestMethod]
	public void Close_AfterPopupClosedItself_ReportsNothingMore()
	{
		(CompletionPopupPresenter presenter, HostWindow hostWindow) = CreateHostedPresenter();

		using (hostWindow)
		{
			int closedCalls = 0;
			presenter.PopupClosed += (_, _) => closedCalls++;
			CompletionPopup window = presenter.Create(CompletionPopupOptions.Default.MaxHeight);
			presenter.Show();

			window.Close();
			presenter.Close();

			Assert.AreEqual(1, closedCalls, "A self-closed window must not be reported a second time by Close.");
			Assert.IsFalse(presenter.IsPopupOpen);
		}
	}

	[TestMethod]
	public void Show_FailingShow_DoesNotTrackPopupOrRaiseTheEvent()
	{
		(CompletionPopupPresenter presenter, HostWindow hostWindow) = CreateHostedPresenter(showPopup: CreateFailingShow());

		using (hostWindow)
		{
			int closedCalls = 0;
			presenter.PopupClosed += (_, _) => closedCalls++;

			ArrangeFailingShow(presenter);

			Assert.ThrowsExactly<InvalidOperationException>(presenter.Show);

			// A window that never became visible must not stay tracked and must not report a closure.
			Assert.IsFalse(presenter.IsPopupOpen);
			Assert.IsNull(presenter.ActivePopup);
			Assert.AreEqual(0, closedCalls);

			ReleaseAfterFailingShow(presenter);
		}
	}

	[TestMethod]
	public void Create_WithNegativeOrNonFiniteMaxHeight_ThrowsArgumentOutOfRangeException()
	{
		(CompletionPopupPresenter presenter, HostWindow hostWindow) = CreateHostedPresenter();

		using (hostWindow)
		{
			Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => presenter.Create(-1.0));
			Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => presenter.Create(double.NaN));
		}
	}

	[TestMethod]
	public void Close_OnCreatedNotShownPopup_ClosesWithoutRaisingTheEvent()
	{
		(CompletionPopupPresenter presenter, HostWindow hostWindow) = CreateHostedPresenter();

		using (hostWindow)
		{
			int closedEvents = 0;
			presenter.PopupClosed += (_, _) => closedEvents++;

			CompletionPopup window = presenter.Create(CompletionPopupOptions.Default.MaxHeight);

			// A window that was created but never shown does not raise the closure event when it is closed.
			presenter.Close();

			Assert.IsNull(presenter.ActivePopup);
			Assert.AreEqual(0, closedEvents);
			Assert.IsFalse(IsShown(window));
		}
	}

	private static (CompletionPopupPresenter Presenter, HostWindow HostWindow) CreateHostedPresenter(Action<CompletionPopup>? showPopup = null)
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor();
		return (CompletionTestHelpers.CreatePopupPresenter(editor, showPopup), hostWindow);
	}
}
