using System.Windows;
using System.Windows.Controls;
using Nickelony.CodeKit.Editor.Diff;
using Nickelony.CodeKit.Editor.Wpf.Diff;

namespace Nickelony.Samples.Wpf;

/// <summary>
/// A window that compares two texts in a <see cref="DiffPanel"/>, side by side or inline, with the changes
/// one click apart.
/// </summary>
internal sealed class SampleDiffWindow : Window
{
	private readonly DiffPanel _panel = new();
	private readonly Button _layout = new() { Content = "_Inline" };

	/// <param name="title">The title of the window.</param>
	/// <param name="originalText">
	/// The text on the left, which the panel never edits except when the user stages a hunk.
	/// </param>
	/// <param name="modifiedText">The text on the right.</param>
	/// <param name="apply">
	/// Takes the modified text when the user applies it, or <see langword="null"/> for a comparison
	/// that changes nothing.
	/// </param>
	internal SampleDiffWindow(string title, string originalText, string modifiedText, Action<string>? apply)
	{
		Title = title;
		Width = 1100;
		Height = 700;
		ShowInTaskbar = false;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;

		_panel.OriginalText = originalText;
		_panel.ModifiedText = modifiedText;
		_panel.IsModifiedReadOnly = apply is null;

		var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6) };

		toolbar.Children.Add(CreateButton("_Previous change", () => _panel.GoToPreviousChange()));
		toolbar.Children.Add(CreateButton("_Next change", () => _panel.GoToNextChange()));

		_layout.Click += (_, _) => ToggleLayout();
		_layout.Padding = new Thickness(left: 10, top: 2, right: 10, bottom: 2);
		_layout.Margin = new Thickness(left: 0, top: 0, right: 6, bottom: 0);

		toolbar.Children.Add(_layout);

		if (apply is not null)
			toolbar.Children.Add(CreateButton("_Apply to editor", () => apply(_panel.ModifiedText)));

		var layout = new DockPanel();

		DockPanel.SetDock(toolbar, Dock.Top);

		layout.Children.Add(toolbar);
		layout.Children.Add(_panel);

		Content = layout;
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

	private void ToggleLayout()
	{
		bool toInline = _panel.Layout == DiffLayoutMode.SideBySide;

		_panel.Layout = toInline ? DiffLayoutMode.Inline : DiffLayoutMode.SideBySide;
		_layout.Content = toInline ? "_Side by side" : "_Inline";
	}
}
