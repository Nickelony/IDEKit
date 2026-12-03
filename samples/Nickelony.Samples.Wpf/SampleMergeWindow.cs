using System.IO;
using System.Windows;
using System.Windows.Controls;
using ICSharpCode.AvalonEdit.Highlighting;
using Nickelony.CodeKit.Editor.Diff;
using Nickelony.CodeKit.Editor.Wpf.Diff;

namespace Nickelony.Samples.Wpf;

/// <summary>
/// A window that merges two edits of one text in a <see cref="MergePanel"/>, with the conflicts one click apart.
/// </summary>
internal sealed class SampleMergeWindow : Window
{
	private readonly MergePanel _panel = new();

	private readonly TextBlock _status = new()
	{
		VerticalAlignment = VerticalAlignment.Center,
		Margin = new Thickness(left: 6, top: 0, right: 6, bottom: 0),
	};

	private readonly Button _showBase = new() { Content = "Show _base" };
	private readonly Button _save = new() { Content = "_Save merged copy" };

	/// <param name="title">The title of the window.</param>
	/// <param name="baseFile">The file of the common ancestor.</param>
	/// <param name="currentFile">
	/// The file of the current side, which a text merge calls ours; the merged copy is written beside it.
	/// </param>
	/// <param name="incomingFile">The file of the incoming side, which a text merge calls theirs.</param>
	internal SampleMergeWindow(string title, string baseFile, string currentFile, string incomingFile)
	{
		Title = title;
		Width = 1200;
		Height = 800;
		ShowInTaskbar = false;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;

		_panel.BaseTitle = $"Base - {Path.GetFileName(baseFile)}";
		_panel.CurrentTitle = $"Current - {Path.GetFileName(currentFile)}";
		_panel.IncomingTitle = $"Incoming - {Path.GetFileName(incomingFile)}";
		_panel.ResultTitle = "Result";
		_panel.SyntaxHighlighting = HighlightingManager.Instance.GetDefinitionByExtension(Path.GetExtension(currentFile));
		_panel.ResolutionChanged += (_, e) => ShowResolution(e);

		_panel.SetMerge(File.ReadAllText(baseFile), File.ReadAllText(currentFile), File.ReadAllText(incomingFile));

		var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6) };

		toolbar.Children.Add(CreateButton("_Previous conflict", () => _panel.GoToPreviousConflict()));
		toolbar.Children.Add(CreateButton("_Next conflict", () => _panel.GoToNextConflict()));
		toolbar.Children.Add(CreateButton("Accept _current", () => _panel.ResolveAtCaret(MergeResolution.AcceptCurrent)));
		toolbar.Children.Add(CreateButton("Accept _incoming", () => _panel.ResolveAtCaret(MergeResolution.AcceptIncoming)));
		toolbar.Children.Add(CreateButton("Accept bo_th", () => _panel.ResolveAtCaret(MergeResolution.AcceptBoth)));
		toolbar.Children.Add(CreateButton("I_gnore", () => _panel.ResolveAtCaret(MergeResolution.Ignore)));

		_showBase.Click += (_, _) => ToggleBase();
		_showBase.Padding = new Thickness(left: 10, top: 2, right: 10, bottom: 2);
		_showBase.Margin = new Thickness(left: 0, top: 0, right: 6, bottom: 0);

		toolbar.Children.Add(_showBase);

		_save.Click += (_, _) => SaveMergedCopy(currentFile);
		_save.Padding = new Thickness(left: 10, top: 2, right: 10, bottom: 2);

		toolbar.Children.Add(_save);
		toolbar.Children.Add(_status);

		var layout = new DockPanel();

		DockPanel.SetDock(toolbar, Dock.Top);

		layout.Children.Add(toolbar);
		layout.Children.Add(_panel);

		Content = layout;

		ShowResolution(new ResolutionChangedEventArgs(_panel.Result));
	}

	private static Button CreateButton(string caption, Action execute)
	{
		var button = new Button
		{
			Content = caption,
			Padding = new Thickness(left: 10, top: 2, right: 10, bottom: 2),
			Margin = new Thickness(left: 0, top: 0, right: 6, bottom: 0),
		};

		button.Click += (_, _) => execute();

		return button;
	}

	private void ShowResolution(ResolutionChangedEventArgs e)
	{
		_status.Text = e.IsResolved ? "All conflicts are resolved." : $"{e.UnresolvedCount} unresolved conflict(s).";
		_save.IsEnabled = e.IsResolved;
	}

	private void ToggleBase()
	{
		_panel.ShowBase = !_panel.ShowBase;
		_showBase.Content = _panel.ShowBase ? "Hide _base" : "Show _base";
	}

	private void SaveMergedCopy(string currentFile)
	{
		string path = Path.Combine(
			Path.GetDirectoryName(currentFile) ?? string.Empty,
			$"{Path.GetFileNameWithoutExtension(currentFile)}.merged{Path.GetExtension(currentFile)}"
		);

		File.WriteAllText(path, _panel.ResultText);
		_status.Text = $"Saved {Path.GetFileName(path)}.";
	}
}
