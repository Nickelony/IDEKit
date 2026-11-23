using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Diagnostics;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Diagnostics;

#else
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Diagnostics;
using Nickelony.Toolkit.AsyncCoordination.Wpf;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Diagnostics;

#endif // AVALONIA

/// <summary>
/// Creates a <see cref="DiagnosticsController"/> that underlines the diagnostics of a text area and draws their tags.
/// </summary>
/// <remarks>
/// The controller reads the text of the text area and runs on the text area's dispatcher, so it must be created
/// on the text area's thread. A diagnostic tagged as unnecessary fades its text and one tagged as deprecated
/// strikes it through, as <see cref="DiagnosticTagColorizer"/> says.
/// </remarks>
public static class DiagnosticsControllerFactory
{
	/// <summary>
	/// Creates a controller that pulls after the edits of <paramref name="textArea"/> settle and underlines
	/// its diagnostics there.
	/// </summary>
	/// <param name="textArea">
	/// The text area whose text the controller pulls for and whose text view shows the underlines.
	/// </param>
	/// <param name="documentUri">
	/// The document whose diagnostics the controller shows: the URI that each pull carries and each push must name.
	/// </param>
	/// <param name="identity">
	/// The identity policy of the host, which decides whether the URI of a pushed set
	/// names <paramref name="documentUri"/>.
	/// </param>
	/// <param name="provider">The provider the controller asks, or <see langword="null"/> to pull nothing.</param>
	/// <param name="source">
	/// The source whose pushes the controller shows, or <see langword="null"/> to take no pushes.
	/// </param>
	/// <param name="configureRenderer">
	/// Configures the renderer, for example its pens or its layer, before it is added to the text view,
	/// or <see langword="null"/> to keep its defaults. A renderer left on its default layer draws above the selection;
	/// one that is assigned another layer draws in that layer.
	/// </param>
	/// <param name="options">The controller options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="logger">An optional logger for pull and hook failures.</param>
	/// <returns>The controller, which the caller disposes; disposal removes the renderer from the text view.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textArea"/>, <paramref name="documentUri"/> or <paramref name="identity"/>
	/// is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="documentUri"/> is blank, or <paramref name="provider"/> and <paramref name="source"/>
	/// are both <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns <paramref name="textArea"/>.
	/// </exception>
	/// <remarks>
	/// The underlines follow the edits
	/// made after a set was shown, and <see cref="DiagnosticsController.FindAt"/> answers from their moved positions.
	/// When the text area replaces its document, the controller clears its underlines and pulls
	/// and shows nothing more, so a host recreates it, as <see cref="DiagnosticsController.HandleDocumentReplaced"/> says.
	/// </remarks>
	public static DiagnosticsController Create(
		TextArea textArea,
		DocumentUri documentUri,
		DocumentIdentityPolicy identity,
		IDiagnosticsProvider? provider,
		IDiagnosticsSource? source,
		Action<DiagnosticsRenderer>? configureRenderer = null,
		DiagnosticsControllerOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(textArea);
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(identity);

		var dispatcher = UiDispatcher.From(textArea.Dispatcher);

		// The wiring subscribes to the text area, so the thread check comes first and a call from another thread touches nothing.
		dispatcher.VerifyAccess();

		var renderer = new DiagnosticsRenderer(textArea.TextView);
		configureRenderer?.Invoke(renderer);

		// The default layer sits below the selection, so a selection would hide the underlines; the host that assigned another layer keeps it.
		IDisposable? overlay = null;

		var tagColorizer = new DiagnosticTagColorizer(textArea.TextView);

		DiagnosticsController? controller = null;
		TextDocument? document = null;

		void HandleTextChanged(object? sender, EventArgs e) => controller?.HandleTextChanged();

		void Attach(TextDocument? next)
		{
			if (document is not null)
				document.TextChanged -= HandleTextChanged;

			document = next;

			if (document is not null)
				document.TextChanged += HandleTextChanged;
		}

		// The pulls carry the fixed id, so a replacement document retires the controller instead of being pulled under that id.
		void HandleDocumentChanged(object? sender, EventArgs e)
		{
			Attach(null);
			controller?.HandleDocumentReplaced();
		}

		void Detach()
		{
			textArea.DocumentChanged -= HandleDocumentChanged;
			Attach(null);
			renderer.ClearSegments();
			overlay?.Dispose();
			textArea.TextView.BackgroundRenderers.Remove(renderer);
			tagColorizer.ClearSegments();
			textArea.TextView.LineTransformers.Remove(tagColorizer);
		}

		var hooks = new DiagnosticsControllerHooks
		{
			GetText = () => textArea.Document?.Text ?? string.Empty,

			ShowDiagnostics = diagnostics =>
			{
				IReadOnlyList<DiagnosticSegment> segments = DiagnosticSegmentConversion.Project(diagnostics);

				renderer.ApplySegments(segments);
				tagColorizer.ApplySegments(segments);
			},

			FindShownIndexAt = offset => renderer.TryFindSegmentAt(offset, out int index) ? index : null,
			GetShownRange = index => renderer.TryGetSegmentRange(index, out TextRange range) ? range : null,
			Detach = Detach,
		};

		if (renderer.Layer == KnownLayer.Selection)
			overlay = renderer.AttachAboveSelection();
		else
			textArea.TextView.BackgroundRenderers.Add(renderer);

		textArea.TextView.LineTransformers.Add(tagColorizer);

		textArea.DocumentChanged += HandleDocumentChanged;
		Attach(textArea.Document);

		try
		{
			controller = new DiagnosticsController(documentUri, identity, provider, source, hooks, dispatcher, options, logger);
		}
		catch
		{
			// The controller takes over the wiring only when its constructor returns, so a constructor that throws leaves the release to this catch.
			Detach();
			throw;
		}

		return controller;
	}
}
