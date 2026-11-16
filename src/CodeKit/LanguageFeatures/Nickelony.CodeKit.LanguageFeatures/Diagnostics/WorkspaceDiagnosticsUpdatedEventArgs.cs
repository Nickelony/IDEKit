using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Diagnostics;

/// <summary>
/// Provides the data for the <see cref="IWorkspaceDiagnosticsSource.WorkspaceDiagnosticsUpdated"/> event.
/// </summary>
/// <remarks>
/// The constructor copies the supplied sequence, so the event payload is owned by this instance: the list remains valid
/// after the callback returns and cannot be mutated through the source collection. The list is empty when the source
/// holds no diagnostic for the document.
/// </remarks>
public sealed class WorkspaceDiagnosticsUpdatedEventArgs : EventArgs
{
	/// <param name="documentUri">The URI of the document the diagnostics belong to.</param>
	/// <param name="diagnostics">The document's current diagnostics.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="diagnostics"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="diagnostics"/> contains a <see langword="null"/> element.
	/// </exception>
	public WorkspaceDiagnosticsUpdatedEventArgs(DocumentUri documentUri, IReadOnlyList<WorkspaceDiagnostic> diagnostics)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(diagnostics);

		DocumentUri = documentUri;
		Diagnostics = CollectionSnapshots.Capture(diagnostics, "diagnostics", nameof(diagnostics));
	}

	/// <summary>The URI of the document the diagnostics belong to.</summary>
	public DocumentUri DocumentUri { get; }

	/// <summary>
	/// The document's current diagnostics, an owned immutable snapshot; empty when the source holds none.
	/// </summary>
	public IReadOnlyList<WorkspaceDiagnostic> Diagnostics { get; }
}
