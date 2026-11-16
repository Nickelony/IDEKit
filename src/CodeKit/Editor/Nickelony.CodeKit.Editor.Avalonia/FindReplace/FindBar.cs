using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.Theming.Avalonia;

namespace Nickelony.CodeKit.Editor.Avalonia.FindReplace;

public partial class FindBar : TemplatedControl
{
	/// <summary>Identifies the <see cref="IsReplaceVisible"/> styled property.</summary>
	public static readonly DirectProperty<FindBar, bool> IsReplaceVisibleProperty = AvaloniaProperty.RegisterDirect<FindBar, bool>(
		nameof(IsReplaceVisible),
		bar => bar.IsReplaceVisible
	);

	/// <summary>Identifies the <see cref="HasProblem"/> styled property.</summary>
	public static readonly DirectProperty<FindBar, bool> HasProblemProperty = AvaloniaProperty.RegisterDirect<FindBar, bool>(
		nameof(HasProblem),
		bar => bar.HasProblem
	);

	private bool _isReplaceVisible;
	private bool _hasProblem;

	static FindBar()
	{
		FocusableProperty.OverrideDefaultValue<FindBar>(false);

		IsReplaceVisibleProperty.Changed.AddClassHandler<FindBar>(static (bar, e) => bar.PseudoClasses.Set(":replace-visible", e.NewValue is true));
		HasProblemProperty.Changed.AddClassHandler<FindBar>(static (bar, e) => bar.PseudoClasses.Set(":has-problem", e.NewValue is true));
	}

	/// <summary>
	/// Whether the replace box and its buttons are shown; a WPF template triggers on it, and an Avalonia theme
	/// selects <c>:replace-visible</c>.
	/// </summary>
	public bool IsReplaceVisible => _isReplaceVisible;

	/// <summary>
	/// Whether the match counter reports a problem, such as no results or an invalid pattern; a template colors
	/// the counter for it.
	/// </summary>
	public bool HasProblem => _hasProblem;

	/// <inheritdoc/>
	protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
	{
		base.OnApplyTemplate(e);

		AttachParts(
			new PartSet
			{
				FindBox = e.NameScope.Find<TextBox>(FindInputPartName),
				ReplaceBox = e.NameScope.Find<TextBox>(ReplaceInputPartName),
				MatchCase = e.NameScope.Find<ToggleButton>(MatchCasePartName),
				MatchWholeWord = e.NameScope.Find<ToggleButton>(MatchWholeWordPartName),
				UseRegex = e.NameScope.Find<ToggleButton>(UseRegexPartName),
				PreserveCase = e.NameScope.Find<ToggleButton>(PreserveCasePartName),
				SelectionScope = e.NameScope.Find<ToggleButton>(SelectionScopePartName),
				ReplaceToggle = e.NameScope.Find<ToggleButton>(ReplaceTogglePartName),
				Summary = e.NameScope.Find<TextBlock>(SummaryPartName),
				Previous = e.NameScope.Find<Control>(PreviousPartName),
				Next = e.NameScope.Find<Control>(NextPartName),
				Close = e.NameScope.Find<Control>(ClosePartName),
				Replace = e.NameScope.Find<Control>(ReplacePartName),
				ReplaceAll = e.NameScope.Find<Control>(ReplaceAllPartName),
			}
		);
	}

	/// <inheritdoc/>
	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		MissingTemplateReporter.ReportIfMissing(this, EditorResourceKeys.ThemeUri);
	}

	private void SetReplaceVisible(bool isVisible) => SetAndRaise(IsReplaceVisibleProperty, ref _isReplaceVisible, isVisible);

	private void SetHasProblem(bool hasProblem) => SetAndRaise(HasProblemProperty, ref _hasProblem, hasProblem);

	// The counter is a live region that a text block of a template does not list to automation by default, and an empty counter says nothing, so
	// the block joins the content view only while it holds text.
	private void PublishSummaryToAutomation()
	{
		if (SummaryPart is null)
			return;

		AutomationProperties.SetLiveSetting(SummaryPart, AutomationLiveSetting.Polite);
		AutomationProperties.SetAccessibilityView(SummaryPart, string.IsNullOrEmpty(SummaryText) ? AccessibilityView.Raw : AccessibilityView.Content);
	}

	private void SetSummaryToolTip(string? toolTip)
	{
		if (SummaryPart is not null)
			ToolTip.SetTip(SummaryPart, toolTip);
	}

	// The tooltips name the keys that the bar handles, so they belong to the behavior and not to the template.
	private void DescribeParts(PartSet parts)
	{
		(Control? Part, string Name, string ToolTip)[] described =
		[
			(FindBoxPart, "Find", "Find"),
			(ReplaceBoxPart, "Replace with", "Replace"),
			(MatchCasePart, "Match case", "Match case (Alt+C)"),
			(_matchWholeWord, "Match whole word", "Match whole word (Alt+W)"),
			(_useRegex, "Use regular expression", "Use regular expression (Alt+R)"),
			(_preserveCase, "Preserve case", "Preserve case (Alt+P)"),
			(_selectionScope, "Find in selection", "Find in selection (Alt+L)"),
			(_replaceToggle, "Show replace", "Show replace"),
			(parts.Previous, "Previous match", "Previous match (Shift+Enter)"),
			(parts.Next, "Next match", "Next match (Enter)"),
			(parts.Close, "Close", "Close (Esc)"),
			(parts.Replace, "Replace", "Replace (Enter)"),
			(parts.ReplaceAll, "Replace all", "Replace all (Ctrl+Alt+Enter)"),
		];

		// A part shows a glyph or a short word, so the name that assistive technology reads is the label of the part, and the tooltip adds the key.
		foreach ((Control? part, string name, string toolTip) in described)
		{
			if (part is null)
				continue;

			AutomationProperties.SetName(part, name);
			ToolTip.SetTip(part, toolTip);
		}
	}

	// Avalonia raises TextChanged later than it sets the text, so the bar follows the property instead.
	private void SubscribeText(TextBox? box, Action edited)
	{
		if (box is null)
			return;

		void Handler(object? sender, AvaloniaPropertyChangedEventArgs e)
		{
			if (e.Property == TextBox.TextProperty)
				edited();
		}

		box.PropertyChanged += Handler;
		_partSubscriptions.Add(new ActionSubscription(() => box.PropertyChanged -= Handler));
	}

	private void SubscribeClick(Control? part, Action clicked)
	{
		if (part is not Button button)
			return;

		void Handler(object? sender, RoutedEventArgs e) => clicked();

		button.Click += Handler;
		_partSubscriptions.Add(new ActionSubscription(() => button.Click -= Handler));
	}

	private void SubscribeToggle(ToggleButton? toggle, Action toggled)
	{
		if (toggle is null)
			return;

		void Handler(object? sender, RoutedEventArgs e) => toggled();

		toggle.IsCheckedChanged += Handler;
		_partSubscriptions.Add(new ActionSubscription(() => toggle.IsCheckedChanged -= Handler));
	}

	private void ShowBar(bool isShown)
	{
		IsVisible = isShown;

		// An invisible control may not have its template yet. Applying it now gives the boxes a place to take the focus.
		if (isShown)
			ApplyTemplate();
	}

	private static void PostRefresh(Action refresh) => Dispatcher.UIThread.Post(refresh, DispatcherPriority.Background);

	private void AttachKeyHandlers()
	{
		AddHandler(
			KeyDownEvent,

			(_, e) =>
				e.Handled |= HandleKeyEvent(e, ReplaceBoxPart?.IsKeyboardFocusWithin == true ? KeySourceKind.ReplaceBox : KeySourceKind.FindBox),

			RoutingStrategies.Tunnel
		);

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

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new FindBarAutomationPeer(this);

	private sealed class FindBarAutomationPeer(FindBar owner) : ControlAutomationPeer(owner)
	{
		protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

		protected override string GetClassNameCore() => nameof(FindBar);

		protected override string? GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : AutomationName;
	}
}
