namespace Nickelony.CodeKit.Editor.Diff;

/// <summary>The names that assistive technology reads for a merge panel and for its two conflict gutters.</summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the texts needed with a <c>with</c> expression; each text rejects
/// <see langword="null"/> when it is assigned. The gutters are built inside the panel, so a host cannot name them
/// by setting the automation name of a margin it holds.
/// </remarks>
public sealed record MergePanelLabels
{
	private string _automationName = "Merge";
	private string _currentMarginName = "Merge conflicts";
	private string _incomingMarginName = "Merge conflicts";

	/// <summary>The English names.</summary>
	public static MergePanelLabels Default { get; } = new();

	/// <summary>
	/// The name that assistive technology reads for the panel when the host set none; defaults to <c>Merge</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string AutomationName
	{
		get => _automationName;
		init => _automationName = value ?? throw new ArgumentNullException(nameof(AutomationName));
	}

	/// <summary>
	/// The name of the gutter of the current side, whose icons accept the current text; defaults to <c>Merge conflicts</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string CurrentMarginName
	{
		get => _currentMarginName;
		init => _currentMarginName = value ?? throw new ArgumentNullException(nameof(CurrentMarginName));
	}

	/// <summary>
	/// The name of the gutter of the incoming side, whose icons accept the incoming text; defaults to <c>Merge conflicts</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string IncomingMarginName
	{
		get => _incomingMarginName;
		init => _incomingMarginName = value ?? throw new ArgumentNullException(nameof(IncomingMarginName));
	}
}
