using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;

namespace Nickelony.CodeKit.Editor.Wpf.FindReplace;

public partial class FindBar : Control
{
	/// <summary>
	/// Identifies the <see cref="CornerRadius"/> dependency property, which is the one of <see cref="Border"/>.
	/// </summary>
	public static readonly DependencyProperty CornerRadiusProperty = Border.CornerRadiusProperty.AddOwner(typeof(FindBar));

	private static readonly DependencyPropertyKey s_isReplaceVisiblePropertyKey = DependencyProperty.RegisterReadOnly(
		name: nameof(IsReplaceVisible),
		propertyType: typeof(bool),
		ownerType: typeof(FindBar),
		typeMetadata: new FrameworkPropertyMetadata(false)
	);

	private static readonly DependencyPropertyKey s_hasProblemPropertyKey = DependencyProperty.RegisterReadOnly(
		name: nameof(HasProblem),
		propertyType: typeof(bool),
		ownerType: typeof(FindBar),
		typeMetadata: new FrameworkPropertyMetadata(false)
	);

	/// <summary>Identifies the <see cref="IsReplaceVisible"/> dependency property.</summary>
	public static readonly DependencyProperty IsReplaceVisibleProperty = s_isReplaceVisiblePropertyKey.DependencyProperty;

	/// <summary>Identifies the <see cref="HasProblem"/> dependency property.</summary>
	public static readonly DependencyProperty HasProblemProperty = s_hasProblemPropertyKey.DependencyProperty;

	static FindBar()
	{
		DefaultStyleKeyProperty.OverrideMetadata(typeof(FindBar), new FrameworkPropertyMetadata(typeof(FindBar)));
		FocusableProperty.OverrideMetadata(typeof(FindBar), new FrameworkPropertyMetadata(false));
	}

	/// <summary>
	/// The corner radius of the bar, which the default theme reads
	/// from <see cref="EditorResourceKeys.FindBarCornerRadius"/>.
	/// </summary>
	public CornerRadius CornerRadius
	{
		get => (CornerRadius)GetValue(CornerRadiusProperty);
		set => SetValue(CornerRadiusProperty, value);
	}

	/// <summary>
	/// Whether the replace box and its buttons are shown; a WPF template triggers on it, and an Avalonia theme
	/// selects <c>:replace-visible</c>.
	/// </summary>
	public bool IsReplaceVisible => (bool)GetValue(IsReplaceVisibleProperty);

	/// <summary>
	/// Whether the match counter reports a problem, such as no results or an invalid pattern; a template colors
	/// the counter for it.
	/// </summary>
	public bool HasProblem => (bool)GetValue(HasProblemProperty);

	/// <inheritdoc/>
	public override void OnApplyTemplate()
	{
		base.OnApplyTemplate();

		AttachParts(
			new PartSet
			{
				FindBox = GetTemplateChild(FindInputPartName) as TextBox,
				ReplaceBox = GetTemplateChild(ReplaceInputPartName) as TextBox,
				MatchCase = GetTemplateChild(MatchCasePartName) as ToggleButton,
				MatchWholeWord = GetTemplateChild(MatchWholeWordPartName) as ToggleButton,
				UseRegex = GetTemplateChild(UseRegexPartName) as ToggleButton,
				PreserveCase = GetTemplateChild(PreserveCasePartName) as ToggleButton,
				SelectionScope = GetTemplateChild(SelectionScopePartName) as ToggleButton,
				ReplaceToggle = GetTemplateChild(ReplaceTogglePartName) as ToggleButton,
				Summary = GetTemplateChild(SummaryPartName) as TextBlock,
				Previous = GetTemplateChild(PreviousPartName) as Control,
				Next = GetTemplateChild(NextPartName) as Control,
				Close = GetTemplateChild(ClosePartName) as Control,
				Replace = GetTemplateChild(ReplacePartName) as Control,
				ReplaceAll = GetTemplateChild(ReplaceAllPartName) as Control,
			}
		);
	}

	private void SetReplaceVisible(bool isVisible) => SetValue(s_isReplaceVisiblePropertyKey, isVisible);

	private void SetHasProblem(bool hasProblem) => SetValue(s_hasProblemPropertyKey, hasProblem);

	// The counter is a live region, so a screen reader announces "3 of 7" when a search or a step changes it. A WPF live region
	// announces a change only when its peer raises the event, and the peer can raise it once a client has asked for it. The
	// default template's counter joins the control and content views by its own peer while it holds text.
	private void PublishSummaryToAutomation()
	{
		if (SummaryPart is null)
			return;

		AutomationProperties.SetLiveSetting(SummaryPart, AutomationLiveSetting.Polite);

		if (!string.IsNullOrEmpty(SummaryText))
			UIElementAutomationPeer.FromElement(SummaryPart)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
	}

	private void SetSummaryToolTip(string? toolTip)
	{
		if (SummaryPart is not null)
			SummaryPart.ToolTip = toolTip;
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
			part.ToolTip = toolTip;
		}
	}

	private void SubscribeText(TextBox? box, Action edited)
	{
		if (box is null)
			return;

		TextChangedEventHandler handler = (_, _) => edited();

		box.TextChanged += handler;
		_partSubscriptions.Add(new ActionSubscription(() => box.TextChanged -= handler));
	}

	private void SubscribeClick(Control? part, Action clicked)
	{
		if (part is not ButtonBase button)
			return;

		RoutedEventHandler handler = (_, _) => clicked();

		button.Click += handler;
		_partSubscriptions.Add(new ActionSubscription(() => button.Click -= handler));
	}

	private void SubscribeToggle(ToggleButton? toggle, Action toggled)
	{
		if (toggle is null)
			return;

		RoutedEventHandler handler = (_, _) => toggled();

		toggle.Checked += handler;
		toggle.Unchecked += handler;

		_partSubscriptions.Add(
			new ActionSubscription(() =>
			{
				toggle.Checked -= handler;
				toggle.Unchecked -= handler;
			})
		);
	}

	private void ShowBar(bool isShown)
	{
		Visibility = isShown ? Visibility.Visible : Visibility.Collapsed;

		// A control that is collapsed is never measured, so its template waits for the first measure. Applying it now gives the boxes a place to take the focus.
		if (isShown)
			ApplyTemplate();
	}

	private void PostRefresh(Action refresh) => Dispatcher.BeginInvoke(DispatcherPriority.Background, refresh);

	private void AttachKeyHandlers()
	{
		PreviewKeyDown += (_, e) =>
			e.Handled |= HandleKeyEvent(e, ReplaceBoxPart?.IsKeyboardFocusWithin == true ? KeySourceKind.ReplaceBox : KeySourceKind.FindBox);

		_editor.TextArea.PreviewKeyDown += (_, e) => e.Handled |= HandleKeyEvent(e, KeySourceKind.Editor);
	}

	private bool HandleKeyEvent(KeyEventArgs e, KeySourceKind source)
	{
		Key key = e.Key == Key.System ? e.SystemKey : e.Key;
		ModifierKeys modifiers = Keyboard.Modifiers;

		return HandleKey(
			key,
			control: modifiers.HasFlag(ModifierKeys.Control),
			shift: modifiers.HasFlag(ModifierKeys.Shift),
			alt: modifiers.HasFlag(ModifierKeys.Alt),
			source
		);
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new FindBarAutomationPeer(this);

	private sealed class FindBarAutomationPeer(FindBar owner) : FrameworkElementAutomationPeer(owner)
	{
		protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

		protected override string GetClassNameCore() => nameof(FindBar);

		protected override string GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : AutomationName;
	}
}
