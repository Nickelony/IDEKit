namespace Nickelony.Lsp.Provider;

/// <summary>
/// Serves a document from several language servers at once, as one <see cref="ILanguageServerFeatureProvider"/>.
/// </summary>
/// <remarks>
/// <para>
/// A request
/// goes to each member that serves the document and offers the feature, and the answers merge by the rules of the
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ProviderGuide.md#several-servers-on-one-document">provider guide</see>:
/// </para>
/// <list type="bullet">
/// <item><description>Lists join in member order, and a hover joins its contents.</description></item>
/// <item><description>A feature with a single answer takes the first member that has one.</description></item>
/// <item>
/// <description>
/// A member that does not answer a feature hides nothing of the others, and a member that throws counts
/// as its fallback.
/// </description>
/// </item>
/// </list>
/// <para>
/// The composite owns its members: disposing it unsubscribes
/// from them and disposes each. Its events carry the composite as sender, and <see cref="DiagnosticsChanged"/> carries
/// the diagnostics of every member. Each member runs on its own threads, so the events and the answers can arrive
/// on any of them, as those of one provider do.
/// </para>
/// </remarks>
public sealed partial class CompositeLanguageServerFeatureProvider : ILanguageServerFeatureProvider
{
	private readonly FeatureProviderSet _set;

	// The member that listed each item and the color of each range, so a resolve, a run, an expansion or a presentation goes back to the server that knows it.
	private readonly CompositeOwnerTable _owners = new();

	/// <summary>Creates a composite over an ordered list of providers, which the composite owns and disposes.</summary>
	/// <param name="providers">
	/// The members, in the order that decides how their answers merge; the composite owns and disposes them once
	/// the constructor returns.
	/// </param>
	/// <param name="options">
	/// The rules that pick the members of a request,
	/// or <see langword="null"/> for <see cref="CompositeLanguageServerFeatureProviderOptions.Default"/>.
	/// </param>
	/// <param name="logger">An optional logger for the members that fail.</param>
	/// <exception cref="ArgumentNullException"><paramref name="providers"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="providers"/> holds a <see langword="null"/> entry or the same provider twice.
	/// </exception>
	/// <remarks>
	/// The composite takes ownership of the members only when the constructor returns. A constructor that throws
	/// disposes none of them, so the members stay with the caller, who disposes them. This differs from
	/// <see cref="LanguageServerFeatureProvider"/>, which disposes the client that it was given when its construction fails.
	/// </remarks>
	public CompositeLanguageServerFeatureProvider(
		IReadOnlyList<ILanguageServerFeatureProvider> providers,
		CompositeLanguageServerFeatureProviderOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(providers);

		_set = new FeatureProviderSet(
			providers,
			(options ?? CompositeLanguageServerFeatureProviderOptions.Default).Serves,
			logger ?? NullLogger.Instance
		);

		foreach (ILanguageServerFeatureProvider member in _set.Members)
			Subscribe(member);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The composite is available while a member is.
	/// </remarks>
	public bool IsAvailable => _set.Members.Any(static member => member.IsAvailable);
}
