namespace Nickelony.Lsp.Provider;

/// <summary>
/// Holds the members of a composite provider and runs a request over those that serve a document and offer a feature.
/// </summary>
/// <remarks>
/// A member that throws counts as the fallback of the request. Only the cancellation of the caller's own token escapes.
/// </remarks>
internal sealed class FeatureProviderSet
{
	private readonly Func<ILanguageServerFeatureProvider, DocumentUri, bool>? _serves;
	private readonly ILogger _logger;

	private int _isClosed;

	internal FeatureProviderSet(
		IReadOnlyList<ILanguageServerFeatureProvider> providers,
		Func<ILanguageServerFeatureProvider, DocumentUri, bool>? serves,
		ILogger logger
	)
	{
		ILanguageServerFeatureProvider[] members = [.. providers];

		for (int index = 0; index < members.Length; index++)
		{
			if (members[index] is null)
				throw new ArgumentException("A member must not be null.", nameof(providers));

			if (Array.IndexOf(members, members[index]) != index)
				throw new ArgumentException("A provider must not appear twice.", nameof(providers));
		}

		Members = members;

		_serves = serves;
		_logger = logger;
	}

	/// <summary>The members, in the order that decides how their answers merge.</summary>
	internal IReadOnlyList<ILanguageServerFeatureProvider> Members { get; }

	/// <summary>Whether the set was closed, after which no member is asked.</summary>
	internal bool IsClosed => Volatile.Read(ref _isClosed) != 0;

	/// <summary>Closes the set.</summary>
	/// <returns>
	/// <see langword="true"/> for the call that closed it, <see langword="false"/> for a call after it.
	/// </returns>
	internal bool TryClose() => Interlocked.Exchange(ref _isClosed, 1) == 0;

	internal bool Serves(ILanguageServerFeatureProvider member, DocumentUri documentUri) => _serves is null || _serves(member, documentUri);

	internal void LogDisposeFailure(Exception exception) => _logger.LogWarning(exception, "A member of the composite provider failed to dispose.");

	internal void LogNotificationFailure(string call, ILanguageServerFeatureProvider member, Exception exception)
	{
		_logger.LogWarning(
			exception,
			"A member of the composite provider ({Member}) failed {Call}; the other members were told anyway.",
			member.GetType().Name,
			call
		);
	}

	/// <summary>Picks the members that serve the document and offer the feature, in member order.</summary>
	/// <param name="documentUri">
	/// The document, or <see langword="null"/> for a request that names none, which every member serves.
	/// </param>
	/// <param name="offers">
	/// Tells whether the capabilities of a member list the feature, or <see langword="null"/> for a call
	/// every member takes.
	/// </param>
	/// <remarks>
	/// A member that is available and lists no support for the feature is skipped.
	/// A member that is not available is asked, because the request starts it, and a provider answers the fallback
	/// of a feature its server does not advertise.
	/// </remarks>
	internal List<ILanguageServerFeatureProvider> Targets(DocumentUri? documentUri, Func<LanguageServerFeatureProviderCapabilities, bool>? offers)
	{
		var targets = new List<ILanguageServerFeatureProvider>(Members.Count);

		if (IsClosed)
			return targets;

		foreach (ILanguageServerFeatureProvider member in Members)
		{
			if ((documentUri is null || Serves(member, documentUri)) && (offers is null || !member.IsAvailable || offers(member.Capabilities)))
				targets.Add(member);
		}

		return targets;
	}

	/// <summary>
	/// Asks every target at once and returns the answers in member order, with the fallback for a member that failed.
	/// </summary>
	internal async Task<List<TAnswer>> CollectAsync<TAnswer>(
		DocumentUri? documentUri,
		Func<LanguageServerFeatureProviderCapabilities, bool>? offers,
		Func<ILanguageServerFeatureProvider, Task<TAnswer>> askAsync,
		TAnswer fallback,
		CancellationToken cancellationToken
	)
	{
		List<ILanguageServerFeatureProvider> targets = Targets(documentUri, offers);
		var asking = new Task<TAnswer>[targets.Count];

		for (int index = 0; index < targets.Count; index++)
			asking[index] = AskAsync(member: targets[index], askAsync, fallback, cancellationToken);

		return [.. await Task.WhenAll(asking).ConfigureAwait(false)];
	}

	/// <summary>
	/// Asks every target for a list and returns the lists joined in member order, with an entry that two members answer
	/// listed once when <paramref name="distinct"/> is set.
	/// </summary>
	internal async Task<IReadOnlyList<TItem>> CollectListAsync<TItem>(
		DocumentUri? documentUri,
		Func<LanguageServerFeatureProviderCapabilities, bool>? offers,
		Func<ILanguageServerFeatureProvider, Task<IReadOnlyList<TItem>>> askAsync,
		bool distinct,
		CancellationToken cancellationToken
	)
	{
		List<IReadOnlyList<TItem>> answers = await CollectAsync(documentUri, offers, askAsync, fallback: [], cancellationToken).ConfigureAwait(false);
		IEnumerable<TItem> joined = answers.SelectMany(static answer => answer);

		return [.. distinct ? joined.Distinct() : joined];
	}

	/// <summary>
	/// Asks the targets one after another and returns the first answer that counts, or the fallback when none does.
	/// </summary>
	internal async Task<TAnswer> FirstAsync<TAnswer>(
		DocumentUri? documentUri,
		Func<LanguageServerFeatureProviderCapabilities, bool>? offers,
		Func<ILanguageServerFeatureProvider, Task<TAnswer>> askAsync,
		Func<TAnswer, bool> isAnswer,
		TAnswer fallback,
		CancellationToken cancellationToken
	)
	{
		foreach (ILanguageServerFeatureProvider member in Targets(documentUri, offers))
		{
			TAnswer answer = await AskAsync(member, askAsync, fallback, cancellationToken).ConfigureAwait(false);

			if (isAnswer(answer))
				return answer;
		}

		return fallback;
	}

	/// <summary>
	/// Asks one member, and answers the fallback when it throws, unless the caller's token is the cause.
	/// </summary>
	internal async Task<TAnswer> AskAsync<TAnswer>(
		ILanguageServerFeatureProvider member,
		Func<ILanguageServerFeatureProvider, Task<TAnswer>> askAsync,
		TAnswer fallback,
		CancellationToken cancellationToken
	)
	{
		try
		{
			return await askAsync(member).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception)
		{
			_logger.LogWarning(exception, "A member of the composite provider failed a request; its answer counts as the fallback.");
			return fallback;
		}
	}
}
