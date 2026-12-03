using Nickelony.CodeKit.LanguageFeatures.Synchronization;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>
/// A synchronization target that records each call as one line, such as <c>open a.lua: text</c>, with the file name
/// of a file URI and the text of any other URI.
/// </summary>
internal sealed class RecordingSynchronizationTarget : IDocumentSynchronizationTarget
{
	public List<string> Calls { get; } = [];

	/// <summary>The version each open, update and rename passed, in call order.</summary>
	public List<long?> Versions { get; } = [];

	public void OpenDocument(DocumentUri documentUri, string documentText, long? documentVersion = null)
	{
		Calls.Add($"open {NameOf(documentUri)}: {documentText}");
		Versions.Add(documentVersion);
	}

	public void UpdateDocument(DocumentUri documentUri, string documentText, long? documentVersion = null)
	{
		Calls.Add($"update {NameOf(documentUri)}: {documentText}");
		Versions.Add(documentVersion);
	}

	public void RenameDocument(DocumentUri oldDocumentUri, DocumentUri newDocumentUri, string documentText, long? documentVersion = null)
	{
		Calls.Add($"rename {NameOf(oldDocumentUri)} to {NameOf(newDocumentUri)}: {documentText}");
		Versions.Add(documentVersion);
	}

	public void CloseDocument(DocumentUri documentUri) => Calls.Add($"close {NameOf(documentUri)}");

	public void MarkDocumentSaved(DocumentUri documentUri) => Calls.Add($"save {NameOf(documentUri)}");

	private static string NameOf(DocumentUri documentUri) => documentUri.LocalPath is { } path ? Path.GetFileName(path) : documentUri.ToString();
}
