using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Nickelony.Samples.Wpf;

/// <summary>The find and replace window: it edits the search of the workbench and runs its find and replace commands on the active pane.</summary>
internal sealed class SampleFindWindow : Window
{
	private readonly SampleWorkbench _workbench;

	private readonly TextBox _find = new() { MinWidth = 280, Margin = new Thickness(left: 0, top: 3, right: 0, bottom: 3) };
	private readonly TextBox _replace = new() { MinWidth = 280, Margin = new Thickness(left: 0, top: 3, right: 0, bottom: 3) };

	private readonly CheckBox _matchCase = new() { Content = "Match _case" };
	private readonly CheckBox _wholeWord = new() { Content = "Match _whole word" };
	private readonly CheckBox _regex = new() { Content = "Use _regular expressions" };

	private readonly TextBlock _result = new() { Opacity = 0.7, Margin = new Thickness(left: 0, top: 8, right: 0, bottom: 0) };

	/// <param name="workbench">The workbench whose search the window edits.</param>
	internal SampleFindWindow(SampleWorkbench workbench)
	{
		_workbench = workbench;

		Title = "Find and replace";
		SizeToContent = SizeToContent.WidthAndHeight;
		ResizeMode = ResizeMode.NoResize;
		ShowInTaskbar = false;
		WindowStyle = WindowStyle.ToolWindow;

		_find.Text = workbench.FindAndReplace.Search.FindText;
		_replace.Text = workbench.FindAndReplace.ReplaceText;
		_matchCase.IsChecked = workbench.FindAndReplace.Search.MatchCase;
		_wholeWord.IsChecked = workbench.FindAndReplace.Search.MatchWholeWord;
		_regex.IsChecked = workbench.FindAndReplace.Search.UseRegex;

		_find.TextChanged += (_, _) => UpdateSearch();
		_replace.TextChanged += (_, _) => workbench.FindAndReplace.ReplaceText = _replace.Text;

		foreach (CheckBox option in new[] { _matchCase, _wholeWord, _regex })
		{
			option.Margin = new Thickness(left: 0, top: 2, right: 0, bottom: 2);
			option.Click += (_, _) => UpdateSearch();
		}

		// The window shows the outcome of each command it runs, which the main status line shows too.
		void ShowResult(object? _, StatusChangedEventArgs e) => _result.Text = e.Message;

		workbench.StatusBar.StatusChanged += ShowResult;
		Closed += (_, _) => workbench.StatusBar.StatusChanged -= ShowResult;

		PreviewKeyDown += (_, e) =>
		{
			if (e.Key == Key.Enter)
				_workbench.FindAndReplace.FindNext();
			else if (e.Key == Key.Escape)
				Close();
		};

		var buttons = new WrapPanel { Margin = new Thickness(left: 0, top: 10, right: 0, bottom: 0) };

		buttons.Children.Add(CreateButton("Find _previous", () => _workbench.FindAndReplace.FindPrevious()));
		buttons.Children.Add(CreateButton("Find _next", () => _workbench.FindAndReplace.FindNext()));
		buttons.Children.Add(CreateButton("Find _all", _workbench.FindAndReplace.FindAll));
		buttons.Children.Add(CreateButton("Find in _files", _workbench.FindAndReplace.FindInFiles));
		buttons.Children.Add(CreateButton("Replace a_ll", _workbench.FindAndReplace.ReplaceAll));

		var fields = new Grid();

		fields.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		fields.ColumnDefinitions.Add(new ColumnDefinition());
		fields.RowDefinitions.Add(new RowDefinition());
		fields.RowDefinitions.Add(new RowDefinition());

		AddField(grid: fields, row: 0, label: "Find", box: _find);
		AddField(grid: fields, row: 1, label: "Replace", box: _replace);

		var layout = new StackPanel { Margin = new Thickness(14) };

		layout.Children.Add(fields);
		layout.Children.Add(_matchCase);
		layout.Children.Add(_wholeWord);
		layout.Children.Add(_regex);
		layout.Children.Add(buttons);
		layout.Children.Add(_result);

		Content = layout;

		Activated += (_, _) => _find.Focus();
	}

	/// <summary>Puts a selected single-line text in the find box, the way editors start a search from the selection.</summary>
	internal void Prefill(string selectedText)
	{
		if (selectedText.Length > 0 && !selectedText.Contains('\n'))
			_find.Text = selectedText;

		_find.SelectAll();
	}

	private static void AddField(Grid grid, int row, string label, TextBox box)
	{
		var text = new TextBlock
		{
			Text = label,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(left: 0, top: 0, right: 10, bottom: 0),
		};

		Grid.SetRow(text, row);
		Grid.SetRow(box, row);

		Grid.SetColumn(box, 1);

		grid.Children.Add(text);
		grid.Children.Add(box);
	}

	private static Button CreateButton(string caption, Action execute)
	{
		var button = new Button
		{
			Content = caption,
			Margin = new Thickness(left: 0, top: 0, right: 6, bottom: 0),
			Padding = new Thickness(left: 8, top: 2, right: 8, bottom: 2),
		};

		button.Click += (_, _) => execute();

		return button;
	}

	private void UpdateSearch()
	{
		_workbench.FindAndReplace.Search = new SampleSearchOptions(
			FindText: _find.Text,
			UseRegex: _regex.IsChecked == true,
			MatchCase: _matchCase.IsChecked == true,
			MatchWholeWord: _wholeWord.IsChecked == true
		);
	}
}
