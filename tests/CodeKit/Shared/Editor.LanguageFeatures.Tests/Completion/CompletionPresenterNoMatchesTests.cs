#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.Text;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using Nickelony.CodeKit.Text;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies how an answer that the typed word filtered out completely leaves the popup,
/// which depends on whether the presenter filters its list.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class CompletionPresenterNoMatchesTests
{
	// The request offset is the end of "string.", where a server names the members of the table.
	private const string MemberAccess = "string.";

	[TestMethod]
	public void ApplyDirective_NoMatchesWhileTheListIsNotFiltered_ClosesThePopup()
	{
		using var session = OpenPopup(filtersList: false);

		Assert.IsFalse(session.Hosted.Completion.ApplyDirective(CompletionSessionDirective.NoMatches));

		Assert.IsNull(session.Hosted.Presenter.ActivePopup);
		Assert.IsFalse(session.Hosted.Controller.CurrentPresentation.IsListVisible);
	}

	[TestMethod]
	public void ApplyDirective_NoMatchesWhileTheListIsFiltered_LeavesThePopupToTheEngine()
	{
		using var session = OpenPopup(filtersList: true);

		Assert.IsFalse(session.Hosted.Completion.ApplyDirective(CompletionSessionDirective.NoMatches));

		Assert.IsNotNull(session.Hosted.Presenter.ActivePopup);
	}

	[TestMethod]
	public void RequestAsync_WordThatMatchesNothingWhileTheListIsNotFiltered_ClosesThePopup()
	{
		using var session = OpenPopup(filtersList: false);

		session.Hosted.Editor.TextArea.PerformTextInput("z");

		Task<bool> request = session.Hosted.Controller.RequestAsync();
		DispatcherTestHelpers.PumpUntil(() => request.IsCompleted);

		// The three items do not match the word "z", and the engine does not filter the list, so nothing else would remove them.
		Assert.IsFalse(request.GetAwaiter().GetResult());
		Assert.IsNull(session.Hosted.Presenter.ActivePopup);
	}

	private static Session OpenPopup(bool filtersList)
	{
		var provider = ScriptedCompletionProvider.Answering("byte", "rep", "find");

		// A long debounce keeps the requests that the typed letters schedule from superseding the ones the test starts.
		var hosted = CreateHostedEditorController(
			options: s_fastOptions with
			{
				RequestDebounceDelay = TimeSpan.FromHours(1.0),
			},

			text: MemberAccess,
			configureEditor: editor => editor.TextArea.Caret.Offset = MemberAccess.Length,

			presentation: CreatePresentation() with
			{
				FiltersList = filtersList,
			},

			provider: provider
		);

		Task<bool> first = hosted.Controller.RequestAsync();
		DispatcherTestHelpers.PumpUntil(() => first.IsCompleted);

		Assert.IsNotNull(hosted.Presenter.ActivePopup);

		return new Session(hosted);
	}

	private sealed class Session(
		(
			TextEditor Editor,
			CompletionController Controller,
			CompletionPopupPresenter Presenter,
			HostWindow HostWindow,
			CompletionPresenter Completion
		) hosted
	) : IDisposable
	{
		internal (
			TextEditor Editor,
			CompletionController Controller,
			CompletionPopupPresenter Presenter,
			HostWindow HostWindow,
			CompletionPresenter Completion
		) Hosted { get; } = hosted;

		public void Dispose()
		{
			Hosted.Controller.Dispose();
			Hosted.Completion.Dispose();
			Hosted.HostWindow.Dispose();
		}
	}
}
