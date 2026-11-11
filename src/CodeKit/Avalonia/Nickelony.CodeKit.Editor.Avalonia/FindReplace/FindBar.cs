using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nickelony.CodeKit.Editor.Avalonia.Media;

namespace Nickelony.CodeKit.Editor.Avalonia.FindReplace;

public partial class FindBar : Border
{
	private static readonly IBrush s_problemBrush = BrushAndPenFactory.CreateBrush(Color.FromRgb(0xE0, 0x6C, 0x60));

	private readonly TextBox _findBox = new() { Width = 220 };
	private readonly TextBox _replaceBox = new() { Width = 220 };

	private readonly ToggleButton _matchCase = CreateToggle("Aa", "Match case (Alt+C)");
	private readonly ToggleButton _matchWholeWord = CreateToggle("W", "Match whole word (Alt+W)");
	private readonly ToggleButton _useRegex = CreateToggle(".*", "Use regular expression (Alt+R)");
	private readonly ToggleButton _preserveCase = CreateToggle("AB", "Preserve case (Alt+P)");
	private readonly ToggleButton _selectionScope = CreateToggle("Sel", "Find in selection (Alt+L)");
	private readonly ToggleButton _replaceToggle = CreateToggle("▸", "Show replace");

	private readonly TextBlock _summary = new() { MinWidth = 64, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(left: 6, top: 0, right: 6, bottom: 0) };
	private readonly StackPanel _replaceRow = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(left: 26, top: 3, right: 0, bottom: 0) };

	/// <summary>The brush of the text and the glyphs of the bar, which the controls of the bar inherit.</summary>
	public IBrush? Foreground
	{
		get => TextElement.GetForeground(this);
		set => TextElement.SetForeground(this, value);
	}

	private string FindText
	{
		get => _findBox.Text ?? string.Empty;
		set => _findBox.Text = value;
	}

	private string ReplaceInput
	{
		get => _replaceBox.Text ?? string.Empty;
		set => _replaceBox.Text = value;
	}

	private bool MatchCaseOn
	{
		get => _matchCase.IsChecked == true;
		set => _matchCase.IsChecked = value;
	}

	private bool MatchWholeWordOn
	{
		get => _matchWholeWord.IsChecked == true;
		set => _matchWholeWord.IsChecked = value;
	}

	private bool UseRegexOn
	{
		get => _useRegex.IsChecked == true;
		set => _useRegex.IsChecked = value;
	}

	private bool PreserveCaseOn
	{
		get => _preserveCase.IsChecked == true;
		set => _preserveCase.IsChecked = value;
	}

	private bool SelectionScopeOn
	{
		get => _selectionScope.IsChecked == true;
		set => _selectionScope.IsChecked = value;
	}

	private static ToggleButton CreateToggle(string text, string toolTip)
	{
		var toggle = new ToggleButton
		{
			Content = text,
			MinWidth = 26,
			Margin = new Thickness(1),
			Padding = new Thickness(left: 4, top: 2, right: 4, bottom: 2),
		};

		ToolTip.SetTip(toggle, toolTip);

		return toggle;
	}

	private static Button CreateButton(string text, string toolTip)
	{
		var button = new Button
		{
			Content = text,
			MinWidth = 26,
			Margin = new Thickness(1),
			Padding = new Thickness(left: 4, top: 2, right: 4, bottom: 2),
		};

		ToolTip.SetTip(button, toolTip);

		return button;
	}

	private void BuildContent()
	{
		HorizontalAlignment = HorizontalAlignment.Right;
		VerticalAlignment = VerticalAlignment.Top;
		Margin = new Thickness(left: 0, top: 0, right: 18, bottom: 0);
		Padding = new Thickness(4);
		BorderThickness = new Thickness(1);
		Background = BrushAndPenFactory.CreateBrush(Color.FromRgb(0xF3, 0xF3, 0xF3));
		BorderBrush = BrushAndPenFactory.CreateBrush(Color.FromRgb(0xC8, 0xC8, 0xC8));
		Foreground = BrushAndPenFactory.CreateBrush(Color.FromRgb(0x1F, 0x1F, 0x1F));

		ToolTip.SetTip(_findBox, "Find");
		ToolTip.SetTip(_replaceBox, "Replace");

		Button previous = CreateButton("↑", "Previous match (Shift+Enter)");
		Button next = CreateButton("↓", "Next match (Enter)");
		Button close = CreateButton("✕", "Close (Esc)");
		Button replace = CreateButton("Replace", "Replace (Enter)");
		Button replaceAll = CreateButton("All", "Replace all (Ctrl+Alt+Enter)");

		previous.Click += (_, _) => HandleStepClicked(forward: false);
		next.Click += (_, _) => HandleStepClicked(forward: true);
		close.Click += (_, _) => Close();
		replace.Click += (_, _) => HandleReplaceClicked(all: false);
		replaceAll.Click += (_, _) => HandleReplaceClicked(all: true);

		_findBox.PropertyChanged += (_, e) =>
		{
			if (e.Property == TextBox.TextProperty)
				HandleQueryEdited();
		};

		_replaceBox.PropertyChanged += (_, e) =>
		{
			if (e.Property == TextBox.TextProperty)
				HandleReplaceEdited();
		};

		foreach (ToggleButton toggle in new[] { _matchCase, _matchWholeWord, _useRegex, _preserveCase })
			toggle.Click += (_, _) => HandleToggleClicked();

		_selectionScope.Click += (_, _) =>
		{
			HandleScopeToggled();
			FocusQueryBox(selectAll: false);
		};

		_replaceToggle.Click += (_, _) => ShowReplaceRow(_replaceToggle.IsChecked == true);

		var topRow = new StackPanel { Orientation = Orientation.Horizontal };

		foreach (Control element in new Control[] { _replaceToggle, _findBox, _matchCase, _matchWholeWord, _useRegex, _summary, previous, next, _selectionScope, close })
			topRow.Children.Add(element);

		foreach (Control element in new Control[] { _replaceBox, _preserveCase, replace, replaceAll })
			_replaceRow.Children.Add(element);

		_replaceRow.IsVisible = false;

		var layout = new StackPanel();

		layout.Children.Add(topRow);
		layout.Children.Add(_replaceRow);

		Child = layout;
	}

	private void ShowBar(bool isShown) => IsVisible = isShown;

	private void ShowReplaceRow(bool isShown)
	{
		_replaceRow.IsVisible = isShown;
		_replaceToggle.IsChecked = isShown;
		_replaceToggle.Content = isShown ? "▾" : "▸";
	}

	private void FocusQueryBox(bool selectAll)
	{
		_findBox.Focus();

		if (selectAll)
			_findBox.SelectAll();
	}

	private void ShowSummary(string text, bool isProblem, string? toolTip)
	{
		_summary.Text = text;

		ToolTip.SetTip(_summary, toolTip);

		if (isProblem)
			_summary.Foreground = s_problemBrush;
		else
			_summary.ClearValue(TextBlock.ForegroundProperty);
	}

	private static void PostRefresh(Action refresh) => Dispatcher.UIThread.Post(refresh, DispatcherPriority.Background);

	private void AttachKeyHandlers()
	{
		AddHandler(KeyDownEvent, (_, e) => e.Handled |= HandleKeyEvent(e, _replaceBox.IsKeyboardFocusWithin ? KeySourceKind.ReplaceBox : KeySourceKind.FindBox), RoutingStrategies.Tunnel);
		_editor.TextArea.AddHandler(KeyDownEvent, (_, e) => e.Handled |= HandleKeyEvent(e, KeySourceKind.Editor), RoutingStrategies.Tunnel);
	}

	private bool HandleKeyEvent(KeyEventArgs e, KeySourceKind source)
	{
		return HandleKey(
			key: e.Key,
			control: e.KeyModifiers.HasFlag(KeyModifiers.Control),
			shift: e.KeyModifiers.HasFlag(KeyModifiers.Shift),
			alt: e.KeyModifiers.HasFlag(KeyModifiers.Alt),
			source
		);
	}
}
