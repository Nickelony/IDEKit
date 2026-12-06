namespace Nickelony.CodeKit.Editor.Diff;

/// <summary>The names that assistive technology reads for a diff panel and for its two hunk gutters.</summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the texts needed with a <c>with</c> expression; each text rejects
/// <see langword="null"/> when it is assigned. The gutters are built inside the panel, so a host cannot name them
/// by setting the automation name of a margin it holds.
/// </remarks>
public sealed record DiffPanelLabels
{
	private string _automationName = "Diff";
	private string _stageMarginName = "Diff hunks";
	private string _revertMarginName = "Diff hunks";

	/// <summary>The English names.</summary>
	public static DiffPanelLabels Default { get; } = new();

	/// <summary>
	/// The name that assistive technology reads for the panel when the host set none; defaults to <c>Diff</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string AutomationName
	{
		get => _automationName;
		init => _automationName = value ?? throw new ArgumentNullException(nameof(AutomationName));
	}

	/// <summary>
	/// The name of the gutter of the original text, whose icons stage a hunk; defaults to <c>Diff hunks</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string StageMarginName
	{
		get => _stageMarginName;
		init => _stageMarginName = value ?? throw new ArgumentNullException(nameof(StageMarginName));
	}

	/// <summary>
	/// The name of the gutter of the modified text, whose icons revert a hunk; defaults to <c>Diff hunks</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string RevertMarginName
	{
		get => _revertMarginName;
		init => _revertMarginName = value ?? throw new ArgumentNullException(nameof(RevertMarginName));
	}
}
