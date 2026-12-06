namespace Nickelony.CodeKit.LanguageFeatures.Refresh;

/// <summary>Carries the feature that a provider asked the host to request again.</summary>
public sealed class FeatureRefreshRequestedEventArgs : EventArgs
{
	/// <param name="kind">The feature the provider asked about.</param>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined <see cref="FeatureRefreshKind"/>.</exception>
	public FeatureRefreshRequestedEventArgs(FeatureRefreshKind kind)
	{
		if (!Enum.IsDefined(kind))
			throw new ArgumentOutOfRangeException(nameof(kind), kind, "The refresh names a defined feature.");

		Kind = kind;
	}

	/// <summary>The feature the provider asked about.</summary>
	/// <remarks>
	/// The set of features can grow, so a host compares it with the features it serves and ignores the rest.
	/// </remarks>
	public FeatureRefreshKind Kind { get; }
}
