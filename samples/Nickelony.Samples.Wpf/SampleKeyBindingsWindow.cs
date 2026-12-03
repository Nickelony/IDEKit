using System.Windows;
using System.Windows.Controls;
using Nickelony.Toolkit.KeyBindings;
using Nickelony.Toolkit.KeyBindings.Wpf;

namespace Nickelony.Samples.Wpf;

/// <summary>
/// The key bindings window: it lists the commands with their shortcuts, records a new shortcut from a key press
/// and applies or resets it.
/// </summary>
internal sealed class SampleKeyBindingsWindow : Window
{
	private readonly SampleWorkbench _workbench;
	private readonly ListBox _commands = new() { Height = 320 };

	private readonly TextBox _recorder = new()
	{
		IsReadOnly = true,
		MinWidth = 220,
		ToolTip = "Press a shortcut",
	};

	private readonly CheckBox _byPosition = new()
	{
		Content = "Bind to the key position",
		ToolTip = "Binds the key at this place on every layout, such as W of WASD, instead of the key that the layout calls W",
		Margin = new Thickness(left: 0, top: 0, right: 0, bottom: 6),
	};

	private readonly TextBlock _result = new() { Opacity = 0.7, Margin = new Thickness(left: 0, top: 8, right: 0, bottom: 0) };

	// The recorder decides which keys the box leaves to the focus order; the window reads the press itself, so it never reads the draft.
	private readonly KeyChordRecorder _focusGate = new();

	private KeyPress? _recorded;

	/// <param name="workbench">The workbench whose commands and key bindings the window shows.</param>
	internal SampleKeyBindingsWindow(SampleWorkbench workbench)
	{
		_workbench = workbench;

		Title = "Key bindings";
		Width = 520;
		SizeToContent = SizeToContent.Height;
		ResizeMode = ResizeMode.NoResize;
		ShowInTaskbar = false;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;

		// The adapter turns the key event into a UI-framework-neutral press, which holds the key and its place; the box below picks the reading.
		_recorder.PreviewKeyDown += (_, e) =>
		{
			// Tab and Shift+Tab stay unhandled so the focus can leave the box; Ctrl+Tab and the other modifiers still record.
			if (_focusGate.Record(e) is KeyChordRecordOutcome.PassedOn)
				return;

			if (e.ToKeyPress() is { } press)
			{
				_recorded = press;
				ShowRecorded();
			}

			e.Handled = true;
		};

		_byPosition.Click += (_, _) => ShowRecorded();

		var buttons = new WrapPanel { Margin = new Thickness(left: 0, top: 8, right: 0, bottom: 0) };

		buttons.Children.Add(CreateButton("_Apply", () => ApplyAsync(takeOver: false)));
		buttons.Children.Add(CreateButton("_Take over", () => ApplyAsync(takeOver: true)));
		buttons.Children.Add(CreateButton("_Reset", () => RunAsync(id => _workbench.Commands.KeyBindings.ResetAsync(id))));
		buttons.Children.Add(CreateButton("Reset a_ll", async () => Show(await _workbench.Commands.KeyBindings.ResetAllAsync())));

		var layout = new StackPanel { Margin = new Thickness(14) };

		layout.Children.Add(_commands);

		layout.Children.Add(
			new TextBlock { Text = "New shortcut for the selected command", Margin = new Thickness(left: 0, top: 10, right: 0, bottom: 4) }
		);

		layout.Children.Add(_byPosition);
		layout.Children.Add(_recorder);
		layout.Children.Add(buttons);
		layout.Children.Add(_result);

		Content = layout;

		workbench.Commands.KeyBindings.BindingsChanged += HandleBindingsChanged;
		Closed += (_, _) => workbench.Commands.KeyBindings.BindingsChanged -= HandleBindingsChanged;

		ShowCommands();
	}

	private static Button CreateButton(string caption, Func<Task> execute)
	{
		var button = new Button
		{
			Content = caption,
			Margin = new Thickness(left: 0, top: 0, right: 6, bottom: 0),
			Padding = new Thickness(left: 8, top: 2, right: 8, bottom: 2),
		};

		button.Click += async (_, _) => await execute();

		return button;
	}

	private void HandleBindingsChanged(object? sender, BindingsChangedEventArgs e) => ShowCommands();

	private void ShowCommands()
	{
		int selected = _commands.SelectedIndex;
		_commands.Items.Clear();

		foreach (KeyBindingDescriptor descriptor in _workbench.Commands.KeyBindings.Descriptors)
		{
			var shortcut = new TextBlock { Text = DescribeShortcut(descriptor.CommandId), Opacity = 0.7 };

			var row = new DockPanel
			{
				Tag = descriptor.CommandId,
				LastChildFill = true,
				Width = 460,
			};

			DockPanel.SetDock(shortcut, Dock.Right);

			row.Children.Add(shortcut);
			row.Children.Add(new TextBlock { Text = _workbench.Commands.GetTitle(descriptor.CommandId) });
			_commands.Items.Add(row);
		}

		_commands.SelectedIndex = selected;
	}

	private string DescribeShortcut(string commandId)
	{
		SampleKeyBindings keys = _workbench.Commands.KeyBindings;
		return keys.IsBoundByPosition(commandId) ? $"{keys.GetShortcutText(commandId)} (key position)" : keys.GetShortcutText(commandId);
	}

	private void ShowRecorded()
	{
		if (_recorded is not { } press || SampleKeyBindings.SelectStroke(press, _byPosition.IsChecked == true) is not { } stroke)
			return;

		string text = _workbench.Commands.KeyBindings.GetDisplayText(stroke);
		_recorder.Text = stroke.Kind == KeyStrokeKind.Position ? $"{text} (key position)" : text;
	}

	private async Task ApplyAsync(bool takeOver)
	{
		if (_recorded is not { } press || SampleKeyBindings.SelectStroke(press, _byPosition.IsChecked == true) is not { } stroke)
		{
			Show("Press a shortcut in the box first");
			return;
		}

		await RunAsync(id => _workbench.Commands.KeyBindings.RebindAsync(id, stroke, takeOver));
	}

	private async Task RunAsync(Func<string, Task<string>> action)
	{
		if (_commands.SelectedItem is DockPanel { Tag: string commandId })
			Show(await action(commandId));
		else
			Show("Select a command first");
	}

	private void Show(string message) => _result.Text = message;
}
