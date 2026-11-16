using System.Collections.ObjectModel;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Holds what the server last said about each document that nothing tracks: its diagnostics and the result id
/// of the report that carried them.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A document is keyed by the URI the server sent, compared under the provider's document identity.
/// </description>
/// </item>
/// <item>
/// <description>
/// A reader lists only the documents that have diagnostics, but an entry also keeps the result id of an empty report,
/// so the next pull can send it back.
/// </description>
/// </item>
/// <item>
/// <description>
/// Dropping an entry drops its result id with it, so a pull never asks the server to compare a document
/// against a report that the store does not hold.
/// </description>
/// </item>
/// <item>
/// <description>
/// An entry belongs to the connection that reported it, because a restarted server never minted the ids
/// of the one before and does not report a file it does not analyze now.
/// </description>
/// </item>
/// <item>
/// <description>One lock guards the table, and each call holds it only for the table operation.</description>
/// </item>
/// </list>
/// </remarks>
internal sealed class WorkspaceDiagnosticsStore(IEqualityComparer<DocumentUri> comparer)
{
	private static readonly ReadOnlyCollection<WorkspaceDiagnostic> s_noDiagnostics = new([]);

	private readonly object _gate = new();
	private readonly Dictionary<DocumentUri, Entry> _entries = new(comparer);

	/// <summary>Stores the diagnostics a report carried for a document.</summary>
	/// <param name="documentUri">The document, named as the server named it.</param>
	/// <param name="diagnostics">The mapped diagnostics, which may be empty.</param>
	/// <param name="connectionGeneration">The connection that reported them.</param>
	/// <param name="resultId">
	/// The result id of the report, or <see langword="null"/> to keep the one the same connection stored before.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the document's listed set differs
	/// from the one stored before; otherwise, <see langword="false"/>.
	/// </returns>
	internal bool Replace(
		DocumentUri documentUri,
		ReadOnlyCollection<WorkspaceDiagnostic> diagnostics,
		long connectionGeneration,
		PreviousResultIdPayload? resultId = null
	)
	{
		lock (_gate)
		{
			_entries.TryGetValue(documentUri, out Entry? stored);

			// A result id means something to the session that minted it and to no other.
			PreviousResultIdPayload? kept = resultId ?? (stored?.ConnectionGeneration == connectionGeneration ? stored.ResultId : null);
			bool changed = !(stored?.Diagnostics ?? s_noDiagnostics).SequenceEqual(diagnostics);

			if (diagnostics.Count == 0 && kept is null)
				_entries.Remove(documentUri);
			else
				_entries[documentUri] = new Entry(Uri: documentUri, diagnostics, ResultId: kept, connectionGeneration);

			return changed;
		}
	}

	/// <summary>Stores the result id of a report that left the stored diagnostics of a document as they are.</summary>
	/// <param name="documentUri">The document, named as the server named it.</param>
	/// <param name="resultId">The result id of the report.</param>
	/// <param name="connectionGeneration">The connection that reported it.</param>
	internal void KeepDiagnostics(DocumentUri documentUri, PreviousResultIdPayload resultId, long connectionGeneration)
	{
		lock (_gate)
		{
			ReadOnlyCollection<WorkspaceDiagnostic> diagnostics = _entries.TryGetValue(documentUri, out Entry? stored)
				? stored.Diagnostics
				: s_noDiagnostics;

			_entries[documentUri] = new Entry(Uri: documentUri, diagnostics, resultId, connectionGeneration);
		}
	}

	/// <summary>Forgets what connections before the current one reported.</summary>
	/// <param name="connectionGeneration">The current connection.</param>
	/// <returns>
	/// The URIs of the dropped documents that listed diagnostics, each as stored, so a host can announce the empty set.
	/// </returns>
	internal IReadOnlyList<DocumentUri> RemoveEndedSessions(long connectionGeneration)
	{
		lock (_gate)
		{
			List<Entry> ended = [.. _entries.Values.Where(entry => entry.ConnectionGeneration < connectionGeneration)];

			foreach (Entry entry in ended)
				_entries.Remove(entry.Uri);

			return [.. ended.Where(static entry => entry.Diagnostics.Count > 0).Select(static entry => entry.Uri)];
		}
	}

	/// <summary>Forgets a document with its diagnostics and its result id.</summary>
	/// <param name="documentUri">The document, in any spelling the identity treats as the stored one.</param>
	/// <returns>
	/// The URI the document is stored under when it listed diagnostics, which is the one its update
	/// event must name; otherwise, <see langword="null"/>.
	/// </returns>
	internal DocumentUri? Remove(DocumentUri documentUri)
	{
		lock (_gate)
		{
			if (!_entries.Remove(documentUri, out Entry? removed))
				return null;

			return removed.Diagnostics.Count > 0 ? removed.Uri : null;
		}
	}

	/// <summary>Copies the result ids that the current connection minted.</summary>
	/// <param name="connectionGeneration">The current connection.</param>
	/// <returns>The ids as the next pull sends them, each under the URI text the server sent.</returns>
	internal IReadOnlyList<PreviousResultIdPayload> ResultIds(long connectionGeneration)
	{
		lock (_gate)
		{
			return
			[
				.. _entries
					.Values.Where(entry => entry.ConnectionGeneration == connectionGeneration)
					.Select(static entry => entry.ResultId)
					.OfType<PreviousResultIdPayload>(),
			];
		}
	}

	/// <summary>Copies the listed sets.</summary>
	/// <returns>A snapshot keyed under the same identity, which later changes of the store do not reach.</returns>
	internal IReadOnlyDictionary<DocumentUri, IReadOnlyList<WorkspaceDiagnostic>> Snapshot()
	{
		lock (_gate)
		{
			var copy = new Dictionary<DocumentUri, IReadOnlyList<WorkspaceDiagnostic>>(comparer);

			foreach (Entry entry in _entries.Values)
			{
				if (entry.Diagnostics.Count > 0)
					copy.Add(entry.Uri, entry.Diagnostics);
			}

			return copy;
		}
	}

	private sealed record Entry(
		DocumentUri Uri,
		ReadOnlyCollection<WorkspaceDiagnostic> Diagnostics,
		PreviousResultIdPayload? ResultId,
		long ConnectionGeneration
	);
}
