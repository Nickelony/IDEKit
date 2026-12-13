using System.Collections.Specialized;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Nickelony.CodeKit.Editor.FindReplace;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.Theming.Avalonia;
using ShapePath = Avalonia.Controls.Shapes.Path;

namespace Nickelony.CodeKit.Editor.Avalonia.FindReplace;

public sealed partial class FindBar : TemplatedControl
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

	/// <summary>Identifies the <see cref="StepsBackward"/> styled property.</summary>
	public static readonly DirectProperty<FindBar, bool> StepsBackwardProperty = AvaloniaProperty.RegisterDirect<FindBar, bool>(
		nameof(StepsBackward),
		bar => bar.StepsBackward
	);

	/// <summary>Identifies the <see cref="Labels"/> styled property.</summary>
	public static readonly StyledProperty<FindBarLabels> LabelsProperty = AvaloniaProperty.Register<FindBar, FindBarLabels>(
		nameof(Labels),
		FindBarLabels.Default,
		validate: static value => value is not null
	);

	private const string FocusVisiblePseudoClass = ":focus-visible";

	private const string SplitFocusVisiblePseudoClass = ":split-focus-visible";

	private bool _isReplaceVisible;
	private bool _hasProblem;
	private bool _stepsBackward;

	static FindBar()
	{
		FocusableProperty.OverrideDefaultValue<FindBar>(false);

		LabelsProperty.Changed.AddClassHandler<FindBar>(static (bar, _) => bar.HandleLabelsChanged());

		IsReplaceVisibleProperty.Changed.AddClassHandler<FindBar>(static (bar, e) => bar.PseudoClasses.Set(":replace-visible", e.NewValue is true));
		HasProblemProperty.Changed.AddClassHandler<FindBar>(static (bar, e) => bar.PseudoClasses.Set(":has-problem", e.NewValue is true));
		StepsBackwardProperty.Changed.AddClassHandler<FindBar>(static (bar, e) => bar.PseudoClasses.Set(":steps-backward", e.NewValue is true));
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

	/// <summary>
	/// Whether the find next button steps to the previous match, because the last step of the bar went backward; a WPF template triggers on it,
	/// and an Avalonia theme selects <c>:steps-backward</c>.
	/// </summary>
	public bool StepsBackward => _stepsBackward;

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

				ReplaceToggle = e.NameScope.Find<ToggleButton>(ReplaceTogglePartName),
				Summary = e.NameScope.Find<TextBlock>(SummaryPartName),

				Next = e.NameScope.Find<Control>(NextPartName),
				NextMenu = e.NameScope.Find<Control>(NextMenuPartName),
				Close = e.NameScope.Find<Control>(ClosePartName),
				ClearFind = e.NameScope.Find<Control>(ClearFindPartName),
				FindHistoryButton = e.NameScope.Find<Control>(FindHistoryPartName),
				ReplaceHistoryButton = e.NameScope.Find<Control>(ReplaceHistoryPartName),
				Replace = e.NameScope.Find<Control>(ReplacePartName),
				ReplaceAll = e.NameScope.Find<Control>(ReplaceAllPartName),
				Scope = e.NameScope.Find<ComboBox>(ScopePartName),
				ResizeGrip = e.NameScope.Find<Control>(ResizeGripPartName),
			}
		);

		TrackSplitFocus(e.NameScope.Find<Control>(NextPartName), e.NameScope.Find<Control>(NextMenuPartName));
	}

	/// <inheritdoc/>
	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);

		// The theme of the tree is known now, so the minimum width is the one that the theme sets.
		ApplyWidth();

		MissingTemplateReporter.ReportIfMissing(this, EditorResourceKeys.ThemeUri);
	}

	private void SetReplaceVisible(bool isVisible) => SetAndRaise(IsReplaceVisibleProperty, ref _isReplaceVisible, isVisible);

	private void SetHasProblem(bool hasProblem) => SetAndRaise(HasProblemProperty, ref _hasProblem, hasProblem);

	private void SetStepsBackward(bool stepsBackward) => SetAndRaise(StepsBackwardProperty, ref _stepsBackward, stepsBackward);

	// The counter is a live region that a text block of a template does not list to automation by default, and an empty counter says nothing, so
	// the block joins the content view only while it holds text.
	private void PublishSummaryToAutomation(bool announce)
	{
		if (SummaryPart is null)
			return;

		AutomationProperties.SetLiveSetting(SummaryPart, announce ? AutomationLiveSetting.Polite : AutomationLiveSetting.Off);
		AutomationProperties.SetAccessibilityView(SummaryPart, string.IsNullOrEmpty(SummaryText) ? AccessibilityView.Raw : AccessibilityView.Content);
	}

	private void SetSummaryToolTip(string? toolTip)
	{
		if (SummaryPart is not null)
			ToolTip.SetTip(SummaryPart, toolTip);
	}

	// The placeholder is also the help text of the box, which is how assistive technology reads the text of an empty box.
	private static void SetPlaceholderText(TextBox box, string text)
	{
		box.Watermark = text;
		AutomationProperties.SetHelpText(box, text);
	}

	// The keyboard focus of either half of the split button colors the one frame around both, so the bar mirrors the :focus-visible of a half, which a
	// click leaves unset, into a pseudo-class of its own that a selector can reach the frame by.
	private void TrackSplitFocus(Control? next, Control? nextMenu)
	{
		Control[] halves = [.. new[] { next, nextMenu }.OfType<Control>()];

		void Update() => PseudoClasses.Set(SplitFocusVisiblePseudoClass, halves.Any(half => half.Classes.Contains(FocusVisiblePseudoClass)));

		void Changed(object? sender, NotifyCollectionChangedEventArgs e) => Update();

		foreach (Control half in halves)
			half.Classes.CollectionChanged += Changed;

		_partSubscriptions.Add(
			new ActionSubscription(() =>
			{
				foreach (Control half in halves)
					half.Classes.CollectionChanged -= Changed;

				PseudoClasses.Set(SplitFocusVisiblePseudoClass, false);
			})
		);

		Update();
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

	partial void AttachEngine()
	{
		_editor.SizeChanged += (_, _) => ApplyWidth();

		_editor.PropertyChanged += (_, e) =>
		{
			if (e.Property == AvaloniaEdit.TextEditor.IsReadOnlyProperty)
				ShowReplaceRow(IsReplaceVisible);
		};

		ApplyWidth();
	}

	private partial double ReadEditorWidth() => _editor.Bounds.Width;

	private partial double ReadHorizontalMargin() => Margin.Left + Margin.Right;

	// A drag of the grip reports its distance from the grip as it stands now, so the width of the last layout is what the distance applies to.
	private partial double ReadBarWidth() => Bounds.Width;

	private partial double ReadMinBarWidth()
		=> this.TryFindResource(EditorResourceKeys.FindBarMinWidth, ActualThemeVariant, out object? found) && found is double width ? width : DefaultMinBarWidth;

	private partial void ApplyBarWidth(double min, double max, double width)
	{
		MinWidth = min;
		MaxWidth = max;
		Width = width;
	}

	// The grip sits at the bottom left corner of a bar that hugs the right edge of the editor, so a drag to the left makes the bar wider.
	private partial void AttachGrip(Control? grip)
	{
		if (grip is not Thumb thumb)
			return;

		void Dragged(object? sender, VectorEventArgs e) => DragWidth(e.Vector.X);

		void Completed(object? sender, VectorEventArgs e) => RaiseResizeCompleted();

		thumb.DragDelta += Dragged;
		thumb.DragCompleted += Completed;

		_partSubscriptions.Add(
			new ActionSubscription(() =>
			{
				thumb.DragDelta -= Dragged;
				thumb.DragCompleted -= Completed;
			})
		);
	}

	// The recent texts of a box open under it as a menu, and a choice goes into the box as the user's own edit.
	partial void ShowHistory(bool replace)
	{
		FindHistory history = replace ? ReplaceHistory : FindHistory;
		TextBox? box = replace ? ReplaceBoxPart : FindBoxPart;

		if (box is null || history.Items.Count == 0 || !box.IsEffectivelyVisible)
			return;

		var menu = new ContextMenu { MinWidth = box.Bounds.Width };

		foreach (string text in history.Items)
		{
			var item = new MenuItem
			{
				Header = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = Math.Max(box.Bounds.Width, 120.0) },
			};

			ToolTip.SetTip(item, text);

			item.Click += (_, _) => TakeHistoryText(replace, text);
			menu.Items.Add(item);
		}

		OpenMenu(menu, box);
	}

	// The menu of the split button: find next, find previous and find all, each with its key.
	partial void ShowNextMenu()
	{
		if (_parts?.Next is not { } anchor)
			return;

		FindBarLabels labels = Labels;
		var menu = new ContextMenu();

		menu.Items.Add(CreateMenuItem(labels.NextName, labels.NextKeyText, EditorResourceKeys.FindBarNextIconGeometry, CanStep, () => RunFromInput(FindNextAsync())));
		menu.Items.Add(CreateMenuItem(labels.PreviousName, labels.PreviousKeyText, EditorResourceKeys.FindBarPreviousIconGeometry, CanStep, () => RunFromInput(FindPreviousAsync())));
		menu.Items.Add(CreateMenuItem(labels.FindAllName, labels.FindAllKeyText, EditorResourceKeys.FindBarFindAllIconGeometry, CanFindAll, () => RunFromInput(FindAllAsync())));

		OpenMenu(menu, anchor);
	}

	private MenuItem CreateMenuItem(string name, string key, string iconKey, bool isEnabled, Action invoke)
	{
		// The key is a text of the host's labels and need not read as a key gesture, so the item shows it as text beside the name, where WPF shows its gesture text.
		var header = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)] };
		var keyText = new TextBlock { Text = key, Margin = new Thickness(24.0, 0.0, 0.0, 0.0), Opacity = 0.7 };

		Grid.SetColumn(keyText, 1);

		header.Children.Add(new TextBlock { Text = name });
		header.Children.Add(keyText);

		var item = new MenuItem { Header = header, IsEnabled = isEnabled };

		// The icon is a stroke in the foreground of its item, like the icons of the buttons, so a theme that maps the key recolors it too.
		if (this.TryFindResource(iconKey, ActualThemeVariant, out object? found) && found is Geometry geometry)
		{
			var icon = new ShapePath
			{
				Data = geometry,
				Width = 16.0,
				Height = 16.0,
				Stretch = Stretch.None,
				StrokeThickness = 1.2,
				StrokeLineCap = PenLineCap.Round,
				StrokeJoin = PenLineJoin.Round,
				IsHitTestVisible = false,
			};

			icon.Bind(ShapePath.StrokeProperty, item.GetObservable(TemplatedControl.ForegroundProperty));
			item.Icon = icon;
		}

		AutomationProperties.SetName(item, name);

		item.Click += (_, _) => invoke();

		return item;
	}

	// The menu that the bar opened last, which a test reads.
	internal ContextMenu? ActiveMenu { get; private set; }

	// The keyboard enters the menu on its first item, and closing it returns the focus to where it was.
	private void OpenMenu(ContextMenu menu, Control anchor)
	{
		ActiveMenu = menu;

		menu.Opened += (_, _) => Dispatcher.UIThread.Post(
			() => menu.Items.OfType<MenuItem>().FirstOrDefault(static item => item.IsEnabled)?.Focus(),
			DispatcherPriority.Input
		);

		menu.Open(anchor);
	}

	private void SubscribeSelection(ComboBox? box, Action chosen)
	{
		if (box is null)
			return;

		void Handler(object? sender, SelectionChangedEventArgs e) => chosen();

		box.SelectionChanged += Handler;
		_partSubscriptions.Add(new ActionSubscription(() => box.SelectionChanged -= Handler));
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
