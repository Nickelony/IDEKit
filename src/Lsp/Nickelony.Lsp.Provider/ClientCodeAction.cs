using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// An action that a language package offers in place of a server action whose command only the client can run.
/// </summary>
/// <remarks>
/// <para>
/// An entry is a submenu when it has <see cref="Children"/> and an action the user
/// can choose when it has <see cref="ResolveParameters"/>; the provider drops an entry that has neither, and a submenu
/// that is left without an action.
/// </para>
/// <para>
/// Choosing an action sends <see cref="ResolveMethod"/> with <see cref="ResolveParameters"/>, and the answer is read
/// as a <see cref="CodeActionPayload"/>, so the action applies the edit that the answer carries.
/// </para>
/// </remarks>
public sealed record ClientCodeAction
{
	private readonly string _title = string.Empty;
	private readonly string _resolveMethod = LspMethodNames.CodeActionResolve;

	private readonly ReadOnlyCollection<ClientCodeAction> _children = Array.AsReadOnly<ClientCodeAction>([]);

	/// <summary>The title that the menu shows.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The value is empty or whitespace-only.</exception>
	public required string Title
	{
		get => _title;
		init
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(value);
			_title = value;
		}
	}

	/// <summary>The action kind, such as <c>quickfix</c>, or <see langword="null"/> for none.</summary>
	public string? Kind { get; init; }

	/// <summary>
	/// The actions of the submenu that this entry opens, in menu order, or an empty list when the user can choose
	/// the entry itself.
	/// </summary>
	/// <exception cref="ArgumentException">An element is <see langword="null"/>.</exception>
	/// <remarks>
	/// The entry copies the list. A <see langword="null"/> value is the empty list.
	/// </remarks>
	[AllowNull]
	public IReadOnlyList<ClientCodeAction> Children
	{
		get => _children;
		init
		{
			if (value is null or { Count: 0 })
			{
				_children = Array.AsReadOnly<ClientCodeAction>([]);
				return;
			}

			if (value.Any(static child => child is null))
				throw new ArgumentException("The children contain a null element.", nameof(value));

			_children = Array.AsReadOnly([.. value]);
		}
	}

	/// <summary>The LSP method that resolves the action; <c>codeAction/resolve</c> by default.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The value is empty or whitespace-only.</exception>
	public string ResolveMethod
	{
		get => _resolveMethod;
		init
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(value);
			_resolveMethod = value;
		}
	}

	/// <summary>
	/// The parameters that <see cref="ResolveMethod"/> is sent with, or <see langword="null"/> for an entry the user
	/// cannot choose.
	/// </summary>
	public JsonElement? ResolveParameters { get; init; }
}
