namespace Nickelony.Toolkit.MessageBox;

/// <summary>Carries the choices of one message box beyond its message, buttons and icon.</summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression; each option validates itself when assigned.
/// </remarks>
public sealed record MessageBoxWindowOptions
{
	private MessageBoxLabels _labels = MessageBoxLabels.Default;

	/// <summary>The options with the default of every option.</summary>
	public static MessageBoxWindowOptions Default { get; } = new();

	/// <summary>The texts of the preset buttons; the default is <see cref="MessageBoxLabels.Default"/>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public MessageBoxLabels Labels
	{
		get => _labels;
		init => _labels = value ?? throw new ArgumentNullException(nameof(Labels));
	}

	/// <summary>Whether the window plays the system sound of its icon when it opens; the default is <see langword="true"/>.</summary>
	/// <remarks>
	/// Only a WPF window plays a sound, because Avalonia has no system sounds.
	/// </remarks>
	public bool PlaysSound { get; init; } = true;
}
