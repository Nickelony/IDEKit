namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Drives a <see cref="MirroredDocumentTracker"/> by local file paths, naming each document by the file URI
/// the provider uses for the path.
/// </summary>
internal static class MirroredDocumentTrackerTestExtensions
{
	internal static DocumentSynchronizationDirective? Synchronize(
		this MirroredDocumentTracker tracker,
		string filePath,
		string content,
		DocumentLeaseKinds leases = DocumentLeaseKinds.None,
		bool includeChangeRange = true,
		DocumentRequestLease? requestLease = null,
		long? hostVersion = null
	)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

		return tracker
			.Synchronize(documentUri: DocumentUri.FromLocalPath(filePath), content, leases, includeChangeRange, requestLease, hostVersion)
			.Directive;
	}

	internal static MirroredDocumentSnapshot? GetDocumentSnapshot(this MirroredDocumentTracker tracker, string filePath) =>
		tracker.GetDocumentSnapshot(DocumentUri.FromLocalPath(filePath));

	internal static DocumentUri GetHostDocumentUri(this MirroredDocumentTracker tracker, string filePath) =>
		tracker.GetHostDocumentUri(DocumentUri.FromLocalPath(filePath));

	internal static bool TryGetContent(this MirroredDocumentTracker tracker, string filePath, out string? content) =>
		tracker.TryGetContent(DocumentUri.FromLocalPath(filePath), out content);

	internal static bool HoldsContent(this MirroredDocumentTracker tracker, string filePath, string content) =>
		tracker.HoldsContent(DocumentUri.FromLocalPath(filePath), content);

	internal static bool IsTracked(this MirroredDocumentTracker tracker, string filePath) => tracker.IsTracked(DocumentUri.FromLocalPath(filePath));

	internal static MirroredDocumentSnapshot? GetOpenDocumentSnapshot(this MirroredDocumentTracker tracker, string filePath) =>
		tracker.GetOpenDocumentSnapshot(DocumentUri.FromLocalPath(filePath));

	internal static long? GetHostVersion(this MirroredDocumentTracker tracker, string filePath, int version) =>
		tracker.GetHostVersion(DocumentUri.FromLocalPath(filePath), version);

	internal static DocumentCloseResult Close(this MirroredDocumentTracker tracker, string filePath) =>
		tracker.Close(DocumentUri.FromLocalPath(filePath));

	internal static MirroredDocumentRenameResult Rename(
		this MirroredDocumentTracker tracker,
		string oldFilePath,
		string newFilePath,
		string? content = null,
		long? hostVersion = null
	)
	{
		return tracker.Rename(
			oldDocumentUri: DocumentUri.FromLocalPath(oldFilePath),
			newDocumentUri: DocumentUri.FromLocalPath(newFilePath),
			content,
			hostVersion
		);
	}

	internal static DocumentReopenDirective? ReopenAfterRestart(this MirroredDocumentTracker tracker, string filePath) =>
		tracker.ReopenAfterRestart(DocumentUri.FromLocalPath(filePath));

	internal static bool InvalidateServerSynchronization(this MirroredDocumentTracker tracker, string filePath) =>
		tracker.InvalidateServerSynchronization(DocumentUri.FromLocalPath(filePath));

	internal static bool MarkServerContentUnknown(this MirroredDocumentTracker tracker, string filePath) =>
		tracker.MarkServerContentUnknown(DocumentUri.FromLocalPath(filePath));

	internal static TResult ReadPayload<TCache, TResult>(
		this MirroredDocumentTracker tracker,
		string filePath,
		PayloadSlot<TCache> slot,
		Func<TCache, TResult> read,
		TResult fallbackValue
	)
		where TCache : class, IPayloadCache, new()
	{
		return tracker.ReadPayload(documentUri: DocumentUri.FromLocalPath(filePath), slot, read, fallbackValue);
	}

	internal static bool TryStorePayload<TCache>(
		this MirroredDocumentTracker tracker,
		string filePath,
		PayloadSlot<TCache> slot,
		int expectedDocumentVersion,
		Func<TCache, bool> store
	)
		where TCache : class, IPayloadCache, new()
	{
		return tracker.TryStorePayload(documentUri: DocumentUri.FromLocalPath(filePath), slot, expectedDocumentVersion, store);
	}

	internal static IReadOnlyList<Nickelony.CodeKit.LanguageFeatures.Diagnostics.Diagnostic> GetDiagnostics(
		this MirroredDocumentTracker tracker,
		string filePath
	)
	{
		return tracker.GetDiagnostics(DocumentUri.FromLocalPath(filePath)).Diagnostics;
	}

	internal static IReadOnlyList<SemanticToken> GetSemanticTokens(this MirroredDocumentTracker tracker, string filePath) =>
		tracker.GetSemanticTokens(DocumentUri.FromLocalPath(filePath)).Tokens;

	internal static bool TryStoreSemanticTokens(
		this MirroredDocumentTracker tracker,
		string filePath,
		int version,
		IReadOnlyList<SemanticToken> semanticTokens
	)
	{
		return tracker.TryStoreSemanticTokens(DocumentUri.FromLocalPath(filePath), version, semanticTokens);
	}

	internal static (IReadOnlyList<DiagnosticEntry> Entries, string? SourceContent) GetDiagnosticsWithSourceContent(
		this MirroredDocumentTracker tracker,
		string filePath
	)
	{
		return tracker.GetDiagnosticsWithSourceContent(DocumentUri.FromLocalPath(filePath));
	}
}
