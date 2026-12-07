using System.Windows.Input;

namespace Nickelony.Toolkit.Commands.Surface;

/// <summary>
/// A command as a menu item or a toolbar button: its text, shortcut, state and the <see cref="ICommand"/> that runs it.
/// </summary>
/// <remarks>
/// The surface updates the state
/// members when the host calls <see cref="CommandRunner.RaiseCommandStateChanged"/> or
/// <see cref="CommandSurface.Refresh"/>, and raises <see cref="Changed"/> once when any of them changed, on the thread
/// that refreshed. A handler of <see cref="Changed"/> that throws is contained and reported to <c>reportFault</c> of the
/// surface, so it reaches neither the code that refreshed nor the handlers after it.
/// </remarks>
public sealed class SurfaceCommand : SurfaceEntry
{
	private readonly CommandRunner _runner;
	private readonly CommandDescriptor _descriptor;
	private readonly Action<Exception> _reportFault;
	private readonly RunCommand _command;

	internal SurfaceCommand(CommandRunner runner, CommandDescriptor descriptor, Action<Exception> reportFault, CommandPlacement? placement = null)
	{
		_runner = runner;
		_descriptor = descriptor;
		_reportFault = reportFault;
		_command = new RunCommand(this);

		CommandId = descriptor.Id;
		Placement = placement;
		AccessKey = descriptor.AccessKey;
		IconKey = descriptor.IconKey;
		IsCheckable = descriptor.IsCheckable;

		Title = descriptor.Title ?? descriptor.Id;
		HeaderText = AccessKeyText.Mark(Title, AccessKey);
		ShortcutText = string.Empty;
	}

	/// <summary>
	/// Raised after the title, the shortcut, the support, the availability or the checked state changed.
	/// </summary>
	/// <remarks>
	/// It is raised once for each refresh that changed one of them, on the thread that refreshed, which for a state
	/// notice is the thread of the dispatcher of the runner, or the thread that raised the notice when the runner has
	/// none. A handler that throws is contained and reported to <c>reportFault</c> of the surface, so it reaches neither
	/// the code that refreshed nor the handlers after it.
	/// </remarks>
	public event EventHandler? Changed;

	/// <summary>The id of the command that the item runs.</summary>
	public string CommandId { get; }

	/// <summary>
	/// The placement that put this item on its menu or toolbar, which names the container and the order, or <see langword="null"/> for
	/// an item of a context menu.
	/// </summary>
	public CommandPlacement? Placement { get; }

	/// <summary>
	/// The plain text of the item: the title of the hook, else the context title of the descriptor, else its title,
	/// else the id of the command.
	/// </summary>
	public string Title { get; private set; }

	/// <summary>
	/// The character of <see cref="Title"/> that is the access key, or <see langword="null"/> when the command
	/// has none.
	/// </summary>
	public char? AccessKey { get; }

	/// <summary>
	/// The title with the access key marked by an underscore before it, which a WPF or an Avalonia header displays
	/// as an access key.
	/// </summary>
	public string HeaderText { get; private set; }

	/// <summary>The host's key of the icon, or <see langword="null"/> when the command has none.</summary>
	public string? IconKey { get; }

	/// <summary>
	/// The display text of the shortcut that runs the command, or an empty string when the host reports none.
	/// </summary>
	public string ShortcutText { get; private set; }

	/// <summary>
	/// Whether the current document or context can ever run the command, which is <see langword="true"/>
	/// unless the descriptor declares a support check (<see cref="CommandDescriptor.WithSupport"/>)
	/// that says otherwise.
	/// </summary>
	/// <remarks>
	/// A command that is not supported is hidden: <see cref="SurfaceEntry.IsVisible"/> is <see langword="false"/>
	/// for it, and <see cref="IsEnabled"/> is too. A command that is supported but cannot start now stays visible
	/// and dimmed, with <see cref="UnavailableReason"/>.
	/// </remarks>
	public bool IsSupported { get; private set; } = true;

	/// <summary>Whether a run without arguments can start now.</summary>
	public bool IsEnabled { get; private set; }

	/// <summary>
	/// The reason the command cannot start now, or <see langword="null"/> when it can or declares no check.
	/// </summary>
	public string? UnavailableReason { get; private set; }

	/// <summary>Whether the command has a checked state.</summary>
	public bool IsCheckable { get; }

	/// <summary>
	/// Whether the command is on now, which is always <see langword="false"/> for a command that is not checkable.
	/// </summary>
	public bool IsChecked { get; private set; }

	/// <summary>
	/// The command that a menu item or a button binds to: it starts the command and follows <see cref="IsEnabled"/>.
	/// </summary>
	public ICommand Command => _command;

	internal void Refresh(CommandSurfaceHooks hooks)
	{
		string title = Normalize(hooks.GetTitle?.Invoke(_descriptor)) ?? ReadContextTitle(_descriptor) ?? _descriptor.Title ?? CommandId;
		string shortcut = Normalize(hooks.GetShortcutText?.Invoke(_descriptor)) ?? string.Empty;

		// One reading, so a check of the host runs once for each refresh and not once for each question.
		CommandAvailabilityState state = _runner.GetAvailabilityState(CommandId);

		bool supported = state.IsSupported;
		bool enabled = state.CanRun;
		string? reason = state.UnavailableReason;
		bool isChecked = IsCheckable && ReadChecked(_descriptor);

		bool changed =
			!string.Equals(title, Title, StringComparison.Ordinal)
			|| !string.Equals(shortcut, ShortcutText, StringComparison.Ordinal)
			|| supported != IsSupported
			|| enabled != IsEnabled
			|| reason != UnavailableReason
			|| isChecked != IsChecked;

		if (!changed)
			return;

		bool enabledChanged = enabled != IsEnabled;

		Title = title;
		HeaderText = AccessKeyText.Mark(title, AccessKey);
		ShortcutText = shortcut;
		IsSupported = supported;
		IsEnabled = enabled;
		UnavailableReason = reason;
		IsChecked = isChecked;

		if (enabledChanged)
			_command.RaiseCanExecuteChanged();

		RaiseChanged();
	}

	private void RaiseChanged() => Raise(this, Changed, _reportFault);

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
			return descriptor.IsChecked();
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

		bool ICommand.CanExecute(object? parameter) => owner.IsEnabled;

		void ICommand.Execute(object? parameter) => owner._runner.Start(new CommandRunRequest(owner.CommandId));

		internal void RaiseCanExecuteChanged() => _canExecuteChanged?.Invoke(this, EventArgs.Empty);
	}
}
