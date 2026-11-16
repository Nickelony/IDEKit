using System.Collections.ObjectModel;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Represents a diagnostics payload published by a language server for a document, together with the document version
/// it was produced for (<c>0</c> when the server reported none).
/// </summary>
internal sealed class ParsedDiagnostics
{
	/// <param name="documentUri">The document the diagnostics belong to.</param>
	/// <param name="entries">
	/// The parsed diagnostic entries for that document, each paired with its raw protocol payload.
	/// </param>
	/// <param name="version">The synchronized document version that produced the diagnostics.</param>
	internal ParsedDiagnostics(DocumentUri documentUri, IReadOnlyList<DiagnosticEntry> entries, int version)
	{
		DocumentUri = documentUri;
		Entries = entries;
		Diagnostics = DiagnosticEntry.ProjectDiagnostics(entries);
		Version = version;
	}

	/// <summary>The document the diagnostics belong to.</summary>
	internal DocumentUri DocumentUri { get; }

	/// <summary>
	/// The parsed diagnostic entries, each pairing the shared diagnostic with its raw protocol payload
	/// (see <see cref="DiagnosticEntry"/>).
	/// </summary>
	internal IReadOnlyList<DiagnosticEntry> Entries { get; }

	/// <summary>The shared diagnostics projection of <see cref="Entries"/>, in entry order.</summary>
	/// <remarks>
	/// The document tracker adopts this instance as its cached projection when it stores <see cref="Entries"/>,
	/// so the published payload and the cached read share one owned snapshot instead of projecting
	/// the same entries twice.
	/// </remarks>
	internal ReadOnlyCollection<Diagnostic> Diagnostics { get; }

	/// <summary>
	/// The synchronized document version that produced the diagnostics, or <c>0</c> when the server did not report
	/// a version.
	/// </summary>
	internal int Version { get; }
}
