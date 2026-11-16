namespace Nickelony.Toolkit.QuickPick;

/// <summary>The input of one query to a quick-pick provider.</summary>
public sealed record QuickPickRequest
{
	/// <param name="query">The text typed after the provider's prefix.</param>
	/// <param name="recentKeys">The keys of the items the user accepted recently, the latest first.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="query"/> or <paramref name="recentKeys"/> is <see langword="null"/>.
	/// </exception>
	public QuickPickRequest(string query, IReadOnlyList<string> recentKeys)
	{
		ArgumentNullException.ThrowIfNull(query);
		ArgumentNullException.ThrowIfNull(recentKeys);

		Query = query;
		RecentKeys = recentKeys;
	}

	/// <summary>The text typed after the provider's prefix, which is empty before the user types.</summary>
	public string Query { get; }

	/// <summary>The keys of the items the user accepted recently in this provider, the latest first.</summary>
	/// <remarks>
	/// A provider that lists only the recent items for an empty query reads the keys here. The list is empty
	/// for a provider that keeps no recent items.
	/// </remarks>
	public IReadOnlyList<string> RecentKeys { get; }

	/// <summary>
	/// Lists the items found so far while the query is still running, or <see langword="null"/> when the controller
	/// takes no interim list.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A provider that learns its items piece by piece calls it with all the items known so far,
	/// which replace the interim list of the earlier calls, not extend it. The call is safe from any thread,
	/// so the provider reports from wherever its source answers.
	/// </para>
	/// <para>
	/// The controller ranks the items like the final answer and shows them. It ignores an empty list,
	/// a call after the query's answer applied, and a call of a query that a newer text superseded,
	/// so a provider reports without checking either. A call that arrives before the controller
	/// has listed the call before it replaces that call. A provider that builds its items on each call
	/// throttles them itself. The answer the query returns replaces the interim list.
	/// </para>
	/// </remarks>
	public Action<IReadOnlyList<QuickPickItem>>? ReportInterimItems { get; init; }
}
