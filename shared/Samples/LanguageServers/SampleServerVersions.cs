using Nickelony.CodeKit.LanguageFeatures.Synchronization;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Samples;

/// <summary>
/// Mirrors documents to a language server, and tells each editor of a document the store version of each text
/// the server received.
/// </summary>
/// <remarks>
/// <para>
/// The server states the version the store gave the text it computed its tokens for. An editor carries tokens
/// that arrive after more typing by the version of its own change tracker, so it records that version beside each store
/// version while it still shows the received text.
/// </para>
/// <para>
/// The document synchronizer calls the mirror on the UI thread, and so do the watchers.
/// </para>
/// </remarks>
internal sealed class SampleServerVersions
{
	private readonly Dictionary<DocumentUri, (long Version, string Text)> _received = new(SampleDocuments.UriComparer);
	private readonly Dictionary<DocumentUri, List<Action<long, string>>> _watchers = new(SampleDocuments.UriComparer);

	/// <summary>Wraps a server so that the documents mirrored to it are noted on the way.</summary>
	/// <param name="server">The server that receives the documents.</param>
	internal IDocumentSynchronizationTarget Mirror(IDocumentSynchronizationTarget server) => new Target(this, server);

	/// <summary>
	/// Tells an editor each text the server receives for a document, starting with the last one it received.
	/// </summary>
	/// <param name="documentUri">The document.</param>
	/// <param name="received">Receives the store version and the text.</param>
	/// <returns>The watch, which stops the calls when it is disposed.</returns>
	internal IDisposable Watch(DocumentUri documentUri, Action<long, string> received)
	{
		if (!_watchers.TryGetValue(documentUri, out List<Action<long, string>>? list))
			_watchers.Add(documentUri, list = []);

		list.Add(received);

		// A second editor of an open document starts from the text the server holds.
		if (_received.TryGetValue(documentUri, out (long Version, string Text) last))
			received(last.Version, last.Text);

		return new Watching(() => list.Remove(received));
	}

	private void Note(DocumentUri documentUri, string text, long? version)
	{
		if (version is not { } storeVersion)
		{
			_received.Remove(documentUri);
			return;
		}

		_received[documentUri] = (storeVersion, text);

		if (_watchers.TryGetValue(documentUri, out List<Action<long, string>>? list))
		{
			foreach (Action<long, string> received in list.ToArray())
				received(storeVersion, text);
		}
	}

	private sealed class Target : IDocumentSynchronizationTarget
	{
		private readonly SampleServerVersions _versions;
		private readonly IDocumentSynchronizationTarget _server;

		internal Target(SampleServerVersions versions, IDocumentSynchronizationTarget server)
		{
			_versions = versions;
			_server = server;
		}

		public void OpenDocument(DocumentUri documentUri, string documentText, long? documentVersion = null)
		{
			_versions.Note(documentUri, documentText, documentVersion);
			_server.OpenDocument(documentUri, documentText, documentVersion);
		}

		public void UpdateDocument(DocumentUri documentUri, string documentText, long? documentVersion = null)
		{
			_versions.Note(documentUri, documentText, documentVersion);
			_server.UpdateDocument(documentUri, documentText, documentVersion);
		}

		public void RenameDocument(DocumentUri oldDocumentUri, DocumentUri newDocumentUri, string documentText, long? documentVersion = null)
		{
			_versions._received.Remove(oldDocumentUri);
			_versions.Note(newDocumentUri, documentText, documentVersion);
			_server.RenameDocument(oldDocumentUri, newDocumentUri, documentText, documentVersion);
		}

		public void CloseDocument(DocumentUri documentUri)
		{
			_versions._received.Remove(documentUri);
			_server.CloseDocument(documentUri);
		}

		public void MarkDocumentSaved(DocumentUri documentUri) => _server.MarkDocumentSaved(documentUri);
	}

	private sealed class Watching : IDisposable
	{
		private readonly Action _stop;

		internal Watching(Action stop) => _stop = stop;

		public void Dispose() => _stop();
	}
}
