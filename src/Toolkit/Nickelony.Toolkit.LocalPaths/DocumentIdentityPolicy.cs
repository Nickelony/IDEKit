using System.Collections.Frozen;

namespace Nickelony.Toolkit.LocalPaths;

/// <summary>Decides which spellings of a document URI name one document.</summary>
/// <remarks>
/// A <c>file</c> URI is identified by its path
/// under the case rule of the innermost declared volume that contains it, and every other scheme compares ordinally.
/// The policy covers case only, and a volume is declared, never probed. Two policies are equal
/// when they have the same <see cref="FileDefault"/> and the same <see cref="Volumes"/> by content.
/// </remarks>
public sealed record DocumentIdentityPolicy
{
	private readonly LocalPathComparisonPolicy _fileDefault = LocalPathComparisonPolicy.ForCurrentPlatform;
	private readonly FrozenDictionary<string, LocalPathComparisonPolicy> _volumes = FrozenDictionary<string, LocalPathComparisonPolicy>.Empty;
	private readonly DocumentUriComparer _comparer;

	/// <summary>Initializes the policy of the current platform, with no declared volume.</summary>
	public DocumentIdentityPolicy() => _comparer = new DocumentUriComparer(_fileDefault, _volumes);

	/// <summary>
	/// The case rule of a <c>file</c> path outside every declared volume,
	/// which defaults to <see cref="LocalPathComparisonPolicy.ForCurrentPlatform"/>.
	/// </summary>
	public LocalPathComparisonPolicy FileDefault
	{
		get => _fileDefault;
		init
		{
			_fileDefault = value;
			_comparer = new DocumentUriComparer(_fileDefault, _volumes);
		}
	}

	/// <summary>The case rule of each declared volume, keyed by its root folder, which is empty by default.</summary>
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
	public IReadOnlyDictionary<string, LocalPathComparisonPolicy> Volumes
	{
		get => _volumes;
		init
		{
			_volumes = NormalizeVolumes(value ?? throw new ArgumentNullException(nameof(Volumes)));
			_comparer = new DocumentUriComparer(_fileDefault, _volumes);
		}
	}

	/// <summary>The comparer that implements the policy, which is the same instance on every access.</summary>
	public DocumentUriComparer Comparer => _comparer;

	/// <summary>
	/// Determines whether two policies have the same <see cref="FileDefault"/> and the same <see cref="Volumes"/>
	/// by content.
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

		if (_fileDefault != other._fileDefault || _volumes.Count != other._volumes.Count)
			return false;

		foreach ((string root, LocalPathComparisonPolicy policy) in _volumes)
		{
			if (!other._volumes.TryGetValue(root, out LocalPathComparisonPolicy otherPolicy) || policy != otherPolicy)
				return false;
		}

		return true;
	}

	/// <summary>
	/// Returns a hash code over <see cref="FileDefault"/> and the content of <see cref="Volumes"/>, whatever the order
	/// of the roots.
	/// </summary>
	/// <returns>The hash code.</returns>
	public override int GetHashCode()
	{
		int volumes = 0;

		foreach ((string root, LocalPathComparisonPolicy policy) in _volumes)
			volumes ^= HashCode.Combine(StringComparer.Ordinal.GetHashCode(root), policy);

		return HashCode.Combine(_fileDefault, volumes);
	}

	private static FrozenDictionary<string, LocalPathComparisonPolicy> NormalizeVolumes(
		IReadOnlyDictionary<string, LocalPathComparisonPolicy> volumes
	)
	{
		Dictionary<string, LocalPathComparisonPolicy> normalized = new(StringComparer.Ordinal);
		HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);

		foreach ((string root, LocalPathComparisonPolicy policy) in volumes)
		{
			if (!LocalPath.TryNormalize(root, out string normalizedRoot))
				throw new ArgumentException($"The volume root '{root}' must be a fully qualified local path.", nameof(volumes));

			if (!seen.Add(normalizedRoot))
				throw new ArgumentException($"The volume roots list '{normalizedRoot}' twice, ignoring case.", nameof(volumes));

			normalized.Add(normalizedRoot, policy);
		}

		return normalized.ToFrozenDictionary(StringComparer.Ordinal);
	}
}
