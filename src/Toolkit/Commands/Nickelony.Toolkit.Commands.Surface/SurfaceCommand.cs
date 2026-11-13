using System.Windows.Input;

namespace Nickelony.Toolkit.Commands.Surface;

/// <summary>A command as a menu item or a toolbar button: its text, shortcut, state and the <see cref="ICommand"/> that runs it.</summary>
/// <remarks>
/// The surface updates the state members when the host calls <see cref="CommandRunner.NotifyStateChanged"/> or <see cref="CommandSurface.Refresh"/>,
/// and raises <see cref="Changed"/> once when any of them changed, on the thread that refreshed.
/// </remarks>
public sealed class SurfaceCommand : SurfaceEntry
{
	private readonly CommandRunner _runner;
	private readonly CommandDescriptor _descriptor;
	private readonly RunCommand _command;

	private string _title;
	private string _headerText;
	private string _shortcutText;

	private bool _isEnabled;
	private string? _disabledReason;
	private bool _isChecked;

	internal SurfaceCommand(CommandRunner runner, CommandDescriptor descriptor)
	{
		_runner = runner;
		_descriptor = descriptor;
		_command = new RunCommand(this);

		CommandId = descriptor.Id;
		AccessKey = descriptor.AccessKey;
		IconId = descriptor.IconId;
		IsCheckable = descriptor.IsCheckable;

		_title = descriptor.Title ?? descriptor.Id;
		_headerText = AccessKeyText.Mark(_title, AccessKey);
		_shortcutText = string.Empty;
	}

	/// <summary>Raised after the title, the shortcut, the availability or the checked state changed.</summary>
	public event EventHandler? Changed;

	/// <summary>The id of the command that the item runs.</summary>
	public string CommandId { get; }

	/// <summary>
	/// The plain text of the item: the title of the hook, else the context title of the descriptor, else its title, else the id of the command.
	/// </summary>
	public string Title => _title;

	/// <summary>The character of <see cref="Title"/> that is the access key, or <see langword="null"/> when the command has none.</summary>
	public char? AccessKey { get; }

	/// <summary>
	/// The title with the access key marked by an underscore before it, which a WPF or an Avalonia header displays as an access key.
	/// </summary>
	public string HeaderText => _headerText;

	/// <summary>The host's key of the icon, or <see langword="null"/> when the command has none.</summary>
	public string? IconId { get; }

	/// <summary>The display text of the shortcut that runs the command, or an empty string when the host reports none.</summary>
	public string ShortcutText => _shortcutText;

	/// <summary>Whether a run without arguments can start now.</summary>
	public bool IsEnabled => _isEnabled;

	/// <summary>The reason the command cannot start now, or <see langword="null"/> when it can or declares no check.</summary>
	public string? DisabledReason => _disabledReason;

	/// <summary>Whether the command has a checked state.</summary>
	public bool IsCheckable { get; }

	/// <summary>Whether the command is on now, which is always <see langword="false"/> for a command that is not checkable.</summary>
	public bool IsChecked => _isChecked;

	/// <summary>The command that a menu item or a button binds to: it starts the command and follows <see cref="IsEnabled"/>.</summary>
	public ICommand Command => _command;

	internal void Refresh(CommandSurfaceHooks hooks)
	{
		string title = Normalize(hooks.GetTitle?.Invoke(_descriptor)) ?? ReadContextTitle(_descriptor) ?? _descriptor.Title ?? CommandId;
		string shortcut = Normalize(hooks.GetShortcutText?.Invoke(_descriptor)) ?? string.Empty;

		bool enabled = _runner.CanRun(CommandId);
		string? reason = _runner.GetUnavailableReason(CommandId);
		bool isChecked = IsCheckable && ReadChecked(_descriptor);

		bool changed =
			!string.Equals(title, _title, StringComparison.Ordinal)
			|| !string.Equals(shortcut, _shortcutText, StringComparison.Ordinal)
			|| enabled != _isEnabled
			|| reason != _disabledReason
			|| isChecked != _isChecked;

		if (!changed)
			return;

		bool enabledChanged = enabled != _isEnabled;

		_title = title;
		_headerText = AccessKeyText.Mark(title, AccessKey);
		_shortcutText = shortcut;
		_isEnabled = enabled;
		_disabledReason = reason;
		_isChecked = isChecked;

		if (enabledChanged)
			_command.RaiseCanExecuteChanged();

		Changed?.Invoke(this, EventArgs.Empty);
	}

	private static string? Normalize(string? text) => string.IsNullOrEmpty(text) ? null : text;

	// A function of the host that throws counts as unchecked and untitled, as the runner treats a check: the run reports the fault, and a menu opens.
	private static string? ReadContextTitle(CommandDescriptor descriptor)
	{
		try
		{
			return descriptor.GetContextTitle();
		}
		catch (Exception)
		{
			return null;
		}
	}

	private static bool ReadChecked(CommandDescriptor descriptor)
	{
		try
		{
			return descriptor.GetIsChecked();
		}
		catch (Exception)
		{
			return false;
		}
	}

	private sealed class RunCommand(SurfaceCommand owner) : ICommand
	{
		private EventHandler? _canExecuteChanged;

		event EventHandler? ICommand.CanExecuteChanged
		{
			add => _canExecuteChanged += value;
			remove => _canExecuteChanged -= value;
		}

		bool ICommand.CanExecute(object? parameter) => owner._isEnabled;

		void ICommand.Execute(object? parameter) => owner._runner.Start(new CommandRunRequest(owner.CommandId));

		internal void RaiseCanExecuteChanged() => _canExecuteChanged?.Invoke(this, EventArgs.Empty);
	}
}
