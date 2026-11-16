namespace Nickelony.CodeKit.LanguageFeatures.Editing;

/// <summary>Describes why a language server makes a change and whether the person must confirm it first.</summary>
/// <remarks>
/// An annotation rides on a <see cref="TextEdit"/> or a <see cref="ResourceOperation"/>
/// of a <see cref="WorkspaceEdit"/>. Several changes can carry annotations of one label,
/// which <see cref="WorkspaceEdit.AnnotationGroups"/> collects into a group for a host that previews them.
/// </remarks>
public sealed record ChangeAnnotation
{
	/// <param name="label">The text a host shows for the change, such as <c>Changes in comments</c>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="label"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="label"/> is blank.</exception>
	public ChangeAnnotation(string label)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(label);
		Label = label;
	}

	/// <summary>The text a host shows for the change.</summary>
	public string Label { get; }

	/// <summary>A longer explanation of the change, or <see langword="null"/> when the server gave none.</summary>
	public string? Description { get; init; }

	/// <summary>
	/// Whether the person must confirm the change before it is applied; <see langword="false"/> by default.
	/// </summary>
	public bool NeedsConfirmation { get; init; }
}
