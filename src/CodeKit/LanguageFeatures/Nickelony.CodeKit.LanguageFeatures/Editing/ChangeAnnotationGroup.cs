using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Editing;

/// <summary>Collects the changes of a <see cref="WorkspaceEdit"/> whose annotations share one label.</summary>
/// <param name="Label">The label that the annotations of the group share.</param>
/// <param name="Descriptions">
/// The distinct descriptions of the annotations, in the order the edit lists their changes; empty when none has one.
/// </param>
/// <param name="NeedsConfirmation">Whether an annotation of the group asks for confirmation.</param>
/// <param name="DocumentUris">
/// The documents that the changes of the group touch, each once, in the order
/// the edit lists them: a text edit's document, a created or deleted file's target, and both URIs of a renamed file.
/// The URIs compare by their spelling.
/// </param>
public sealed record ChangeAnnotationGroup(
	string Label,
	IReadOnlyList<string> Descriptions,
	bool NeedsConfirmation,
	IReadOnlyList<DocumentUri> DocumentUris
);
