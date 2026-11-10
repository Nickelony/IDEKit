using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.Editor.Media;
using Nickelony.CodeKit.LanguageFeatures.Controllers.SignatureHelp;
using Nickelony.CodeKit.LanguageFeatures.SignatureHelp;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIAEDIT
using AvaloniaEdit;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Popups;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.SignatureHelp;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using PopupContent = Avalonia.Controls.Control;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Popups;
using Nickelony.CodeKit.LanguageFeatures.Wpf.SignatureHelp;
using Nickelony.CodeKit.Editor.Wpf.Media;
using PopupContent = System.Windows.FrameworkElement;
#endif // AVALONIAEDIT

namespace Nickelony.Samples;

/// <summary>Shows the signature of the called function below the caret of one editor while the caret is inside the argument list.</summary>
/// <remarks>
/// The factory opens the help on the provider's trigger characters and follows the caret through the call, and the presenter closes the popup,
/// so this type builds the content.
/// </remarks>
internal sealed class SampleSignatureHelp : IDisposable
{
	private readonly TextEditor _editor;
	private readonly string _fenceLanguage;
	private readonly SignatureHelpPresenter _presenter;
	private readonly SignatureHelpController? _controller;

	private SampleTheme _theme;

	/// <param name="editor">The editor whose caret the popup follows.</param>
	/// <param name="provider">Answers the requests and names the characters that start them, or <see langword="null"/> to show no help.</param>
	/// <param name="documentUri">The URI of the edited document, which every request carries.</param>
	/// <param name="theme">The look of the popup.</param>
	/// <param name="logger">Receives the controller's contained failures, or <see langword="null"/> to log nothing.</param>
	internal SampleSignatureHelp(TextEditor editor, ISignatureHelpProvider? provider, DocumentUri documentUri, SampleTheme theme, ILogger? logger = null)
	{
		_editor = editor;
		_fenceLanguage = SampleMarkdown.FenceLanguageOf(documentUri);
		_theme = theme;
		_presenter = new SignatureHelpPresenter(editor.TextArea, BuildContent, new SignatureHelpPresentationOptions { Theme = PopupTheme(theme) });

		if (provider is null)
			return;

		_controller = SignatureHelpControllerFactory.Create(
			textArea: editor.TextArea,
			provider,
			presenter: _presenter,
			buildRequest: (offset, context) => new SignatureHelpRequest(documentUri, documentText: _editor.Text, caretOffset: offset, context),
			logger: logger
		);
	}

	/// <summary>Whether the popup is showing.</summary>
	internal bool IsVisible => _presenter.IsOpen;

	/// <summary>Asks for signature help at the caret.</summary>
	/// <returns><see langword="true"/> when the provider answered a signature; otherwise, <see langword="false"/>.</returns>
	internal Task<bool> RequestAsync() => _controller?.RequestAsync(_editor.CaretOffset) ?? Task.FromResult(false);

	internal void ApplyTheme(SampleTheme theme)
	{
		_theme = theme;
		_presenter.Theme = PopupTheme(theme);
	}

	public void Dispose()
	{
		_controller?.Dispose();
		_presenter.Dispose();
	}

	private static FeaturePopupTheme PopupTheme(SampleTheme theme)
	{
		return FeaturePopupTheme.Default with { Background = theme.Surface.ToBrush(), BorderBrush = theme.Border.ToBrush() };
	}

	private PopupContent BuildContent(SignatureHelpInformation information)
	{
		SignatureInformation signature = information.ActiveSignature;
		List<string> parts = [SampleMarkdown.Fence(signature.Label, _fenceLanguage)];

		// The parameter under the caret leads, because it is what the user types next.
		if (information.ActiveParameterIndex is int index && index < signature.Parameters.Count)
		{
			ParameterInformation parameter = signature.Parameters[index];
			parts.Add($"**{parameter.Label}**{(parameter.Documentation is { } documentation ? $": {documentation.Value}" : string.Empty)}");
		}

		if (signature.Documentation is { } summary)
			parts.Add(summary.Value);

		return SampleMarkdown.Render(string.Join("\n\n", parts), _theme);
	}
}
