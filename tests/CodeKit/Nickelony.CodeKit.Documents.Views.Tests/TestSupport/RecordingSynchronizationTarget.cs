using Nickelony.CodeKit.LanguageFeatures.Synchronization;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>A synchronization target that records each call as one line, such as <c>open a.lua: text</c>, with the file names of the URIs.</summary>
internal sealed class RecordingSynchronizationTarget : IDocumentSynchronizationTarget
{
	public List<string> Calls { get; } = [];

	/// <summary>The version each open, update and rename passed, in call order.</summary>
	public List<long?> Versions { get; } = [];

	public void OpenDocument(DocumentUri documentUri, string documentText, long? documentVersion = null)
	{
		Calls.Add($"open {Path.GetFileName(documentUri.LocalPath)}: {documentText}");
		Versions.Add(documentVersion);
	}

	public void UpdateDocument(DocumentUri documentUri, string documentText, long? documentVersion = null)
	{
		Calls.Add($"update {Path.GetFileName(documentUri.LocalPath)}: {documentText}");
		Versions.Add(documentVersion);
	}

	public void RenameDocument(DocumentUri oldDocumentUri, DocumentUri newDocumentUri, string documentText, long? documentVersion = null)
	{
		Calls.Add($"rename {Path.GetFileName(oldDocumentUri.LocalPath)} to {Path.GetFileName(newDocumentUri.LocalPath)}: {documentText}");
		Versions.Add(documentVersion);
	}

	public void CloseDocument(DocumentUri documentUri) => Calls.Add($"close {Path.GetFileName(documentUri.LocalPath)}");

	public void SaveDocument(DocumentUri documentUri) => Calls.Add($"save {Path.GetFileName(documentUri.LocalPath)}");
}
