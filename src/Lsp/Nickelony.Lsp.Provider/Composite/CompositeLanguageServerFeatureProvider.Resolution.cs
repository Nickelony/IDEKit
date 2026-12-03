using Nickelony.CodeKit.LanguageFeatures.CodeLenses;
using Nickelony.CodeKit.LanguageFeatures.DocumentLinks;
using Nickelony.CodeKit.LanguageFeatures.Hierarchy;
using Nickelony.CodeKit.LanguageFeatures.InlayHints;
using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;

namespace Nickelony.Lsp.Provider;

public sealed partial class CompositeLanguageServerFeatureProvider
	: ICodeActionResolver,
		ICodeActionCommandRunner,
		ICodeLensResolver,
		IInlayHintResolver,
		IDocumentLinkResolver,
		IWorkspaceSymbolResolver
{
	/// <inheritdoc/>
	/// <remarks>
	/// The resolve goes to the member that offered the action. An action no member offered goes to the members in order
	/// until one resolves it, and comes back unchanged when none does.
	/// </remarks>
	Task<CodeAction> ICodeActionResolver.ResolveAsync(CodeAction action, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(action);

		return ResolveAsync<CodeAction, ICodeActionResolver>(
			action,
			static (resolver, item, token) => resolver.ResolveAsync(item, token),
			cancellationToken
		);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The member that offered the command runs it. A command no member offered goes to the members in order
	/// until one runs it.
	/// </remarks>
	async Task<bool> ICodeActionCommandRunner.TryRunAsync(CodeActionCommand command, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(command);

		if (_owners.TryGetOwner(command, out ILanguageServerFeatureProvider? owner))
			return await RunThroughAsync(owner, command, cancellationToken).ConfigureAwait(false);

		foreach (ILanguageServerFeatureProvider member in _set.Targets(documentUri: null, offers: null))
		{
			if (await RunThroughAsync(member, command, cancellationToken).ConfigureAwait(false))
				return true;
		}

		return false;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The resolve goes to the member that listed the lens. A lens no member listed goes to the members in order
	/// until one resolves it, and comes back unchanged when none does.
	/// </remarks>
	Task<CodeLens> ICodeLensResolver.ResolveAsync(CodeLens lens, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(lens);

		return ResolveAsync<CodeLens, ICodeLensResolver>(
			lens,
			static (resolver, item, token) => resolver.ResolveAsync(item, token),
			cancellationToken
		);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The resolve goes to the member that listed the hint. A hint no member listed goes to the members in order
	/// until one resolves it, and comes back unchanged when none does.
	/// </remarks>
	Task<InlayHint> IInlayHintResolver.ResolveAsync(InlayHint hint, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(hint);

		return ResolveAsync<InlayHint, IInlayHintResolver>(
			hint,
			static (resolver, item, token) => resolver.ResolveAsync(item, token),
			cancellationToken
		);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The resolve goes to the member that listed the link. A link no member listed goes to the members in order
	/// until one resolves it, and comes back unchanged when none does.
	/// </remarks>
	Task<DocumentLink> IDocumentLinkResolver.ResolveAsync(DocumentLink link, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(link);

		return ResolveAsync<DocumentLink, IDocumentLinkResolver>(
			link,
			static (resolver, item, token) => resolver.ResolveAsync(item, token),
			cancellationToken
		);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The resolve goes to the member that listed the symbol. A symbol no member listed goes to the members in order
	/// until one resolves it, and comes back unchanged when none does.
	/// </remarks>
	Task<WorkspaceSymbol> IWorkspaceSymbolResolver.ResolveAsync(WorkspaceSymbol symbol, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(symbol);

		return ResolveAsync<WorkspaceSymbol, IWorkspaceSymbolResolver>(
			symbol,
			static (resolver, item, token) => resolver.ResolveAsync(item, token),
			cancellationToken
		);
	}

	// Asks the members that listed the items of the same lists, remembering which member listed each item.
	private async Task<IReadOnlyList<TItem>?> CollectOwnedAsync<TItem>(
		DocumentUri? documentUri,
		Func<LanguageServerFeatureProviderCapabilities, bool> offers,
		Func<ILanguageServerFeatureProvider, Task<IReadOnlyList<TItem>?>> askAsync,
		CancellationToken cancellationToken
	)
		where TItem : class
	{
		List<(ILanguageServerFeatureProvider? Member, IReadOnlyList<TItem>? Items)> answers = await _set.CollectAsync<(
			ILanguageServerFeatureProvider?,
			IReadOnlyList<TItem>?
		)>(documentUri, offers, askAsync: async member => (member, await askAsync(member).ConfigureAwait(false)), fallback: (null, null), cancellationToken)
			.ConfigureAwait(false);

		foreach ((ILanguageServerFeatureProvider? member, IReadOnlyList<TItem>? items) in answers)
		{
			if (member is not null && items is not null)
				_owners.OwnAll(items, member);
		}

		return JoinAnswered([.. answers.Select(static answer => answer.Items)], distinct: false);
	}

	// Resolves an item through the member that listed it, or through the members in order for an item no member listed.
	private async Task<TItem> ResolveAsync<TItem, TResolver>(
		TItem item,
		Func<TResolver, TItem, CancellationToken, Task<TItem>> resolveAsync,
		CancellationToken cancellationToken
	)
		where TItem : class
		where TResolver : class
	{
		if (_owners.TryGetOwner(item, out ILanguageServerFeatureProvider? owner))
			return await ResolveThroughAsync(member: owner, item, resolveAsync, cancellationToken).ConfigureAwait(false);

		foreach (ILanguageServerFeatureProvider member in _set.Targets(documentUri: null, offers: null))
		{
			TItem resolved = await ResolveThroughAsync(member, item, resolveAsync, cancellationToken).ConfigureAwait(false);

			if (!ReferenceEquals(resolved, item))
				return resolved;
		}

		return item;
	}

	private async Task<TItem> ResolveThroughAsync<TItem, TResolver>(
		ILanguageServerFeatureProvider member,
		TItem item,
		Func<TResolver, TItem, CancellationToken, Task<TItem>> resolveAsync,
		CancellationToken cancellationToken
	)
		where TItem : class
		where TResolver : class
	{
		if (member is not TResolver resolver)
			return item;

		TItem resolved = await _set.AskAsync(member, askAsync: _ => resolveAsync(resolver, item, cancellationToken), fallback: item, cancellationToken)
			.ConfigureAwait(false);

		if (!ReferenceEquals(resolved, item))
			_owners.Own(resolved, member);

		return resolved;
	}

	private Task<bool> RunThroughAsync(ILanguageServerFeatureProvider member, CodeActionCommand command, CancellationToken cancellationToken)
	{
		return member is ICodeActionCommandRunner runner
			? _set.AskAsync(member, askAsync: _ => runner.TryRunAsync(command, cancellationToken), fallback: false, cancellationToken)
			: Task.FromResult(false);
	}

	// Remembers that a member listed each item, so that an expansion of the item goes back to it.
	private IReadOnlyList<HierarchyItem> Own(IReadOnlyList<HierarchyItem> items, ILanguageServerFeatureProvider member)
	{
		_owners.OwnAll(items, member);
		return items;
	}

	// Asks the member that listed the item, or the members that serve its document in order for an item no member listed,
	// and remembers the member that answered as the owner of the items of its answer.
	private async Task<IReadOnlyList<TAnswer>?> ExpandAsync<TAnswer>(
		HierarchyItem item,
		Func<LanguageServerFeatureProviderCapabilities, bool> offers,
		Func<ILanguageServerFeatureProvider, Task<IReadOnlyList<TAnswer>?>> askAsync,
		Func<TAnswer, HierarchyItem> itemOf,
		CancellationToken cancellationToken
	)
	{
		if (_set.IsClosed)
			return null;

		async Task<IReadOnlyList<TAnswer>?> AskOwningAsync(ILanguageServerFeatureProvider member)
		{
			IReadOnlyList<TAnswer>? answer = await askAsync(member).ConfigureAwait(false);

			foreach (TAnswer entry in answer ?? [])
				_owners.Own(itemOf(entry), member);

			return answer;
		}

		if (_owners.TryGetOwner(item, out ILanguageServerFeatureProvider? owner))
			return await _set.AskAsync(member: owner, askAsync: AskOwningAsync, fallback: null, cancellationToken).ConfigureAwait(false);

		return await _set.FirstAsync(
				documentUri: item.DocumentUri,
				offers,
				askAsync: AskOwningAsync,
				isAnswer: static answer => answer is not null,
				fallback: null,
				cancellationToken
			)
			.ConfigureAwait(false);
	}

	// Reports a batch of one member to the shared progress after the member is remembered as the owner of its symbols.
	private sealed class OwningProgress(
		IProgress<IReadOnlyList<WorkspaceSymbol>> inner,
		CompositeOwnerTable owners,
		ILanguageServerFeatureProvider member
	) : IProgress<IReadOnlyList<WorkspaceSymbol>>
	{
		public void Report(IReadOnlyList<WorkspaceSymbol> value)
		{
			owners.OwnAll(value, member);
			inner.Report(value);
		}
	}
}
