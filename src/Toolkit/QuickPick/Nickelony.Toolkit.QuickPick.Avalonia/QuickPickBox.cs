using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Media;
using Nickelony.Toolkit.Theming.Avalonia;

namespace Nickelony.Toolkit.QuickPick.Avalonia;

/// <summary>The templated control of a quick pick: an input over a list of rows.</summary>
public sealed partial class QuickPickBox : TemplatedControl
{
	/// <summary>Identifies the <see cref="Rows"/> styled property.</summary>
	public static readonly StyledProperty<IReadOnlyList<QuickPickRowModel>?> RowsProperty = AvaloniaProperty.Register<
		QuickPickBox,
		IReadOnlyList<QuickPickRowModel>?
	>(nameof(Rows));

	/// <summary>Identifies the <see cref="Placeholder"/> styled property.</summary>
	public static readonly StyledProperty<string> PlaceholderProperty = AvaloniaProperty.Register<QuickPickBox, string>(
		nameof(Placeholder),
		string.Empty,
		validate: value => value is not null
	);

	/// <summary>Identifies the <see cref="ItemTemplate"/> styled property.</summary>
	public static readonly StyledProperty<IDataTemplate?> ItemTemplateProperty = AvaloniaProperty.Register<QuickPickBox, IDataTemplate?>(
		nameof(ItemTemplate)
	);

	/// <summary>Identifies the <see cref="MaxVisibleRows"/> styled property.</summary>
	public static readonly StyledProperty<int> MaxVisibleRowsProperty = AvaloniaProperty.Register<QuickPickBox, int>(
		nameof(MaxVisibleRows),
		10,
		validate: IsPositive
	);

	/// <summary>Identifies the <see cref="MinRowHeight"/> styled property.</summary>
	public static readonly StyledProperty<double> MinRowHeightProperty = AvaloniaProperty.Register<QuickPickBox, double>(
		nameof(MinRowHeight),
		24.0,
		validate: IsFinitePositive
	);

	/// <summary>Identifies the <see cref="TopOffset"/> styled property.</summary>
	public static readonly StyledProperty<double> TopOffsetProperty = AvaloniaProperty.Register<QuickPickBox, double>(
		nameof(TopOffset),
		12.0,
		validate: IsFiniteNonNegative
	);

	/// <summary>Identifies the <see cref="InputBackground"/> styled property.</summary>
	public static readonly StyledProperty<IBrush?> InputBackgroundProperty = AvaloniaProperty.Register<QuickPickBox, IBrush?>(
		nameof(InputBackground)
	);

	/// <summary>Identifies the <see cref="InputBorderBrush"/> styled property.</summary>
	public static readonly StyledProperty<IBrush?> InputBorderBrushProperty = AvaloniaProperty.Register<QuickPickBox, IBrush?>(
		nameof(InputBorderBrush)
	);

	/// <summary>Identifies the <see cref="InputForeground"/> styled property.</summary>
	public static readonly StyledProperty<IBrush?> InputForegroundProperty = AvaloniaProperty.Register<QuickPickBox, IBrush?>(
		nameof(InputForeground)
	);

	// The brushes that the template gives the input, which are the ones of the box until the host sets one for the input.
	internal static readonly DirectProperty<QuickPickBox, IBrush?> ActualInputBackgroundProperty = AvaloniaProperty.RegisterDirect<
		QuickPickBox,
		IBrush?
	>(nameof(ActualInputBackground), box => box._actualInputBackground);

	internal static readonly DirectProperty<QuickPickBox, IBrush?> ActualInputBorderBrushProperty = AvaloniaProperty.RegisterDirect<
		QuickPickBox,
		IBrush?
	>(nameof(ActualInputBorderBrush), box => box._actualInputBorderBrush);

	internal static readonly DirectProperty<QuickPickBox, IBrush?> ActualInputForegroundProperty = AvaloniaProperty.RegisterDirect<
		QuickPickBox,
		IBrush?
	>(nameof(ActualInputForeground), box => box._actualInputForeground);

	/// <summary>Identifies the <see cref="InputPadding"/> styled property.</summary>
	public static readonly StyledProperty<Thickness> InputPaddingProperty = AvaloniaProperty.Register<QuickPickBox, Thickness>(
		nameof(InputPadding),
		new Thickness(6.0, 4.0, 6.0, 4.0)
	);

	/// <summary>Identifies the <see cref="PlaceholderMargin"/> styled property.</summary>
	public static readonly StyledProperty<Thickness> PlaceholderMarginProperty = AvaloniaProperty.Register<QuickPickBox, Thickness>(
		nameof(PlaceholderMargin),
		new Thickness(9.0, 0.0, 0.0, 0.0)
	);

	/// <summary>Identifies the <see cref="IsBusy"/> styled property.</summary>
	public static readonly StyledProperty<bool> IsBusyProperty = AvaloniaProperty.Register<QuickPickBox, bool>(nameof(IsBusy));

	/// <summary>Identifies the <see cref="HasRows"/> direct property.</summary>
	public static readonly DirectProperty<QuickPickBox, bool> HasRowsProperty = AvaloniaProperty.RegisterDirect<QuickPickBox, bool>(
		nameof(HasRows),
		box => box.HasRows
	);

	/// <summary>Identifies the <see cref="HasText"/> direct property.</summary>
	public static readonly DirectProperty<QuickPickBox, bool> HasTextProperty = AvaloniaProperty.RegisterDirect<QuickPickBox, bool>(
		nameof(HasText),
		box => box.HasText
	);

	/// <summary>
	/// Identifies the <c>HighlightRuns</c> attached property, which a template sets on a text block to draw runs
	/// of text.
	/// </summary>
	public static readonly AttachedProperty<IReadOnlyList<(string Text, bool IsBold)>?> HighlightRunsProperty = AvaloniaProperty.RegisterAttached<
		QuickPickBox,
		TextBlock,
		IReadOnlyList<(string Text, bool IsBold)>?
	>("HighlightRuns");

	private bool _hasRows;
	private bool _hasText;
	private IBrush? _actualInputBackground;
	private IBrush? _actualInputBorderBrush;
	private IBrush? _actualInputForeground;

	static QuickPickBox()
	{
		RowsProperty.Changed.AddClassHandler<QuickPickBox>((box, _) => box.UpdateHasRows());
		MaxVisibleRowsProperty.Changed.AddClassHandler<QuickPickBox>((box, _) => box.UpdateListHeight());
		MinRowHeightProperty.Changed.AddClassHandler<QuickPickBox>((box, _) => box.UpdateListHeight());
		IsBusyProperty.Changed.AddClassHandler<QuickPickBox>((box, _) => box.PseudoClasses.Set(":busy", box.IsBusy));

		InputBackgroundProperty.Changed.AddClassHandler<QuickPickBox>((box, _) => box.UpdateActualInputBrushes());
		InputBorderBrushProperty.Changed.AddClassHandler<QuickPickBox>((box, _) => box.UpdateActualInputBrushes());
		InputForegroundProperty.Changed.AddClassHandler<QuickPickBox>((box, _) => box.UpdateActualInputBrushes());
		BackgroundProperty.Changed.AddClassHandler<QuickPickBox>((box, _) => box.UpdateActualInputBrushes());
		BorderBrushProperty.Changed.AddClassHandler<QuickPickBox>((box, _) => box.UpdateActualInputBrushes());
		ForegroundProperty.Changed.AddClassHandler<QuickPickBox>((box, _) => box.UpdateActualInputBrushes());

		HighlightRunsProperty.Changed.AddClassHandler<TextBlock>(
			(textBlock, e) => QuickPickSeam.SetRuns(textBlock, (IReadOnlyList<(string Text, bool IsBold)>?)e.NewValue ?? [])
		);
	}

	/// <summary>
	/// The rows the list shows, or <see langword="null"/> for none; defaults to <see langword="null"/>.
	/// </summary>
	public IReadOnlyList<QuickPickRowModel>? Rows
	{
		get => GetValue(RowsProperty);
		set => SetValue(RowsProperty, value);
	}

	/// <summary>
	/// The text that hints at the mode while the input is empty, and the name of the input for a screen reader;
	/// defaults to an empty text.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is <see langword="null"/>.</exception>
	public string Placeholder
	{
		get => GetValue(PlaceholderProperty);
		set => SetValue(PlaceholderProperty, value);
	}

	/// <summary>
	/// The template of a row, which receives a <see cref="QuickPickRowModel"/>; the default theme draws one layout
	/// for each kind of row.
	/// </summary>
	public IDataTemplate? ItemTemplate
	{
		get => GetValue(ItemTemplateProperty);
		set => SetValue(ItemTemplateProperty, value);
	}

	/// <summary>
	/// The number of rows the list shows before it scrolls, and the number a page key moves; defaults to <c>10</c>.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is not positive.</exception>
	public int MaxVisibleRows
	{
		get => GetValue(MaxVisibleRowsProperty);
		set => SetValue(MaxVisibleRowsProperty, value);
	}

	/// <summary>The least height of a row; defaults to <c>24</c>.</summary>
	/// <exception cref="ArgumentException">The assigned value is zero, negative, or not finite.</exception>
	public double MinRowHeight
	{
		get => GetValue(MinRowHeightProperty);
		set => SetValue(MinRowHeightProperty, value);
	}

	/// <summary>The distance between the top of the host and the popup; defaults to <c>12</c>.</summary>
	/// <exception cref="ArgumentException">The assigned value is negative or not finite.</exception>
	public double TopOffset
	{
		get => GetValue(TopOffsetProperty);
		set => SetValue(TopOffsetProperty, value);
	}

	/// <summary>
	/// The background of the input, which the default style sets from the key
	/// <see cref="QuickPickResourceKeys.QuickPickBoxInputBackground"/> when a host defines it; defaults to
	/// <see langword="null"/>, which gives the input the <c>Background</c> of the box.
	/// </summary>
	public IBrush? InputBackground
	{
		get => GetValue(InputBackgroundProperty);
		set => SetValue(InputBackgroundProperty, value);
	}

	/// <summary>
	/// The border brush of the input, which the default style sets from the key
	/// <see cref="QuickPickResourceKeys.QuickPickBoxInputBorderBrush"/> when a host defines it; defaults to
	/// <see langword="null"/>, which gives the input the <c>BorderBrush</c> of the box.
	/// </summary>
	public IBrush? InputBorderBrush
	{
		get => GetValue(InputBorderBrushProperty);
		set => SetValue(InputBorderBrushProperty, value);
	}

	/// <summary>
	/// The text color of the input, of its caret and of the placeholder, which the default style sets from the key
	/// <see cref="QuickPickResourceKeys.QuickPickBoxInputForeground"/> when a host defines it; defaults to
	/// <see langword="null"/>, which gives them the <c>Foreground</c> of the box.
	/// </summary>
	public IBrush? InputForeground
	{
		get => GetValue(InputForegroundProperty);
		set => SetValue(InputForegroundProperty, value);
	}

	/// <summary>The space between the border of the input and its text; defaults to <c>6,4,6,4</c>.</summary>
	public Thickness InputPadding
	{
		get => GetValue(InputPaddingProperty);
		set => SetValue(InputPaddingProperty, value);
	}

	/// <summary>The margin of the placeholder over the input, which lines it up with the text; defaults to <c>9,0,0,0</c>.</summary>
	public Thickness PlaceholderMargin
	{
		get => GetValue(PlaceholderMarginProperty);
		set => SetValue(PlaceholderMarginProperty, value);
	}

	/// <summary>
	/// Whether the bar of a slow query shows; the presenter sets it while the controller waits for a provider.
	/// </summary>
	public bool IsBusy
	{
		get => GetValue(IsBusyProperty);
		set => SetValue(IsBusyProperty, value);
	}

	internal IBrush? ActualInputBackground => _actualInputBackground;

	internal IBrush? ActualInputBorderBrush => _actualInputBorderBrush;

	internal IBrush? ActualInputForeground => _actualInputForeground;

	/// <summary>Whether <see cref="Rows"/> holds a row, so the list shows.</summary>
	public bool HasRows => _hasRows;

	/// <summary>Whether the input holds text, so the placeholder hides.</summary>
	public bool HasText => _hasText;

	/// <summary>Returns the runs of text that the text block draws.</summary>
	/// <param name="element">The text block.</param>
	public static IReadOnlyList<(string Text, bool IsBold)>? GetHighlightRuns(TextBlock element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return element.GetValue(HighlightRunsProperty);
	}

	/// <summary>Sets the runs of text that the text block draws, bold or plain, in place of its text.</summary>
	/// <param name="element">The text block.</param>
	/// <param name="value">
	/// The runs, such as the <see cref="QuickPickRowModel.TextRuns"/> of a row, or <see langword="null"/> for none.
	/// </param>
	public static void SetHighlightRuns(TextBlock element, IReadOnlyList<(string Text, bool IsBold)>? value)
	{
		ArgumentNullException.ThrowIfNull(element);
		element.SetValue(HighlightRunsProperty, value);
	}

	/// <inheritdoc/>
	protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
	{
		base.OnApplyTemplate(e);

		AttachParts(
			input: e.NameScope.Find<TextBox>(InputPartName),
			placeholder: e.NameScope.Find<TextBlock>(PlaceholderPartName),
			busyBar: e.NameScope.Find<ProgressBar>(BusyBarPartName),
			list: e.NameScope.Find<QuickPickRowList>(ListPartName)
		);
	}

	/// <inheritdoc/>
	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		MissingTemplateReporter.ReportIfMissing(this, QuickPickResourceKeys.ThemeUri);
	}

	// Avalonia raises TextChanged later than it sets the text, so the box follows the property instead.
	private void SubscribeInputText(TextBox input) => input.PropertyChanged += HandleInputPropertyChanged;

	private void UnsubscribeInputText(TextBox input) => input.PropertyChanged -= HandleInputPropertyChanged;

	private void HandleInputPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
	{
		if (e.Property == TextBox.TextProperty)
			UpdateHasText();
	}

	private void UpdateActualInputBrushes()
	{
		SetAndRaise(ActualInputBackgroundProperty, ref _actualInputBackground, InputBackground ?? Background);
		SetAndRaise(ActualInputBorderBrushProperty, ref _actualInputBorderBrush, InputBorderBrush ?? BorderBrush);
		SetAndRaise(ActualInputForegroundProperty, ref _actualInputForeground, InputForeground ?? Foreground);
	}

	private void SetHasRows(bool value)
	{
		SetAndRaise(HasRowsProperty, ref _hasRows, value);
		PseudoClasses.Set(":has-rows", value);
	}

	private void SetHasText(bool value)
	{
		SetAndRaise(HasTextProperty, ref _hasText, value);
		PseudoClasses.Set(":has-text", value);
	}
}
