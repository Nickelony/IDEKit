using Nickelony.CodeKit.Text.Validation;

namespace Nickelony.CodeKit.LanguageFeatures.Completion;

/// <summary>
/// The text a completion list shows beside the label of an item, as VS Code does: a detail after the label
/// and a description after it.
/// </summary>
/// <remarks>
/// A blank part reads as <see langword="null"/>. A host that cannot place the parts shows <see cref="Detail"/>
/// after the label and <see cref="Description"/> after that.
/// </remarks>
public sealed record CompletionLabelDetails
{
	private readonly string? _detail;
	private readonly string? _description;

	/// <summary>
	/// The text rendered directly after the label, such as a parameter list,
	/// or <see langword="null"/> when there is none.
	/// </summary>
	/// <remarks>
	/// The text is kept as supplied, because the protocol renders it without spacing and a server puts the space
	/// between the label and the detail into the detail itself.
	/// </remarks>
	public string? Detail
	{
		get => _detail;
		init => _detail = string.IsNullOrWhiteSpace(value) ? null : value;
	}

	/// <summary>
	/// The text rendered after the detail, such as a type or a module path,
	/// or <see langword="null"/> when there is none.
	/// </summary>
	/// <remarks>
	/// Surrounding whitespace is trimmed.
	/// </remarks>
	public string? Description
	{
		get => _description;
		init => _description = OptionalTextNormalizer.Normalize(value);
	}

	internal bool IsEmpty => _detail is null && _description is null;
}
