using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Navigation;

/// <summary>
/// Decides how large a <see cref="NavigationHistory"/> grows, which caret moves it merges and how it tells two
/// documents apart.
/// </summary>
public sealed record NavigationHistoryOptions
{
	private int _maxPlaceCount = 50;
	private int _mergeLineDistance = 10;

	private DocumentIdentityPolicy _identityPolicy = new();

	/// <summary>The options a history uses when a host sets none.</summary>
	public static NavigationHistoryOptions Default { get; } = new();

	/// <summary>
	/// The most places that each list of the history keeps, so the oldest place leaves when a newer one arrives
	/// past the bound.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned count is less than one.</exception>
	/// <remarks>
	/// The bound holds for the back places, the forward places and the edit places, each on its own.
	/// </remarks>
	public int MaxPlaceCount
	{
		get => _maxPlaceCount;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
			_maxPlaceCount = value;
		}
	}

	/// <summary>
	/// The number of lines under which two places of one document are one place: a caret that moves
	/// less than this many lines from the place it is at takes that place along, and an edit that lands
	/// less than this many lines from the last edit place replaces it.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned distance is less than one.</exception>
	/// <remarks>
	/// The distance counts lines, not characters, so a long line and a short one weigh alike.
	/// </remarks>
	public int MergeLineDistance
	{
		get => _mergeLineDistance;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
			_mergeLineDistance = value;
		}
	}

	/// <summary>
	/// Decides which spellings of a document URI name one document, such as two paths that differ by case.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// The history takes the policy of the document store of the host, so a place and a store record that name
	/// one document match. The default is <see cref="DocumentIdentityPolicy.FileDefault"/> of the current platform.
	/// </remarks>
	public DocumentIdentityPolicy IdentityPolicy
	{
		get => _identityPolicy;
		init => _identityPolicy = value ?? throw new ArgumentNullException(nameof(IdentityPolicy));
	}
}
