using Nickelony.Toolkit.Commands;

namespace Nickelony.Toolkit.QuickPick.Commands;

/// <summary>
/// Carries the choices of a <see cref="CommandQuickPickProvider"/>: which commands it lists and what the mode shows.
/// </summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression;
/// each option validates itself when assigned.
/// </remarks>
public sealed record CommandQuickPickOptions
{
	private string _name = "Commands";
	private string _placeholder = "Type the name of a command to run";
	private string _emptyText = "No matching commands";

	/// <summary>The options with the default of every option.</summary>
	public static CommandQuickPickOptions Default { get; } = new();

	/// <summary>
	/// Whether the list holds the commands of kind <see cref="CommandKind.Query"/>;
	/// the default is <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// A query answers with data and the palette shows none, so a run from the palette has an effect only for a host
	/// that reads the answer from <see cref="CommandRunner.CommandRunCompleted"/>, such as a log panel.
	/// </remarks>
	public bool IncludeQueries { get; init; }

	/// <summary>The name of the mode, which the list of modes shows; the default is "Commands".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string Name
	{
		get => _name;
		init => _name = value ?? throw new ArgumentNullException(nameof(Name));
	}

	/// <summary>
	/// The hint shown in the empty text box while the mode is active; the default is "Type the name of a command
	/// to run".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string Placeholder
	{
		get => _placeholder;
		init => _placeholder = value ?? throw new ArgumentNullException(nameof(Placeholder));
	}

	/// <summary>
	/// The text of the row that a query without a match leaves; the default is "No matching commands".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string EmptyText
	{
		get => _emptyText;
		init => _emptyText = value ?? throw new ArgumentNullException(nameof(EmptyText));
	}

	/// <summary>
	/// The text of the separator above the recently run commands,
	/// or <see langword="null"/> to draw none; the default is "recently used".
	/// </summary>
	public string? RecentGroupLabel { get; init; } = "recently used";

	/// <summary>
	/// The text of the separator above the other commands,
	/// or <see langword="null"/> to draw none; the default is "other commands".
	/// </summary>
	public string? OtherGroupLabel { get; init; } = "other commands";
}
