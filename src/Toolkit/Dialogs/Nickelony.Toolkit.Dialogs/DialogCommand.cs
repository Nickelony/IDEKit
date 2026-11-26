using System.Windows.Input;

namespace Nickelony.Toolkit.Dialogs;

/// <summary>The command of the accept or cancel button of a dialog view model: a delegate and the question whether it may run.</summary>
internal sealed class DialogCommand(Action execute, Func<bool> canExecute) : ICommand
{
	private EventHandler? _canExecuteChanged;

	event EventHandler? ICommand.CanExecuteChanged
	{
		add => _canExecuteChanged += value;
		remove => _canExecuteChanged -= value;
	}

	bool ICommand.CanExecute(object? parameter) => canExecute();

	void ICommand.Execute(object? parameter)
	{
		if (canExecute())
			execute();
	}

	internal void RaiseCanExecuteChanged() => _canExecuteChanged?.Invoke(this, EventArgs.Empty);
}
