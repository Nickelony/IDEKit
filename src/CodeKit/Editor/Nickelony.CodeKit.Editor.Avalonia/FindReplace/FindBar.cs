using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Nickelony.CodeKit.Editor.FindReplace;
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

	/// <summary>Identifies the <see cref="Labels"/> styled property.</summary>
	public static readonly StyledProperty<FindBarLabels> LabelsProperty = AvaloniaProperty.Register<FindBar, FindBarLabels>(
		nameof(Labels),
		FindBarLabels.Default,
		validate: static value => value is not null
	);

	private bool _isReplaceVisible;
	private bool _hasProblem;

	static FindBar()
	{
		FocusableProperty.OverrideDefaultValue<FindBar>(false);

		LabelsProperty.Changed.AddClassHandler<FindBar>(static (bar, _) => bar.HandleLabelsChanged());

		IsReplaceVisibleProperty.Changed.AddClassHandler<FindBar>(static (bar, e) => bar.PseudoClasses.Set(":replace-visible", e.NewValue is true));
		HasProblemProperty.Changed.AddClassHandler<FindBar>(static (bar, e) => bar.PseudoClasses.Set(":has-problem", e.NewValue is true));
	}

	/// <summary>
	/// The names, tooltips and counter texts of the bar, and the reasons of its controller;
	/// defaults to <see cref="FindBarLabels.Default"/>.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// A change applies to the bar at once.
	/// </remarks>
	public FindBarLabels Labels
	{
		get => GetValue(LabelsProperty);
		set => SetValue(LabelsProperty, value);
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
	private void PublishSummaryToAutomation(bool announce)
	{
		if (SummaryPart is null)
			return;

		AutomationProperties.SetLiveSetting(SummaryPart, announce ? AutomationLiveSetting.Polite : AutomationLiveSetting.Off);
		AutomationProperties.SetAccessibilityView(SummaryPart, string.IsNullOrEmpty(SummaryText) ? AccessibilityView.Raw : AccessibilityView.Content);
	}

	// Avalonia raises the live region event itself, from the change of the name of the peer.
	private void RaiseSummaryChanged(bool announce) { }

	private void SetSummaryToolTip(string? toolTip)
	{
		if (SummaryPart is not null)
			ToolTip.SetTip(SummaryPart, toolTip);
	}

	// The placeholder is also the help text of the box, which is how assistive technology reads the text of an empty box.
	private static void ApplyPlaceholder(TextBox box, string text)
	{
		box.Watermark = text;
		AutomationProperties.SetHelpText(box, text);
	}

	// A focus by Tab marks the control for :focus-visible, which the focus border of the buttons selects, as the focus of the engine's own Tab does.
	private static bool TakeFocus(Control target) => target.Focus(NavigationMethod.Tab);

	// A hidden or disabled control takes no focus, and a control of the template that holds the keyboard focus within it counts as the one that has it.
	private static bool CanTakeFocus(Control part) => part.IsEffectivelyVisible && part.IsEffectivelyEnabled && part.Focusable;

	private static bool HasFocusWithin(Control part) => part.IsKeyboardFocusWithin;

	private static void SetPartDescription(Control part, string name, string tooltip)
	{
		AutomationProperties.SetName(part, name);
		ToolTip.SetTip(part, tooltip);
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

			(_, e) => e.Handled |= HandleKeyEvent(e, SourceOfBarKey()),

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

		protected override string? GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : owner.Labels.AutomationName;
	}
}
