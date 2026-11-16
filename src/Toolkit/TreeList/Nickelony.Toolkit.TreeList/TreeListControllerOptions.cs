namespace Nickelony.Toolkit.TreeList;

/// <summary>Stores the selection mode, the timing and the texts of a tree list controller.</summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression;
/// each option validates itself when assigned.
/// </remarks>
public sealed record TreeListControllerOptions
{
	private readonly TimeSpan _typeAheadTimeout = TimeSpan.FromMilliseconds(800.0);

	private readonly string _loadingText = "Loading...";
	private readonly string _errorText = "Failed to load";

	/// <summary>The default options: extended selection and an 800-millisecond type-ahead pause.</summary>
	public static TreeListControllerOptions Default { get; } = new();

	/// <summary>How many rows the user can select.</summary>
	public TreeListSelectionMode SelectionMode { get; init; } = TreeListSelectionMode.Extended;

	/// <summary>How long a pause ends the text typed to jump to a row.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not positive.</exception>
	public TimeSpan TypeAheadTimeout
	{
		get => _typeAheadTimeout;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero);
			_typeAheadTimeout = value;
		}
	}

	/// <summary>The text of the row below a node whose children are loading.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string LoadingText
	{
		get => _loadingText;
		init => _loadingText = value ?? throw new ArgumentNullException(nameof(value));
	}

	/// <summary>The text of the row below a node whose children failed to load.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ErrorText
	{
		get => _errorText;
		init => _errorText = value ?? throw new ArgumentNullException(nameof(value));
	}
}
