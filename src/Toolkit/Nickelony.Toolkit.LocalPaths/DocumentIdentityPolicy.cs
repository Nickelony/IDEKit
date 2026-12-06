using System.Collections.Frozen;

namespace Nickelony.Toolkit.LocalPaths;

/// <summary>Decides which spellings of a document URI name one document.</summary>
/// <remarks>
/// A <c>file</c> URI is identified by its path
/// under the case rule of the innermost declared volume that contains it, and every other scheme compares ordinally.
/// The policy covers case only, and a volume is declared, never probed. Two policies are equal
/// when they have the same <see cref="DefaultPathComparison"/> and the same <see cref="VolumePathComparisons"/> by
/// content.
/// </remarks>
public sealed record DocumentIdentityPolicy
{
	private readonly LocalPathComparisonPolicy _defaultPathComparison = LocalPathComparisonPolicy.ForCurrentPlatform;
	private readonly FrozenDictionary<string, LocalPathComparisonPolicy> _volumePathComparisons = FrozenDictionary<string, LocalPathComparisonPolicy>.Empty;
	private readonly DocumentUriComparer _comparer;

	/// <summary>Creates the policy of the current platform, with no declared volume.</summary>
	public DocumentIdentityPolicy() => _comparer = new DocumentUriComparer(_defaultPathComparison, _volumePathComparisons);

	/// <summary>
	/// The case rule of a <c>file</c> path outside every declared volume,
	/// which defaults to <see cref="LocalPathComparisonPolicy.ForCurrentPlatform"/>.
	/// </summary>
	public LocalPathComparisonPolicy DefaultPathComparison
	{
		get => _defaultPathComparison;
		init
		{
			_defaultPathComparison = value;
			_comparer = new DocumentUriComparer(_defaultPathComparison, _volumePathComparisons);
		}
	}

	/// <summary>The case rule of each declared volume, keyed by its root folder; defaults to none.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// A root is not a fully qualified local path, or two roots differ only by case. A policy that lists
	/// <c>/mnt/Data</c> and <c>/mnt/data</c> as two volumes is therefore rejected, even where the file system tells
	/// them apart.
	/// </exception>
	/// <remarks>
	/// The policy copies the dictionary and returns its roots normalized, so a later change to the caller's dictionary
	/// has no effect.
	/// </remarks>
	public IReadOnlyDictionary<string, LocalPathComparisonPolicy> VolumePathComparisons
	{
		get => _volumePathComparisons;
		init
		{
			_volumePathComparisons = NormalizeVolumes(value ?? throw new ArgumentNullException(nameof(VolumePathComparisons)));
			_comparer = new DocumentUriComparer(_defaultPathComparison, _volumePathComparisons);
		}
	}

	/// <summary>The comparer that implements the policy, which is the same instance on every access.</summary>
	public DocumentUriComparer Comparer => _comparer;

	/// <summary>Returns the key that names the document a URI names under this policy.</summary>
	/// <param name="documentUri">The URI to name.</param>
	/// <returns>
	/// A key that is the same for every spelling of a document that the policy treats as one, and differs between
	/// documents. A <c>file</c> URI keys its path under the case rule of the innermost declared volume that contains
	/// it, and every other scheme keys its ordinal text.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The key is the one that <see cref="Comparer"/> compares, so a host that hashes it, as a store that keeps one
	/// file per document does, names two spellings of a document alike. The key is text for that use, not a URI or a path.
	/// It is stable across versions of the library for one policy, because such a store persists a hash of it, as the draft
	/// store of the documents package does in the names of its files.
	/// </remarks>
	public string GetIdentityKey(DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		return _comparer.GetKey(documentUri);
	}

	/// <summary>
	/// Determines whether two policies have the same <see cref="DefaultPathComparison"/> and the same
	/// <see cref="VolumePathComparisons"/> by content.
	/// </summary>
	/// <param name="other">The policy to compare with, or <see langword="null"/>.</param>
	/// <returns>
	/// <see langword="true"/> when the policies identify the same documents; otherwise, <see langword="false"/>.
	/// </returns>
	public bool Equals(DocumentIdentityPolicy? other)
	{
		if (other is null)
			return false;

		if (ReferenceEquals(this, other))
			return true;

		if (_defaultPathComparison != other._defaultPathComparison || _volumePathComparisons.Count != other._volumePathComparisons.Count)
			return false;

		foreach ((string volumeRootFolderPath, LocalPathComparisonPolicy policy) in _volumePathComparisons)
		{
			if (!other._volumePathComparisons.TryGetValue(volumeRootFolderPath, out LocalPathComparisonPolicy otherPolicy) || policy != otherPolicy)
				return false;
		}

		return true;
	}

	/// <summary>
	/// Returns a hash code over <see cref="DefaultPathComparison"/> and the content of
	/// <see cref="VolumePathComparisons"/>, whatever the order of the roots.
	/// </summary>
	/// <returns>The hash code.</returns>
	public override int GetHashCode()
	{
		int volumes = 0;

		foreach ((string volumeRootFolderPath, LocalPathComparisonPolicy policy) in _volumePathComparisons)
			volumes ^= HashCode.Combine(StringComparer.Ordinal.GetHashCode(volumeRootFolderPath), policy);

		return HashCode.Combine(_defaultPathComparison, volumes);
	}

	private static FrozenDictionary<string, LocalPathComparisonPolicy> NormalizeVolumes(
		IReadOnlyDictionary<string, LocalPathComparisonPolicy> volumePathComparisons
	)
	{
		Dictionary<string, LocalPathComparisonPolicy> normalized = new(StringComparer.Ordinal);
		HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);

		foreach ((string volumeRootFolderPath, LocalPathComparisonPolicy policy) in volumePathComparisons)
		{
			if (!LocalPath.TryNormalize(volumeRootFolderPath, out string normalizedVolumeRootFolderPath))
				throw new ArgumentException($"The volume root '{volumeRootFolderPath}' must be a fully qualified local path.", nameof(volumePathComparisons));

			if (!seen.Add(normalizedVolumeRootFolderPath))
				throw new ArgumentException($"The volume roots list '{normalizedVolumeRootFolderPath}' twice, ignoring case.", nameof(volumePathComparisons));

			normalized.Add(normalizedVolumeRootFolderPath, policy);
		}

		return normalized.ToFrozenDictionary(StringComparer.Ordinal);
	}
}
