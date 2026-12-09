using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Nickelony.CodeKit.Editor.FindReplace;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;

namespace Nickelony.CodeKit.Editor.Wpf.FindReplace;

public sealed partial class FindBar : Control
{
	/// <summary>
	/// Identifies the <see cref="CornerRadius"/> dependency property, which is the one of <see cref="Border"/>.
	/// </summary>
	public static readonly DependencyProperty CornerRadiusProperty = Border.CornerRadiusProperty.AddOwner(typeof(FindBar));

	/// <summary>Identifies the <see cref="Labels"/> dependency property.</summary>
	public static readonly DependencyProperty LabelsProperty = DependencyProperty.Register(
		name: nameof(Labels),
		propertyType: typeof(FindBarLabels),
		ownerType: typeof(FindBar),
		typeMetadata: new FrameworkPropertyMetadata(FindBarLabels.Default, static (bar, _) => ((FindBar)bar).HandleLabelsChanged()),
		validateValueCallback: static value => value is not null
	);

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

	private static readonly DependencyPropertyKey s_stepsBackwardPropertyKey = DependencyProperty.RegisterReadOnly(
		name: nameof(StepsBackward),
		propertyType: typeof(bool),
		ownerType: typeof(FindBar),
		typeMetadata: new FrameworkPropertyMetadata(false)
	);

	/// <summary>Identifies the <see cref="IsReplaceVisible"/> dependency property.</summary>
	public static readonly DependencyProperty IsReplaceVisibleProperty = s_isReplaceVisiblePropertyKey.DependencyProperty;

	/// <summary>Identifies the <see cref="HasProblem"/> dependency property.</summary>
	public static readonly DependencyProperty HasProblemProperty = s_hasProblemPropertyKey.DependencyProperty;

	/// <summary>Identifies the <see cref="StepsBackward"/> dependency property.</summary>
	public static readonly DependencyProperty StepsBackwardProperty = s_stepsBackwardPropertyKey.DependencyProperty;

	/// <summary>
	/// Identifies the <c>ShowsFocusBorder</c> attached property, which a button of the bar holds while it has the keyboard focus
	/// and the focus came from the keyboard, the way the <c>:focus-visible</c> pseudo-class of Avalonia selects it.
	/// </summary>
	internal static readonly DependencyProperty ShowsFocusBorderProperty = DependencyProperty.RegisterAttached(
		name: "ShowsFocusBorder",
		propertyType: typeof(bool),
		ownerType: typeof(FindBar),
		defaultMetadata: new PropertyMetadata(false)
	);

	/// <summary>
	/// Identifies the <c>Placeholder</c> attached property, which a box of the bar holds as the text that its template shows
	/// while the box is empty, the way <c>Watermark</c> of Avalonia is.
	/// </summary>
	public static readonly DependencyProperty PlaceholderProperty = DependencyProperty.RegisterAttached(
		name: "Placeholder",
		propertyType: typeof(string),
		ownerType: typeof(FindBar),
		defaultMetadata: new PropertyMetadata(string.Empty)
	);

	static FindBar()
	{
		DefaultStyleKeyProperty.OverrideMetadata(typeof(FindBar), new FrameworkPropertyMetadata(typeof(FindBar)));
		FocusableProperty.OverrideMetadata(typeof(FindBar), new FrameworkPropertyMetadata(false));

		EventManager.RegisterClassHandler(typeof(FindBar), Keyboard.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(HandleGotKeyboardFocus));
		EventManager.RegisterClassHandler(typeof(FindBar), Keyboard.LostKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(HandleLostKeyboardFocus));
	}

	/// <summary>Gets the text that a box of the bar shows while it is empty.</summary>
	/// <param name="element">The box.</param>
	/// <returns>The placeholder; empty when the bar set none.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="element"/> is <see langword="null"/>.</exception>
	public static string GetPlaceholder(DependencyObject element)
	{
		ArgumentNullException.ThrowIfNull(element);

		return (string)element.GetValue(PlaceholderProperty);
	}

	/// <summary>Sets the text that a box of the bar shows while it is empty.</summary>
	/// <param name="element">The box.</param>
	/// <param name="value">The placeholder.</param>
	/// <exception cref="ArgumentNullException"><paramref name="element"/> is <see langword="null"/>.</exception>
	public static void SetPlaceholder(DependencyObject element, string value)
	{
		ArgumentNullException.ThrowIfNull(element);

		element.SetValue(PlaceholderProperty, value);
	}

	internal static bool GetShowsFocusBorder(DependencyObject element) => (bool)element.GetValue(ShowsFocusBorderProperty);

	internal static void SetShowsFocusBorder(DependencyObject element, bool value) => element.SetValue(ShowsFocusBorderProperty, value);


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
	/// The names, tooltips and counter texts of the bar, and the reasons of its controller;
	/// defaults to <see cref="FindBarLabels.Default"/>.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// A change applies to the bar at once.
	/// </remarks>
	public FindBarLabels Labels
	{
		get => (FindBarLabels)GetValue(LabelsProperty);
		set => SetValue(LabelsProperty, value);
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

	/// <summary>
	/// Whether the find next button steps to the previous match, because the last step of the bar went backward; a WPF template triggers on it,
	/// and an Avalonia theme selects <c>:steps-backward</c>.
	/// </summary>
	public bool StepsBackward => (bool)GetValue(StepsBackwardProperty);

	// A button shows its focus border only when the keyboard moved the focus to it, so a click leaves no border behind, as in Avalonia.
	private static void HandleGotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
	{
		if (e.NewFocus is ButtonBase button)
			SetShowsFocusBorder(button, ShowsFocusBorderAfter(InputManager.Current.MostRecentInputDevice));
	}

	// The focus that the keyboard moved shows the border. A click or a touch does not, and neither does a focus before any input.
	internal static bool ShowsFocusBorderAfter(InputDevice? recentDevice) => recentDevice is KeyboardDevice;

	private static void HandleLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
	{
		if (e.OldFocus is ButtonBase button)
			SetShowsFocusBorder(button, false);
	}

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
				ReplaceToggle = GetTemplateChild(ReplaceTogglePartName) as ToggleButton,
				Summary = GetTemplateChild(SummaryPartName) as TextBlock,
				Next = GetTemplateChild(NextPartName) as Control,
				NextMenu = GetTemplateChild(NextMenuPartName) as Control,
				Close = GetTemplateChild(ClosePartName) as Control,
				ClearFind = GetTemplateChild(ClearFindPartName) as Control,
				FindHistoryButton = GetTemplateChild(FindHistoryPartName) as Control,
				ReplaceHistoryButton = GetTemplateChild(ReplaceHistoryPartName) as Control,
				Replace = GetTemplateChild(ReplacePartName) as Control,
				ReplaceAll = GetTemplateChild(ReplaceAllPartName) as Control,
				Scope = GetTemplateChild(ScopePartName) as ComboBox,
				ResizeGrip = GetTemplateChild(ResizeGripPartName) as Control,
			}
		);
	}

	partial void AttachEngine()
	{
		_editor.SizeChanged += (_, _) => ApplyWidth();

		ApplyWidth();
	}

	private partial double ReadEditorWidth() => _editor.ActualWidth;

	private partial double ReadHorizontalMargin() => Margin.Left + Margin.Right;

	private partial double ReadBarWidth() => Width;

	private partial double ReadMinBarWidth() => TryFindResource(EditorResourceKeys.FindBarMinWidth) is double width ? width : DefaultMinBarWidth;

	private partial void ApplyBarWidth(double min, double max, double width)
	{
		MinWidth = min;
		MaxWidth = max;
		Width = width;
	}

	private partial void AttachGrip(Control? grip)
	{
		if (grip is not Thumb thumb)
			return;

		DragDeltaEventHandler dragged = (_, e) => DragWidth(e.HorizontalChange);
		DragCompletedEventHandler completed = (_, _) => RaiseResizeCompleted();

		thumb.DragDelta += dragged;
		thumb.DragCompleted += completed;

		_partSubscriptions.Add(
			new ActionSubscription(() =>
			{
				thumb.DragDelta -= dragged;
				thumb.DragCompleted -= completed;
			})
		);
	}

	private void SubscribeSelection(ComboBox? box, Action chosen)
	{
		if (box is null)
			return;

		SelectionChangedEventHandler handler = (_, _) => chosen();

		box.SelectionChanged += handler;
		_partSubscriptions.Add(new ActionSubscription(() => box.SelectionChanged -= handler));
	}

	// The recent texts of a box open under it as a menu, and a choice goes into the box as the user's own edit.
	partial void ShowHistory(bool replace)
	{
		FindHistory history = replace ? ReplaceHistory : FindHistory;
		TextBox? box = replace ? ReplaceBoxPart : FindBoxPart;

		if (box is null || history.Items.Count == 0 || !box.IsVisible)
			return;

		var menu = new ContextMenu { PlacementTarget = box, Placement = PlacementMode.Bottom, MinWidth = box.ActualWidth };

		foreach (string text in history.Items)
		{
			var item = new MenuItem
			{
				Header = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = Math.Max(box.ActualWidth, 120.0) },
				ToolTip = text,
			};

			item.Click += (_, _) => TakeHistoryText(replace, text);
			menu.Items.Add(item);
		}

		OpenMenu(menu);
	}

	// The menu of the split button: find next, find previous and find all, each with its key.
	partial void ShowNextMenu()
	{
		if (_parts?.Next is not { } anchor)
			return;

		FindBarLabels labels = Labels;
		var menu = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom };

		menu.Items.Add(CreateMenuItem(labels.NextName, labels.NextKeyText, EditorResourceKeys.FindBarNextIconGeometry, CanStep, () => RunFromInput(FindNextAsync())));
		menu.Items.Add(CreateMenuItem(labels.PreviousName, labels.PreviousKeyText, EditorResourceKeys.FindBarPreviousIconGeometry, CanStep, () => RunFromInput(FindPreviousAsync())));
		menu.Items.Add(CreateMenuItem(labels.FindAllName, labels.FindAllKeyText, EditorResourceKeys.FindBarFindAllIconGeometry, CanFindAll, () => RunFromInput(FindAllAsync())));

		OpenMenu(menu);
	}

	private MenuItem CreateMenuItem(string name, string key, ResourceKey iconKey, bool isEnabled, Action invoke)
	{
		// A header that holds an underscore would make an access key of it.
		var item = new MenuItem { Header = name.Replace("_", "__", StringComparison.Ordinal), InputGestureText = key, IsEnabled = isEnabled };

		// The icon is a stroke in the foreground of its item, like the icons of the buttons, so a theme that maps the key recolors it too.
		if (TryFindResource(iconKey) is Geometry geometry)
		{
			var icon = new Path
			{
				Data = geometry,
				Width = 16.0,
				Height = 16.0,
				Stretch = Stretch.None,
				StrokeThickness = 1.2,
				StrokeStartLineCap = PenLineCap.Round,
				StrokeEndLineCap = PenLineCap.Round,
				StrokeLineJoin = PenLineJoin.Round,
				IsHitTestVisible = false,
			};

			icon.SetBinding(Shape.StrokeProperty, new Binding(nameof(MenuItem.Foreground)) { Source = item });
			item.Icon = icon;
		}

		item.Click += (_, _) => invoke();

		return item;
	}

	// The menu that the bar opened last, which a test reads.
	internal ContextMenu? ActiveMenu { get; private set; }

	// The keyboard enters the menu on its first item, and closing it returns the focus to where it was.
	private void OpenMenu(ContextMenu menu)
	{
		ActiveMenu = menu;
		menu.Opened += (_, _) => menu.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => (menu.Items.OfType<MenuItem>().FirstOrDefault(static item => item.IsEnabled))?.Focus());
		menu.IsOpen = true;
	}

	private void SetReplaceVisible(bool isVisible) => SetValue(s_isReplaceVisiblePropertyKey, isVisible);

	private void SetHasProblem(bool hasProblem) => SetValue(s_hasProblemPropertyKey, hasProblem);

	private void SetStepsBackward(bool stepsBackward) => SetValue(s_stepsBackwardPropertyKey, stepsBackward);

	// The counter is a live region, so a screen reader announces "3 of 7" when a search or a step changes it. A WPF live region
	// announces a change only when its peer raises the event, which the peer can do once a client has asked.

	// The default template's counter joins the control and content views by its own peer while it holds text.
	private void PublishSummaryToAutomation(bool announce)
	{
		if (SummaryPart is null)
			return;

		AutomationProperties.SetLiveSetting(SummaryPart, announce ? AutomationLiveSetting.Polite : AutomationLiveSetting.Off);
	}

	// The event follows the text, because a client reads the new name once it gets the event.
	partial void RaiseSummaryChanged(bool announce)
	{
		if (SummaryPart is null)
			return;

		if (announce && !string.IsNullOrEmpty(SummaryText))
			UIElementAutomationPeer.FromElement(SummaryPart)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
	}

	private void SetSummaryToolTip(string? toolTip)
	{
		if (SummaryPart is not null)
			SummaryPart.ToolTip = toolTip;
	}

	// A hidden or disabled control takes no focus, and a control of the template that holds the keyboard focus within it counts as the one that has it.
	private static bool CanTakeFocus(Control part) => part.IsVisible && part.IsEnabled && part.Focusable;

	private static bool HasFocusWithin(Control part) => part.IsKeyboardFocusWithin;

	// The placeholder is also the help text of the box, which is how assistive technology reads the text of an empty box.
	private static void SetPlaceholderText(TextBox box, string text)
	{
		SetPlaceholder(box, text);
		AutomationProperties.SetHelpText(box, text);
	}

	private static bool TakeFocus(Control target) => target.Focus();

	private static void SetPartDescription(Control part, string name, string tooltip)
	{
		AutomationProperties.SetName(part, name);
		part.ToolTip = tooltip;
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
			e.Handled |= HandleKeyEvent(e, SourceOfBarKey());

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

		protected override string GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : owner.Labels.AutomationName;
	}
}
