using System.Collections.ObjectModel;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;

namespace Nickelony.Lsp.Provider;

/// <summary>Holds the last diagnostics the server published for each document that nothing tracks.</summary>
/// <remarks>
/// A document is keyed by the URI the server sent, compared under the provider's document identity. A document with no diagnostic has no entry,
/// so a reader never lists an empty set. One lock guards the table and each call holds it only for the table operation.
/// </remarks>
internal sealed class WorkspaceDiagnosticsStore(IEqualityComparer<DocumentUri> comparer)
{
	private readonly object _gate = new();
	private readonly Dictionary<DocumentUri, ReadOnlyCollection<WorkspaceDiagnostic>> _byDocument = new(comparer);

	/// <summary>Stores the diagnostics a publication carried for a document.</summary>
	/// <param name="documentUri">The document.</param>
	/// <param name="diagnostics">The mapped diagnostics, which may be empty.</param>
	/// <returns><see langword="true"/> when the document's set differs from the one stored before; otherwise, <see langword="false"/>.</returns>
	internal bool Replace(DocumentUri documentUri, ReadOnlyCollection<WorkspaceDiagnostic> diagnostics)
	{
		lock (_gate)
		{
			if (diagnostics.Count == 0)
				return _byDocument.Remove(documentUri);

			if (_byDocument.TryGetValue(documentUri, out ReadOnlyCollection<WorkspaceDiagnostic>? stored) && stored.SequenceEqual(diagnostics))
				return false;

			_byDocument[documentUri] = diagnostics;
			return true;
		}
	}

	/// <summary>Forgets the diagnostics of a document.</summary>
	/// <param name="documentUri">The document, in any spelling the identity treats as the stored one.</param>
	/// <returns><see langword="true"/> when the document had an entry; otherwise, <see langword="false"/>.</returns>
	internal bool Remove(DocumentUri documentUri)
	{
		lock (_gate)
			return _byDocument.Remove(documentUri);
	}

	/// <summary>Copies the stored sets.</summary>
	/// <returns>A snapshot keyed under the same identity, which later changes of the store do not reach.</returns>
	internal IReadOnlyDictionary<DocumentUri, IReadOnlyList<WorkspaceDiagnostic>> Snapshot()
	{
		lock (_gate)
		{
			var copy = new Dictionary<DocumentUri, IReadOnlyList<WorkspaceDiagnostic>>(_byDocument.Count, comparer);

			foreach ((DocumentUri key, ReadOnlyCollection<WorkspaceDiagnostic> value) in _byDocument)
				copy.Add(key, value);

			return copy;
		}
	}
}
