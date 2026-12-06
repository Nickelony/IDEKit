using Nickelony.CodeKit.Editor.Context;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Diagnostics;

/// <summary>
/// Gives the editor context the diagnostics that the diagnostics controllers of the open documents show.
/// </summary>
/// <remarks>
/// <para>
/// The host attaches the controller of each document and detaches it when the document closes. A diagnostic is read
/// at the range its controller shows now, so an edit that moved the text moves the diagnostic, and a diagnostic
/// whose text an edit removed is left out. A range that reaches past the end of the text ends there.
/// </para>
/// <para>
/// Every member runs on the dispatcher thread of the controllers.
/// </para>
/// </remarks>
public sealed class ContextDiagnosticsSource : IContextDiagnosticsSource, IDisposable
{
	private readonly Dictionary<DocumentUri, DiagnosticsController> _controllers;

	/// <param name="identityPolicy">
	/// The identity policy of the host, which decides whether two document URIs name one document.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="identityPolicy"/> is <see langword="null"/>.</exception>
	public ContextDiagnosticsSource(DocumentIdentityPolicy identityPolicy)
	{
		ArgumentNullException.ThrowIfNull(identityPolicy);
		_controllers = new Dictionary<DocumentUri, DiagnosticsController>(identityPolicy.Comparer);
	}

	/// <inheritdoc/>
	public event EventHandler? Changed;

	/// <summary>Reads the diagnostics of a document from the controller attached for it.</summary>
	/// <param name="documentUri">The document to read.</param>
	/// <param name="lines">The line map of the text the editor shows now.</param>
	/// <returns>
	/// The diagnostics in document order, or an empty list when no controller is attached for the document.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="lines"/> is <see langword="null"/>.
	/// </exception>
	public IReadOnlyList<ContextDiagnostic> GetDiagnostics(DocumentUri documentUri, TextLineMap lines)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(lines);

		if (!_controllers.TryGetValue(documentUri, out DiagnosticsController? controller))
			return [];

		List<(TextRange Range, ContextDiagnostic Context)> found = [];

		for (int index = 0; index < controller.Current.Count; index++)
		{
			// A range that starts beyond the text describes text that an edit removed.
			if (!controller.TryGetShownRange(index, out TextRange shown) || shown.Offset < 0 || shown.Offset > lines.TextLength)
				continue;

			var range = new TextRange(shown.Offset, Math.Min(shown.Length, lines.TextLength - shown.Offset));

			Diagnostic diagnostic = controller.Current[index];

			found.Add(
				(
					range,

					new ContextDiagnostic(
						Severity: diagnostic.Severity,
						Message: diagnostic.Message,
						Code: diagnostic.Code,
						Source: diagnostic.Source,
						Range: lines.GetPositionRange(range)
					)
				)
			);
		}

		return [.. found.OrderBy(entry => entry.Range.Offset).ThenBy(entry => entry.Range.Length).Select(entry => entry.Context)];
	}

	/// <summary>Reads the diagnostics that a controller shows for a document, and follows its changes.</summary>
	/// <param name="documentUri">The document the controller serves.</param>
	/// <param name="controller">The controller to read.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="controller"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A controller attached for a document replaces the one attached before it. The source does not own the
	/// controller: the caller keeps it and disposes it, and <see cref="Detach"/>, <see cref="Dispose"/> and a replacing
	/// call only stop reading it, which unsubscribes from its <see cref="DiagnosticsController.Changed"/> event.
	/// </remarks>
	public void Attach(DocumentUri documentUri, DiagnosticsController controller)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(controller);

		Detach(documentUri);

		_controllers[documentUri] = controller;
		controller.Changed += HandleControllerChanged;

		Changed?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>Stops reading the controller attached for a document.</summary>
	/// <param name="documentUri">The document whose controller to release.</param>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	public void Detach(DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		if (!_controllers.Remove(documentUri, out DiagnosticsController? controller))
			return;

		controller.Changed -= HandleControllerChanged;
		Changed?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>Detaches every controller, which only stops reading them; the caller disposes the controllers.</summary>
	public void Dispose()
	{
		foreach (DiagnosticsController controller in _controllers.Values)
			controller.Changed -= HandleControllerChanged;

		_controllers.Clear();
	}

	private void HandleControllerChanged(object? sender, EventArgs e) => Changed?.Invoke(this, EventArgs.Empty);
}
