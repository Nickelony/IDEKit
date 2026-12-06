using System.Collections.ObjectModel;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.Text.Validation;

namespace Nickelony.CodeKit.LanguageFeatures.CodeActions;

/// <summary>Represents a single code action (quick fix or refactoring) offered for a document range.</summary>
/// <remarks>
/// <para>
/// An action carries its changes as a <see cref="WorkspaceEdit"/>, so a consumer applies every document
/// change as one atomic operation, a <see cref="CodeActionCommand"/> that the provider runs after the edit is applied,
/// or opaque <see cref="Data"/> that identifies the action to the provider that produced it, or any of the three.
/// A host applies <see cref="Edit"/> when it is present, and it hands <see cref="Data"/> back to the provider unread.
/// </para>
/// <para>
/// A provider that implements <see cref="ICodeActionResolver"/> resolves
/// an action without an edit before the host applies it, and one that implements <see cref="ICodeActionCommandRunner"/>
/// runs the command; a provider omits an action it can neither resolve nor run, instead of offering
/// one that does nothing. Record equality compares the title, kind, preferred flag, edit, command, data, and children.
/// </para>
/// <para>
/// An action with <see cref="Children"/> is a submenu: choosing it shows its children, and only an action
/// without children runs. A menu that cannot show a submenu cannot present such an action, so a provider offers
/// one only when its host asks for it.
/// </para>
/// </remarks>
public sealed record CodeAction
{
	private readonly ReadOnlyCollection<CodeAction> _children = CollectionSnapshots.Empty<CodeAction>();

	/// <param name="title">The human-readable action title.</param>
	/// <param name="edit">
	/// The workspace edit the action applies, or <see langword="null"/> when the action carries none.
	/// </param>
	/// <param name="kind">
	/// The provider-reported action kind (for example <c>quickfix</c> or <c>refactor.rewrite</c>),
	/// or <see langword="null"/> when the action carries no kind; a blank value is treated as absent,
	/// and surrounding whitespace is trimmed from other values.
	/// </param>
	/// <param name="isPreferred">
	/// Whether the provider marks this action as preferred among otherwise equivalent actions.
	/// </param>
	/// <param name="data">
	/// Opaque data the host hands back to the provider that produced the action,
	/// or <see langword="null"/> when it carries none; the library never inspects it.
	/// </param>
	/// <param name="command">
	/// The command the provider runs after the action's edit is applied, or <see langword="null"/> when the action
	/// carries none.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="title"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="title"/> is blank.</exception>
	public CodeAction(
		string title,
		WorkspaceEdit? edit = null,
		string? kind = null,
		bool isPreferred = false,
		object? data = null,
		CodeActionCommand? command = null
	)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(title);

		Title = title;
		Edit = edit;
		Kind = OptionalTextNormalizer.Normalize(kind);
		IsPreferred = isPreferred;
		Data = data;
		Command = command;
	}

	/// <summary>The human-readable action title.</summary>
	public string Title { get; }

	/// <summary>
	/// The action kind reported by the provider (for example <c>quickfix</c> or <c>refactor.rewrite</c>),
	/// or <see langword="null"/> when the provider did not specify one.
	/// </summary>
	public string? Kind { get; }

	/// <summary>Whether the provider marks this action as preferred among otherwise equivalent actions.</summary>
	public bool IsPreferred { get; }

	/// <summary>
	/// The workspace edit the action applies, or <see langword="null"/> when the action carries none.
	/// </summary>
	/// <remarks>
	/// A <c>with</c> expression assigns it, and copies every other member of the action.
	/// </remarks>
	public WorkspaceEdit? Edit { get; init; }

	/// <summary>
	/// The command the provider runs after the action's edit is applied, or <see langword="null"/> when the action
	/// carries none.
	/// </summary>
	public CodeActionCommand? Command { get; }

	/// <summary>
	/// The opaque data the host hands back to the provider that produced the action,
	/// or <see langword="null"/> when it carries none.
	/// </summary>
	public object? Data { get; }

	/// <summary>
	/// The actions of the submenu that this action opens, in menu order, or an empty list when the user can run
	/// the action itself.
	/// </summary>
	/// <exception cref="ArgumentException">An element is <see langword="null"/>.</exception>
	/// <remarks>
	/// The action copies the list, so a later change to the caller's list
	/// does not reach it. A <see langword="null"/> value is the empty list.
	/// </remarks>
	public IReadOnlyList<CodeAction> Children
	{
		get => _children;
		init => _children = CollectionSnapshots.Capture(value, "children", nameof(value));
	}

	/// <summary>
	/// Determines whether the supplied action has the same title, kind, preferred flag, edit, command, data,
	/// and children.
	/// </summary>
	/// <param name="other">The action to compare with.</param>
	/// <returns><see langword="true"/> when the values are equal; otherwise, <see langword="false"/>.</returns>
	public bool Equals(CodeAction? other)
	{
		if (other is null)
			return false;

		if (ReferenceEquals(this, other))
			return true;

		return string.Equals(Title, other.Title, StringComparison.Ordinal)
			&& string.Equals(Kind, other.Kind, StringComparison.Ordinal)
			&& IsPreferred == other.IsPreferred
			&& Equals(Edit, other.Edit)
			&& Equals(Command, other.Command)
			&& Equals(Data, other.Data)
			&& _children.SequenceEqual(other._children);
	}

	/// <summary>Serves as the hash function for <see cref="CodeAction"/>.</summary>
	/// <returns>A hash code over the title, kind, preferred flag, edit, command, data, and children.</returns>
	public override int GetHashCode()
	{
		var hashCode = new HashCode();

		hashCode.Add(Title, StringComparer.Ordinal);
		hashCode.Add(Kind, StringComparer.Ordinal);
		hashCode.Add(IsPreferred);
		hashCode.Add(Edit);
		hashCode.Add(Command);
		hashCode.Add(Data);

		for (int i = 0; i < _children.Count; i++)
			hashCode.Add(_children[i]);

		return hashCode.ToHashCode();
	}
}
