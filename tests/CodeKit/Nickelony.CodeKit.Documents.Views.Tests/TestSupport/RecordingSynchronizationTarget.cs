using Nickelony.CodeKit.LanguageFeatures.Synchronization;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>A synchronization target that records each call as one line, such as <c>open a.lua: text</c>, with the file names of the ids.</summary>
internal sealed class RecordingSynchronizationTarget : IDocumentSynchronizationTarget
{
	public List<string> Calls { get; } = [];

	/// <summary>The version each open, update and rename passed, in call order.</summary>
	public List<long?> Versions { get; } = [];

	public void OpenDocument(string documentId, string documentText, long? documentVersion = null)
	{
		Calls.Add($"open {Path.GetFileName(documentId)}: {documentText}");
		Versions.Add(documentVersion);
	}

	public void UpdateDocument(string documentId, string documentText, long? documentVersion = null)
	{
		Calls.Add($"update {Path.GetFileName(documentId)}: {documentText}");
		Versions.Add(documentVersion);
	}

	public void RenameDocument(string oldDocumentId, string newDocumentId, string documentText, long? documentVersion = null)
	{
		Calls.Add($"rename {Path.GetFileName(oldDocumentId)} to {Path.GetFileName(newDocumentId)}: {documentText}");
		Versions.Add(documentVersion);
	}

	public void CloseDocument(string documentId) => Calls.Add($"close {Path.GetFileName(documentId)}");

	public void SaveDocument(string documentId) => Calls.Add($"save {Path.GetFileName(documentId)}");
}
