using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Hover;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.Markdown;
using Nickelony.Toolkit.ColorSpaces;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Hover;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using PopupContent = Avalonia.Controls.Control;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Hover;
using Nickelony.CodeKit.Editor.Wpf.Media;
using PopupContent = System.Windows.FrameworkElement;
#endif // AVALONIA

namespace Nickelony.Samples;

/// <summary>
/// Shows the hover of the word under the pointer of one editor, and the diagnostic there, as Markdown in a popup.
/// </summary>
/// <remarks>
/// The controller asks for a hover once the pointer rests over the text, and the presenter places,
/// hides and closes the popup, so this type only builds the content. The code of a diagnostic opens its documentation
/// in the browser, and a related place of a diagnostic selects its text in this editor or opens its document.
/// A diagnostic that has quick fixes gets a row below its text that opens them.
/// </remarks>
internal sealed class SampleHover : IDisposable
{
	private readonly TextEditor _editor;
	private readonly DocumentUri _documentUri;
	private readonly Func<DefinitionLocation, CancellationToken, Task<bool>>? _tryNavigateToOtherDocumentAsync;
	private readonly Func<int, Diagnostic?> _findDiagnostic;
	private readonly HoverPresenter _presenter;
	private readonly HoverController _controller;

	private SampleTheme _theme;

	/// <param name="editor">The editor whose pointer the hover follows.</param>
	/// <param name="provider">
	/// Answers the hover requests, or <see langword="null"/> to show the diagnostic under the pointer and nothing else.
	/// </param>
	/// <param name="documentUri">The URI of the edited document, which every request carries.</param>
	/// <param name="findDiagnostic">
	/// Returns the diagnostic at an offset, which the popup shows where the provider answers nothing.
	/// </param>
	/// <param name="theme">The token theme of the code blocks of the Markdown it renders.</param>
	/// <param name="restDelay">How long the pointer rests over a name before the hover shows.</param>
	/// <param name="tryNavigateToOtherDocumentAsync">
	/// Shows a related place of a diagnostic that lies in another document, or <see langword="null"/> to report
	/// such a place as not shown.
	/// </param>
	/// <param name="logger">
	/// Receives the contained failures of the controller and of the presenter, or <see langword="null"/> to log nothing.
	/// </param>
	/// <param name="quickFixHooks">
	/// The hooks that add a row to the popup of a diagnostic that opens its quick fixes,
	/// or <see langword="null"/> to show no row.
	/// </param>
	internal SampleHover(
		TextEditor editor,
		IHoverProvider? provider,
		DocumentUri documentUri,
		Func<int, Diagnostic?> findDiagnostic,
		SampleTheme theme,
		TimeSpan restDelay,
		Func<DefinitionLocation, CancellationToken, Task<bool>>? tryNavigateToOtherDocumentAsync = null,
		ILogger? logger = null,
		HoverQuickFixHooks? quickFixHooks = null
	)
	{
		_editor = editor;
		_documentUri = documentUri;
		_tryNavigateToOtherDocumentAsync = tryNavigateToOtherDocumentAsync;
		_findDiagnostic = findDiagnostic;
		_theme = theme;

		_presenter = new HoverPresenter(
			textArea: editor.TextArea,
			BuildContent,
			presentation: new HoverPresentationOptions { KeepOpenOverPopup = true },
			quickFixHooks,
			logger
		);

		_controller = HoverControllerFactory.Create(
			textArea: editor.TextArea,
			provider,

			hooks: new HoverControllerHooks
			{
				// The diagnostic travels with the decision, so the controller can show it when the provider has no hover for the offset.
				BuildDecision = offset => HoverDecision.ForOffset(offset, _findDiagnostic(offset)),
				BuildRequest = provider is null ? null : offset => new HoverRequest(documentUri, editor.Text, offset),
				ShowHover = _presenter.Show,
			},

			options: new HoverPointerOptions { RestDelay = restDelay },
			logger
		);
	}

	/// <summary>How long the pointer rests over a name before its hover shows.</summary>
	internal TimeSpan RestDelay
	{
		set => _controller.RestDelay = value;
	}

	internal void ApplyTheme(SampleTheme theme) => _theme = theme;

	public void Dispose()
	{
		_controller.Dispose();
		_presenter.Dispose();
	}

	// The hover and the diagnostic under the pointer render as one document, the diagnostic last, as editors commonly show them.
	private PopupContent BuildContent(HoverInformation? information, Diagnostic? diagnostic)
	{
		List<string> parts = [];

		if (information is not null)
			parts.Add(information.Content.Value);

		if (diagnostic is not null)
			parts.Add(DiagnosticHoverOperations.BuildMarkdown(diagnostic));

		return SampleMarkdown.Render(string.Join("\n\n", parts), _theme, diagnostic is null ? null : LinkOptions(diagnostic));
	}

	// The related places of a diagnostic are links of their own scheme, which the renderer lists as openable so that a click reaches the callback.
	private MarkdownRenderOptions LinkOptions(Diagnostic diagnostic)
	{
		return new MarkdownRenderOptions
		{
			SupportedLinkSchemes = new HashSet<string>(MarkdownRenderOptions.Default.SupportedLinkSchemes)
			{
				DiagnosticHoverOperations.RelatedInformationScheme,
			},

			TryOpenLink = link => OpenRelatedInformation(diagnostic, link),
			TryOpenLinkFallback = OpenInBrowser,
		};
	}

	private bool OpenRelatedInformation(Diagnostic diagnostic, Uri link)
	{
		if (!DiagnosticHoverOperations.TryGetRelatedInformation(diagnostic, link, out DiagnosticRelatedInformation? related))
			return false;

		_presenter.Hide();

		return _editor
			.GetCodeEditor()
			.NavigateToRelatedInformation(
				_documentUri,
				related,

				tryNavigateToOtherDocument: other =>
				{
					if (_tryNavigateToOtherDocumentAsync is null)
						return false;

					_ = _tryNavigateToOtherDocumentAsync(new DefinitionLocation(other.Range, other.DocumentUri), CancellationToken.None);
					return true;
				}
			);
	}

	private static bool OpenInBrowser(Uri link)
	{
		_ = Process.Start(new ProcessStartInfo(link.AbsoluteUri) { UseShellExecute = true });
		return true;
	}
}
