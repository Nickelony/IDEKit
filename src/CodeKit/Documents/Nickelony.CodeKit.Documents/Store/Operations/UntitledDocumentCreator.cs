using System.Globalization;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.LocalPaths;
using static Nickelony.CodeKit.Documents.DocumentResultFactory;

namespace Nickelony.CodeKit.Documents;

/// <summary>
/// Tracks a new document that has no file, under the lowest untitled name that no tracked document holds.
/// </summary>
/// <remarks>
/// The creation is one step under the store lock and reaches no file system, so two creations never take the same name,
/// and the name of a document that was saved elsewhere or released is free again.
/// </remarks>
internal sealed class UntitledDocumentCreator
{
	private const string NamePrefix = "Untitled-";

	private readonly object _syncRoot;
	private readonly DocumentTracker _tracker;
	private readonly OperationGate _operationGate;

	/// <param name="syncRoot">The store's lock, which orders the tracked documents.</param>
	/// <param name="tracker">The tracker of the documents.</param>
	/// <param name="operationGate">The gate that reports whether the store began stopping.</param>
	internal UntitledDocumentCreator(object syncRoot, DocumentTracker tracker, OperationGate operationGate)
	{
		_syncRoot = syncRoot;
		_tracker = tracker;
		_operationGate = operationGate;
	}

	/// <summary>Tracks a new untitled document.</summary>
	/// <param name="initialText">The text the document starts with, which is also its persisted baseline.</param>
	/// <param name="options">
	/// The format the document starts with, and the candidates that a later reload of its file decodes with.
	/// </param>
	/// <returns>
	/// The open result of the new document: a snapshot whose display name is the untitled name, and the missing stamp.
	/// </returns>
	/// <exception cref="ObjectDisposedException">The store began stopping.</exception>
	internal DocumentOpenResult Create(string initialText, DocumentOpenOptions options)
	{
		lock (_syncRoot)
		{
			_operationGate.ThrowIfStopping();

			string name;
			DocumentUri documentUri;
			int number = 0;

			do
			{
				number++;
				name = string.Create(CultureInfo.InvariantCulture, $"{NamePrefix}{number}");
				documentUri = DocumentUri.Untitled(name);
			} while (_tracker.TryGetDocument(documentUri, out _));

			LogicalDocument document = new(
				syncRoot: _syncRoot,
				documentKey: new DocumentKey(Guid.NewGuid()),
				documentUri,
				displayName: name,
				content: initialText,
				fileFormat: options.NewFileFormat,
				onDiskStamp: FileStamp.Missing,
				noBomEncodings: options.NoBomEncodings,
				noBomEncodingSelector: options.SelectNoBomEncodings
			);

			// The snapshot is created before the document becomes tracked, as an open does, so an exception while snapshotting leaves nothing behind.
			DocumentSnapshot snapshot = CreateSnapshot(document);

			_tracker.AddDocument(documentUri, document);

			return new DocumentOpenResult(DocumentOpenOutcome.Opened, snapshot);
		}
	}
}
