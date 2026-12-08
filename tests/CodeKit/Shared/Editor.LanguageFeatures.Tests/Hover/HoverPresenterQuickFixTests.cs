using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using AvaloniaEdit;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Hover;
using Nickelony.Testing;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Hover;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the quick-fix row of the hover popup: that it joins the popup of a diagnostic only when the host
/// answers that the diagnostic has quick fixes, that the answer never holds the popup back, that an answer of a popup
/// that moved on is dropped, and that activating the row replaces the popup with the quick fixes at the place
/// the popup had.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class HoverPresenterQuickFixTests
{
	private const string Text = "first line\nsecond line\nthird line";
	private const string DefaultLabel = "Quick Fix...";

	private static readonly Diagnostic s_diagnostic = new(DiagnosticSeverity.Warning, "warning", new TextRange(0, 5));

	private static readonly Diagnostic s_other = new(DiagnosticSeverity.Error, "error", new TextRange(11, 6));

	[TestMethod]
	public void Show_DiagnosticWhoseQuickFixesAreFound_AddsTheRowBelowTheContent()
	{
		using var host = new QuickFixHost();

		host.Presenter.Show(null, s_diagnostic, 0);

		Assert.IsTrue(host.Presenter.IsOpen);
		Assert.DoesNotContain(DefaultLabel, HoverQuickFixTestHelpers.TextOf(host.Content));

		host.Answers.Single().SetResult(true);
		DispatcherTestHelpers.PumpUntilIdle();

		string text = HoverQuickFixTestHelpers.TextOf(host.Content);

		Assert.IsTrue(text.StartsWith("content", StringComparison.Ordinal));
		Assert.IsTrue(text.EndsWith(DefaultLabel, StringComparison.Ordinal));
	}

	[TestMethod]
	public void Show_DiagnosticWithoutQuickFixes_ShowsNoRow()
	{
		using var host = new QuickFixHost();

		host.Presenter.Show(null, s_diagnostic, 0);
		host.Answers.Single().SetResult(false);
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsTrue(host.Presenter.IsOpen);
		Assert.AreEqual("content", HoverQuickFixTestHelpers.TextOf(host.Content));
	}

	[TestMethod]
	public void Show_DiagnosticWhoseAnswerFails_ShowsNoRowAndKeepsThePopup()
	{
		using var host = new QuickFixHost();

		host.Presenter.Show(null, s_diagnostic, 0);
		host.Answers.Single().SetException(new InvalidOperationException("The server went away."));
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsTrue(host.Presenter.IsOpen);
		Assert.AreEqual("content", HoverQuickFixTestHelpers.TextOf(host.Content));
	}

	[TestMethod]
	public void Show_DiagnosticWhoseAnswerFails_LogsTheFaultAsAWarning()
	{
		using var host = new QuickFixHost();

		host.Presenter.Show(null, s_diagnostic, 0);
		host.Answers.Single().SetException(new InvalidOperationException("The server went away."));
		DispatcherTestHelpers.PumpUntilIdle();

		RecordingLogger.LogEntry entry = Assert.ContainsSingle(host.Logger.Entries);

		Assert.AreEqual(1013, entry.EventId.Id);
		Assert.AreEqual("HoverQuickFixLookupFailed", entry.EventId.Name);
		Assert.AreEqual(LogLevel.Warning, entry.Level);
		Assert.AreEqual("The server went away.", entry.ExceptionMessage);
	}

	[TestMethod]
	public void Show_DiagnosticWhoseHookThrows_LogsTheFaultAndShowsNoRow()
	{
		using var host = new QuickFixHost(lookupFailure: new InvalidOperationException("The hook threw."));

		host.Presenter.Show(null, s_diagnostic, 0);
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsTrue(host.Presenter.IsOpen);
		Assert.AreEqual("content", HoverQuickFixTestHelpers.TextOf(host.Content));
		Assert.AreEqual(1013, Assert.ContainsSingle(host.Logger.Entries).EventId.Id);
	}

	[TestMethod]
	public void Show_DiagnosticWhoseAnswerIsCanceledByAnotherContent_LogsNothing()
	{
		using var host = new QuickFixHost();

		host.Presenter.Show(null, s_diagnostic, 0);
		host.Presenter.Show(null, s_other, 11);
		host.Answers[0].SetCanceled(host.Tokens[0]);
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsEmpty(host.Logger.Entries);
	}

	[TestMethod]
	public void Show_DiagnosticWhoseAnswerIsPending_ShowsThePopupWithoutWaitingForIt()
	{
		using var host = new QuickFixHost();

		host.Presenter.Show(null, s_diagnostic, 0);

		Assert.IsTrue(host.Presenter.IsOpen);
		Assert.HasCount(1, host.Asked);
		Assert.IsFalse(host.Answers.Single().Task.IsCompleted);
	}

	[TestMethod]
	public void Show_HoverWithoutADiagnostic_AsksNothingAndShowsNoRow()
	{
		using var host = new QuickFixHost();

		host.Presenter.Show(new HoverInformation("hover"), null, 0);

		Assert.IsTrue(host.Presenter.IsOpen);
		Assert.IsEmpty(host.Asked);
		Assert.AreEqual("content", HoverQuickFixTestHelpers.TextOf(host.Content));
	}

	[TestMethod]
	public void Show_WithoutQuickFixHooks_ShowsTheContentAsTheHostBuiltIt()
	{
		using var host = new QuickFixHost(withHooks: false);

		host.Presenter.Show(null, s_diagnostic, 0);

		Assert.IsInstanceOfType<TextBlock>(host.Content);
		Assert.IsEmpty(host.Asked);
	}

	[TestMethod]
	public void Show_AnotherContentBeforeTheAnswer_DropsTheAnswerOfTheEarlierOne()
	{
		using var host = new QuickFixHost();

		host.Presenter.Show(null, s_diagnostic, 0);
		host.Presenter.Show(null, s_other, 11);

		Assert.HasCount(2, host.Asked);
		Assert.IsTrue(host.Tokens[0].IsCancellationRequested);
		Assert.IsFalse(host.Tokens[1].IsCancellationRequested);

		host.Answers[0].SetResult(true);
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.DoesNotContain(DefaultLabel, HoverQuickFixTestHelpers.TextOf(host.Content));

		host.Answers[1].SetResult(true);
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.Contains(DefaultLabel, HoverQuickFixTestHelpers.TextOf(host.Content));
	}

	[TestMethod]
	public void Hide_BeforeTheAnswer_CancelsTheRequestAndAddsNothingWhenItAnswers()
	{
		using var host = new QuickFixHost();

		host.Presenter.Show(null, s_diagnostic, 0);
		host.Presenter.Hide();

		Assert.IsTrue(host.Tokens.Single().IsCancellationRequested);

		host.Answers.Single().SetResult(true);
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsFalse(host.Presenter.IsOpen);
	}

	[TestMethod]
	public void Escape_BeforeTheAnswer_CancelsTheRequest()
	{
		using var host = new QuickFixHost();

		host.Presenter.Show(null, s_diagnostic, 0);

		Assert.IsTrue(host.PressEscape());
		Assert.IsFalse(host.Presenter.IsOpen);
		Assert.IsTrue(host.Tokens.Single().IsCancellationRequested);
	}

	[TestMethod]
	public void TypedText_BeforeTheAnswer_CancelsTheRequest()
	{
		using var host = new QuickFixHost();

		host.Presenter.Show(null, s_diagnostic, 0);
		host.Editor.TextArea.PerformTextInput("x");

		Assert.IsFalse(host.Presenter.IsOpen);
		Assert.IsTrue(host.Tokens.Single().IsCancellationRequested);
	}

	[TestMethod]
	public void Dispose_BeforeTheAnswer_CancelsTheRequest()
	{
		using var host = new QuickFixHost();

		host.Presenter.Show(null, s_diagnostic, 0);
		host.Presenter.Dispose();

		Assert.IsTrue(host.Tokens.Single().IsCancellationRequested);

		host.Answers.Single().SetResult(true);
		DispatcherTestHelpers.PumpUntilIdle();
	}

	[TestMethod]
	public void RowActivation_ClosesThePopupAndOpensTheQuickFixesOfTheDiagnosticAtThePlaceThePopupHad()
	{
		using var host = new QuickFixHost();

		host.Presenter.Show(null, s_diagnostic, 0);
		host.Answers.Single().SetResult(true);
		DispatcherTestHelpers.PumpUntilIdle();

		Rect anchor = host.Anchor;
		object? content = host.Content;

		HoverQuickFixTestHelpers.ActivateRow(content);
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.HasCount(1, host.Opened);
		Assert.AreSame(s_diagnostic, host.Opened[0].Diagnostic);
		Assert.AreEqual(anchor.BottomLeft, host.Opened[0].Origin);
		Assert.IsFalse(host.OpenedWhilePopupWasOpen);
		Assert.IsFalse(host.Presenter.IsOpen);
	}

	[TestMethod]
	public void RowActivation_ClosesThePopupAtOnceAndCallsTheOpeningHookAfterTheActivationEnded()
	{
		using var host = new QuickFixHost();

		host.Presenter.Show(null, s_diagnostic, 0);
		host.Answers.Single().SetResult(true);
		DispatcherTestHelpers.PumpUntilIdle();

		HoverQuickFixTestHelpers.ActivateRow(host.Content);

		Assert.IsFalse(host.Presenter.IsOpen);
		Assert.IsEmpty(host.Opened);

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.HasCount(1, host.Opened);
	}

	[TestMethod]
	public void RowActivation_ActivatedAgainBeforeTheHookRuns_OpensTheQuickFixesOnce()
	{
		using var host = new QuickFixHost();

		host.Presenter.Show(null, s_diagnostic, 0);
		host.Answers.Single().SetResult(true);
		DispatcherTestHelpers.PumpUntilIdle();

		object? content = host.Content;

		HoverQuickFixTestHelpers.ActivateRow(content);
		HoverQuickFixTestHelpers.ActivateRow(content);

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.HasCount(1, host.Opened);
	}

	[TestMethod]
	public void Dispose_AfterTheRowActivationAndBeforeTheHookRuns_OpensNothing()
	{
		using var host = new QuickFixHost();

		host.Presenter.Show(null, s_diagnostic, 0);
		host.Answers.Single().SetResult(true);
		DispatcherTestHelpers.PumpUntilIdle();

		HoverQuickFixTestHelpers.ActivateRow(host.Content);
		host.Presenter.Dispose();
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsEmpty(host.Opened);
	}

	[TestMethod]
	public void RowActivation_WhenTheOpeningHookThrows_ContainsTheFaultLogsItAndLeavesThePopupClosed()
	{
		using var host = new QuickFixHost(openFailure: new InvalidOperationException("The menu failed."));

		host.Presenter.Show(null, s_diagnostic, 0);
		host.Answers.Single().SetResult(true);
		DispatcherTestHelpers.PumpUntilIdle();

		HoverQuickFixTestHelpers.ActivateRow(host.Content);
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsFalse(host.Presenter.IsOpen);

		RecordingLogger.LogEntry entry = Assert.ContainsSingle(host.Logger.Entries);

		Assert.AreEqual(1014, entry.EventId.Id);
		Assert.AreEqual("HoverQuickFixOpenFailed", entry.EventId.Name);
		Assert.AreEqual(LogLevel.Warning, entry.Level);
		Assert.AreEqual("The menu failed.", entry.ExceptionMessage);
	}

	[TestMethod]
	public void RowActivation_WhenTheOpeningHookAnswersFalse_LogsNothing()
	{
		using var host = new QuickFixHost(openResult: false);

		host.Presenter.Show(null, s_diagnostic, 0);
		host.Answers.Single().SetResult(true);
		DispatcherTestHelpers.PumpUntilIdle();

		HoverQuickFixTestHelpers.ActivateRow(host.Content);
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.HasCount(1, host.Opened);
		Assert.IsFalse(host.Presenter.IsOpen);
		Assert.IsEmpty(host.Logger.Entries);
	}

	[TestMethod]
	public void Show_LabelOption_TextsTheRow()
	{
		using var host = new QuickFixHost(presentation: new HoverPresentationOptions { QuickFixLabel = "Fix it" });

		host.Presenter.Show(null, s_diagnostic, 0);
		host.Answers.Single().SetResult(true);
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsTrue(HoverQuickFixTestHelpers.TextOf(host.Content).EndsWith("Fix it", StringComparison.Ordinal));
	}

	[TestMethod]
	public void QuickFixLabel_BlankOrNull_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() => new HoverPresentationOptions { QuickFixLabel = " " });
		Assert.ThrowsExactly<ArgumentNullException>(() => new HoverPresentationOptions { QuickFixLabel = null! });
	}

	[TestMethod]
	public void QuickFixLabel_Default_IsQuickFixWithAnEllipsis() => Assert.AreEqual(DefaultLabel, HoverPresentationOptions.Default.QuickFixLabel);

	[TestMethod]
	public void Constructor_HookThatIsNull_Throws()
	{
		using var host = new PopupTestHost(Text);

		Assert.ThrowsExactly<ArgumentException>(() =>
			new HoverPresenter(
				textArea: host.Editor.TextArea,
				buildContent: static (_, _) => new TextBlock(),
				presentation: null,
				quickFixHooks: new HoverQuickFixHooks(HasQuickFixesAsync: null!, TryOpenQuickFixes: static (_, _) => true)
			)
		);

		Assert.ThrowsExactly<ArgumentException>(() =>
			new HoverPresenter(
				textArea: host.Editor.TextArea,
				buildContent: static (_, _) => new TextBlock(),
				presentation: null,
				quickFixHooks: new HoverQuickFixHooks(HasQuickFixesAsync: static (_, _) => Task.FromResult(true), TryOpenQuickFixes: null!)
			)
		);
	}

	private sealed class QuickFixHost : IDisposable
	{
		private readonly PopupTestHost _host;

		internal QuickFixHost(
			bool withHooks = true,
			HoverPresentationOptions? presentation = null,
			Exception? lookupFailure = null,
			Exception? openFailure = null,
			bool openResult = true
		)
		{
			_host = new PopupTestHost(Text);

			HoverQuickFixHooks? hooks = withHooks
				? new HoverQuickFixHooks(
					HasQuickFixesAsync: (diagnostic, token) =>
					{
						if (lookupFailure is not null)
							throw lookupFailure;

						var answer = new TaskCompletionSource<bool>();

						Asked.Add(diagnostic);
						Tokens.Add(token);
						Answers.Add(answer);

						return answer.Task;
					},

					TryOpenQuickFixes: (diagnostic, origin) =>
					{
						OpenedWhilePopupWasOpen = Presenter!.IsOpen;
						Opened.Add((diagnostic, origin));

						if (openFailure is not null)
							throw openFailure;

						return openResult;
					}
				)
				: null;

			Presenter = new HoverPresenter(
				textArea: _host.Editor.TextArea,
				buildContent: static (_, _) => new TextBlock { Text = "content" },
				presentation,
				quickFixHooks: hooks,
				logger: Logger
			);
		}

		internal RecordingLogger Logger { get; } = new();

		internal HoverPresenter Presenter { get; }

		internal TextEditor Editor => _host.Editor;

		internal List<Diagnostic> Asked { get; } = [];

		internal List<CancellationToken> Tokens { get; } = [];

		internal List<TaskCompletionSource<bool>> Answers { get; } = [];

		internal List<(Diagnostic Diagnostic, Point Origin)> Opened { get; } = [];

		internal bool OpenedWhilePopupWasOpen { get; private set; }

		internal object? Content => Presenter.Popup.Chrome.Content;

		internal Rect Anchor => PopupTestHost.AnchorOf(Presenter.Popup);

		internal bool PressEscape() => _host.PressEscape();

		public void Dispose()
		{
			Presenter.Dispose();
			_host.Dispose();
			Logger.Dispose();
		}
	}
}
