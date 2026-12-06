using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Formatting;
using Nickelony.CodeKit.LanguageFeatures.Formatting;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Formatting;

#else
using ICSharpCode.AvalonEdit;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Formatting;

#endif // AVALONIA

/// <summary>Formats on type for the control of an engine, which reads the engine's text input.</summary>
public static class FormattingServiceExtensions
{
	/// <summary>
	/// Formats around the caret whenever one of the provider's trigger characters is typed, until the subscription
	/// is disposed.
	/// </summary>
	/// <param name="service">The service that asks the provider and applies the answer.</param>
	/// <param name="editor">The control whose typed characters trigger the formatting.</param>
	/// <param name="documentUri">The URI of the document that the provider's edits address.</param>
	/// <param name="provider">
	/// The provider that answers the requests. When it implements <see cref="IOnTypeFormattingTriggerCharacters"/>,
	/// its characters trigger the formatting, and a provider without the interface triggers on no character.
	/// </param>
	/// <param name="optionsFactory">Reads the tab size and indentation choice each time a request is made.</param>
	/// <param name="logger">
	/// An optional logger for a fault of the provider or of the apply step that <paramref name="reportFault"/> does not receive.
	/// </param>
	/// <param name="reportFault">
	/// Receives a fault of the provider or of the apply step, which the subscription contains because no caller
	/// awaits a request, or <see langword="null"/> to log it through <paramref name="logger"/> as a warning. It runs on the editor's thread.
	/// </param>
	/// <returns>The subscription, whose disposal detaches the editor and cancels the request in flight.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="service"/>, <paramref name="editor"/>, <paramref name="documentUri"/>,
	/// <paramref name="provider"/> or <paramref name="optionsFactory"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A typed character that is not a trigger asks nothing, and a later trigger
	/// cancels the request of the earlier one. The subscription must be created and disposed on the editor's thread,
	/// and it follows one document: after the editor replaces its document, a typed character asks nothing.
	/// </remarks>
	public static IDisposable AttachOnTypeFormatting(
		this FormattingService service,
		TextEditor editor,
		DocumentUri documentUri,
		IOnTypeFormattingProvider provider,
		Func<FormattingOptions> optionsFactory,
		ILogger? logger = null,
		Action<Exception>? reportFault = null
	)
	{
		ArgumentNullException.ThrowIfNull(service);
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(documentUri);

		ArgumentNullException.ThrowIfNull(provider);
		ArgumentNullException.ThrowIfNull(optionsFactory);

		return new OnTypeFormattingSession(service, editor, documentUri, provider, optionsFactory, logger, reportFault);
	}
}
