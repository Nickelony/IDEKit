namespace Nickelony.CodeKit.LanguageFeatures.Diagnostics;

/// <summary>
/// The diagnostics a source holds for a document, with the version of the text they were computed for.
/// </summary>
/// <remarks>
/// A source reads both from one state, so the diagnostics and the version always belong together. A consumer compares
/// <see cref="Version"/> with the versions of its own text to tell whether the set already describes an edit.
/// </remarks>
public sealed class DiagnosticsSnapshot
{
	/// <param name="diagnostics">
	/// The diagnostics of the document. The snapshot keeps this list and does not copy it, because a source reads
	/// the snapshot on every subscription, so a source passes a list it no longer changes.
	/// </param>
	/// <param name="version">
	/// The version of the text the diagnostics were computed for, which is the number the host gave that text,
	/// or <see langword="null"/> when the text has no number.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="diagnostics"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="diagnostics"/> contains a <see langword="null"/> element.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="version"/> is negative.</exception>
	public DiagnosticsSnapshot(IReadOnlyList<Diagnostic> diagnostics, long? version)
	{
		ArgumentNullException.ThrowIfNull(diagnostics);
		CollectionSnapshots.ValidateElements(diagnostics, "diagnostics", nameof(diagnostics));

		if (version is < 0)
			throw new ArgumentOutOfRangeException(nameof(version), version, "The version must not be negative.");

		Diagnostics = diagnostics;
		Version = version;
	}

	/// <summary>
	/// The answer for a document that the source has no computed set for: no diagnostics and no version.
	/// </summary>
	public static DiagnosticsSnapshot Empty { get; } = new([], version: null);

	/// <summary>The diagnostics of the document, which are empty when the source holds none.</summary>
	public IReadOnlyList<Diagnostic> Diagnostics { get; }

	/// <summary>
	/// The number the host
	/// gave the text that the diagnostics were computed for, or <see langword="null"/> when that text has no number,
	/// the producer states none, or the source has no computed set for the document.
	/// </summary>
	/// <remarks>
	/// A computed set keeps the number of its text also when it holds no diagnostic, so an empty
	/// <see cref="Diagnostics"/> does not mean a <see langword="null"/> version.
	/// </remarks>
	public long? Version { get; }
}
