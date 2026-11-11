using Nickelony.CodeKit.LanguageFeatures.Controllers.SemanticTokens;
using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIAEDIT
using AvaloniaEdit.Editing;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;
#else
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.Toolkit.AsyncCoordination.Wpf;
#endif

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.SemanticTokens;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.SemanticTokens;

#endif

/// <summary>
/// Colors the semantic tokens that a source publishes for one document in one text area, until it is disposed or the text area replaces its document.
/// </summary>
/// <remarks>
/// <para>
/// A host creates it with <see cref="SemanticTokensControllerFactory.Create"/>. It serves the one document whose URI it carries,
/// so a text area that replaces its document retires it: it clears its tokens and stops listening to the source, and the host creates a new
/// one for the new document.
/// </para>
/// <para>
/// It runs on the text area's thread, and so does its disposal.
/// </para>
/// </remarks>
public sealed class SemanticTokensController : IDisposable
{
	private readonly TextArea _textArea;

	private IDisposable? _subscription;
	private bool _isRetired;

	internal SemanticTokensController(
		TextArea textArea,
		DocumentUri documentUri,
		ISemanticTokensSource source,
		ISemanticTokenStyleResolver styleResolver,
		IEqualityComparer<DocumentUri>? documentUriComparer
	)
	{
		_textArea = textArea;

		Colorizer = new SemanticTokensColorizer(textArea.TextView, styleResolver);

		textArea.TextView.LineTransformers.Add(Colorizer);
		textArea.DocumentChanged += HandleDocumentChanged;

		try
		{
			// The first delivery colors the tokens that the source published before this editor opened the document.
			_subscription = source.Subscribe(
				documentUri,
				dispatcher: UiDispatcher.From(textArea.Dispatcher),
				onChanged: tokens => Colorizer.ApplyTokens(tokens),
				documentUriComparer
			);
		}
		catch
		{
			Retire();
			throw;
		}
	}

	/// <summary>
	/// The colorizer that paints the tokens, which a host calls <see cref="SemanticTokensColorizer.Rebuild"/> on after its styles change.
	/// </summary>
	public SemanticTokensColorizer Colorizer { get; }

	/// <summary>
	/// Stops listening to the source, clears the tokens and removes the colorizer from the text view; a call on a retired controller does nothing.
	/// </summary>
	/// <exception cref="InvalidOperationException">The caller is not on the thread that owns the text area.</exception>
	public void Dispose() => Retire();

	private void HandleDocumentChanged(object? sender, EventArgs e) => Retire();

	private void Retire()
	{
		if (_isRetired)
			return;

		_isRetired = true;

		_textArea.DocumentChanged -= HandleDocumentChanged;

		_subscription?.Dispose();
		_subscription = null;

		Colorizer.ClearTokens();
		_textArea.TextView.LineTransformers.Remove(Colorizer);
	}
}
