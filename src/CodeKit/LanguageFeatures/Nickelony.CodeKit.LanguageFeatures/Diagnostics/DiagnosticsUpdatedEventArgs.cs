using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Diagnostics;

/// <summary>Provides the data for the <see cref="IDiagnosticsSource.DiagnosticsUpdated"/> event.</summary>
/// <remarks>
/// The constructor copies the supplied sequence, so the event payload is owned by this instance: the list remains valid after the callback returns
/// and cannot be mutated through the source collection. The list may be empty.
/// </remarks>
public sealed class DiagnosticsUpdatedEventArgs : EventArgs
{
	/// <param name="documentUri">The URI of the document the diagnostics belong to.</param>
	/// <param name="diagnostics">The document's current diagnostics.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="diagnostics"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException"><paramref name="diagnostics"/> contains a <see langword="null"/> element.</exception>
	/// <remarks>
	/// The set states no <see cref="Version"/>, as the set of a producer that numbers no text does.
	/// </remarks>
	public DiagnosticsUpdatedEventArgs(DocumentUri documentUri, IReadOnlyList<Diagnostic> diagnostics)
		: this(documentUri, diagnostics, version: null) { }

	/// <param name="documentUri">The URI of the document the diagnostics belong to.</param>
	/// <param name="diagnostics">The document's current diagnostics.</param>
	/// <param name="version">
	/// The version of the text the diagnostics were computed for, which is the number the host gave that text,
	/// or <see langword="null"/> when the text has no number.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="diagnostics"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException"><paramref name="diagnostics"/> contains a <see langword="null"/> element.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="version"/> is negative.</exception>
	public DiagnosticsUpdatedEventArgs(DocumentUri documentUri, IReadOnlyList<Diagnostic> diagnostics, long? version)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(diagnostics);

		if (version is < 0)
			throw new ArgumentOutOfRangeException(nameof(version), version, "The version must not be negative.");

		DocumentUri = documentUri;
		Diagnostics = CollectionSnapshots.Capture(diagnostics, "diagnostics", nameof(diagnostics));
		Version = version;
	}

	/// <summary>The URI of the document the diagnostics belong to.</summary>
	public DocumentUri DocumentUri { get; }

	/// <summary>The document's current diagnostics, an owned immutable snapshot.</summary>
	public IReadOnlyList<Diagnostic> Diagnostics { get; }

	/// <summary>
	/// The number the host gave the text that the diagnostics were computed for, or <see langword="null"/> when that text has no number
	/// or the producer states none.
	/// </summary>
	/// <remarks>
	/// A host that stamps the diagnostics it reports compares this number with the version of its own text, because the set can describe text
	/// from before an edit that the producer has not seen yet.
	/// </remarks>
	public long? Version { get; }
}
