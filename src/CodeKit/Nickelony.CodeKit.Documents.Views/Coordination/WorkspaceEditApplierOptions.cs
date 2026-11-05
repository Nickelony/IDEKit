using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Replacement;
using Nickelony.CodeKit.LanguageFeatures.Editing;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>Holds the open, version and replacement choices of a <see cref="WorkspaceEditApplier"/>.</summary>
public sealed record WorkspaceEditApplierOptions
{
	private readonly DocumentReplacementApplierOptions _replacement = DocumentReplacementApplierOptions.Default;

	/// <summary>
	/// The options that plan only the tracked documents, refuse an edit that addresses an older version of its document, and stop at the first
	/// document that is not replaced.
	/// </summary>
	public static WorkspaceEditApplierOptions Default { get; } = new();

	/// <summary>
	/// Whether a document whose store version differs from the version an edit states
	/// is a <see cref="WorkspaceEditPlanIssueKind.DocumentChanged"/> issue; <see langword="true"/> by default.
	/// </summary>
	/// <remarks>
	/// The edit states the version of the text it addresses in <see cref="TextDocumentEdit.Version"/>, so a refused edit would have addressed older
	/// text than the document holds. An edit that states no version is planned whatever this is, and one that states <see cref="long.MinValue"/>
	/// addresses a text whose version the provider lost, so it is refused as well. With <see langword="false"/> a stated version is ignored,
	/// and the edit is planned against the text the document holds.
	/// </remarks>
	public bool ChecksDocumentVersions { get; init; } = true;

	/// <summary>
	/// The options that open a document the store does not track before the plan; <see langword="null"/> (the default) reports the document
	/// as <see cref="WorkspaceEditPlanIssueKind.DocumentNotTracked"/>.
	/// </summary>
	/// <remarks>
	/// With <see cref="DocumentOpenOptions.CreateIfMissing"/> set, an edit that names a missing file opens it as a new empty document; a failed open
	/// is a <see cref="WorkspaceEditPlanIssueKind.DocumentNotTracked"/> issue that carries the open result.
	/// </remarks>
	public DocumentOpenOptions? OpenOptions { get; init; }

	/// <summary>The choices of the replacement, such as whether it continues past a document that is not replaced.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public DocumentReplacementApplierOptions Replacement
	{
		get => _replacement;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_replacement = value;
		}
	}
}
