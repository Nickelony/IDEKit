namespace Nickelony.CodeKit.LanguageFeatures.Refresh;

/// <summary>Carries the feature that a provider asked the host to request again.</summary>
public sealed class FeatureRefreshRequestedEventArgs : EventArgs
{
	/// <param name="kind">The one feature the provider asked about.</param>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="kind"/> is not exactly one named feature.
	/// </exception>
	public FeatureRefreshRequestedEventArgs(FeatureRefreshKinds kind)
	{
		if (kind is not (FeatureRefreshKinds.InlayHints or FeatureRefreshKinds.CodeLenses or FeatureRefreshKinds.InlineValues))
			throw new ArgumentOutOfRangeException(nameof(kind), kind, "The refresh names exactly one feature.");

		Kind = kind;
	}

	/// <summary>The one feature the provider asked about, never a combination of features.</summary>
	public FeatureRefreshKinds Kind { get; }
}
