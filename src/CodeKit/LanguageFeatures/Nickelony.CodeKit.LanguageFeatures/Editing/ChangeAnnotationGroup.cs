using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Editing;

/// <summary>Collects the changes of a <see cref="WorkspaceEdit"/> whose annotations share one label.</summary>
/// <param name="Label">The label that the annotations of the group share.</param>
/// <param name="Descriptions">
/// The distinct descriptions of the annotations, in the order the edit lists their changes; empty when none has one.
/// </param>
/// <param name="NeedsConfirmation">Whether an annotation of the group asks for confirmation.</param>
/// <param name="DocumentUris">
/// The documents the changes of the group touch, each once, in the order
/// the edit lists them: the document of a text edit, the target of a created or deleted file, and both the old
/// and the new URI of a renamed one. The URIs compare by their spelling.
/// </param>
public sealed record ChangeAnnotationGroup(
	string Label,
	IReadOnlyList<string> Descriptions,
	bool NeedsConfirmation,
	IReadOnlyList<DocumentUri> DocumentUris
);
