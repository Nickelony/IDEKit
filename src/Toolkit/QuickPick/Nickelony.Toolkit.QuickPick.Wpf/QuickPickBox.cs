using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Nickelony.Toolkit.QuickPick.Wpf;

/// <summary>The lookless control of a quick pick: an input over a virtualized list of rows.</summary>
public sealed partial class QuickPickBox : Control
{
	/// <summary>Identifies the <see cref="Rows"/> dependency property.</summary>
	public static readonly DependencyProperty RowsProperty = DependencyProperty.Register(
		name: nameof(Rows),
		propertyType: typeof(IReadOnlyList<QuickPickRowModel>),
		ownerType: typeof(QuickPickBox),
		typeMetadata: new FrameworkPropertyMetadata(null, (sender, _) => ((QuickPickBox)sender).UpdateHasRows())
	);

	/// <summary>Identifies the <see cref="Placeholder"/> dependency property.</summary>
	public static readonly DependencyProperty PlaceholderProperty = DependencyProperty.Register(
		name: nameof(Placeholder),
		propertyType: typeof(string),
		ownerType: typeof(QuickPickBox),
		typeMetadata: new FrameworkPropertyMetadata(string.Empty),
		validateValueCallback: value => value is not null
	);

	/// <summary>Identifies the <see cref="ItemTemplate"/> dependency property.</summary>
	public static readonly DependencyProperty ItemTemplateProperty = DependencyProperty.Register(
		name: nameof(ItemTemplate),
		propertyType: typeof(DataTemplate),
		ownerType: typeof(QuickPickBox),
		typeMetadata: new FrameworkPropertyMetadata(null)
	);

	/// <summary>Identifies the <see cref="MaxVisibleRows"/> dependency property.</summary>
	public static readonly DependencyProperty MaxVisibleRowsProperty = DependencyProperty.Register(
		name: nameof(MaxVisibleRows),
		propertyType: typeof(int),
		ownerType: typeof(QuickPickBox),
		typeMetadata: new FrameworkPropertyMetadata(10, (sender, _) => ((QuickPickBox)sender).UpdateListHeight()),
		validateValueCallback: value => IsPositive((int)value)
	);

	/// <summary>
	/// Identifies the <see cref="MinRowHeight"/> dependency property, which the elements of a row inherit.
	/// </summary>
	/// <remarks>
	/// The property is registered as an attached property so that it inherits, which lets a row read
	/// it from itself at once, and not through a binding to the box that resolves after the list measured the row.
	/// </remarks>
	public static readonly DependencyProperty MinRowHeightProperty = DependencyProperty.RegisterAttached(
		name: nameof(MinRowHeight),
		propertyType: typeof(double),
		ownerType: typeof(QuickPickBox),

		defaultMetadata: new FrameworkPropertyMetadata(
			defaultValue: 24.0,
			flags: FrameworkPropertyMetadataOptions.Inherits,
			propertyChangedCallback: (sender, _) => (sender as QuickPickBox)?.UpdateListHeight()
		),

		validateValueCallback: value => IsFinitePositive((double)value)
	);

	/// <summary>Identifies the <see cref="TopOffset"/> dependency property.</summary>
	public static readonly DependencyProperty TopOffsetProperty = DependencyProperty.Register(
		name: nameof(TopOffset),
		propertyType: typeof(double),
		ownerType: typeof(QuickPickBox),
		typeMetadata: new FrameworkPropertyMetadata(12.0),
		validateValueCallback: value => IsFiniteNonNegative((double)value)
	);

	/// <summary>
	/// Identifies the <see cref="CornerRadius"/> dependency property, which is the one of <see cref="Border"/>.
	/// </summary>
	public static readonly DependencyProperty CornerRadiusProperty = Border.CornerRadiusProperty.AddOwner(typeof(QuickPickBox));

	/// <summary>Identifies the <see cref="InputBackground"/> dependency property.</summary>
	public static readonly DependencyProperty InputBackgroundProperty = DependencyProperty.Register(
		name: nameof(InputBackground),
		propertyType: typeof(Brush),
		ownerType: typeof(QuickPickBox),
		typeMetadata: new FrameworkPropertyMetadata(null)
	);

	/// <summary>Identifies the <see cref="InputBorderBrush"/> dependency property.</summary>
	public static readonly DependencyProperty InputBorderBrushProperty = DependencyProperty.Register(
		name: nameof(InputBorderBrush),
		propertyType: typeof(Brush),
		ownerType: typeof(QuickPickBox),
		typeMetadata: new FrameworkPropertyMetadata(null)
	);

	/// <summary>Identifies the <see cref="InputForeground"/> dependency property.</summary>
	public static readonly DependencyProperty InputForegroundProperty = DependencyProperty.Register(
		name: nameof(InputForeground),
		propertyType: typeof(Brush),
		ownerType: typeof(QuickPickBox),
		typeMetadata: new FrameworkPropertyMetadata(null)
	);

	/// <summary>Identifies the <see cref="InputPadding"/> dependency property.</summary>
	public static readonly DependencyProperty InputPaddingProperty = DependencyProperty.Register(
		name: nameof(InputPadding),
		propertyType: typeof(Thickness),
		ownerType: typeof(QuickPickBox),
		typeMetadata: new FrameworkPropertyMetadata(new Thickness(6.0, 4.0, 6.0, 4.0))
	);

	/// <summary>Identifies the <see cref="PlaceholderMargin"/> dependency property.</summary>
	public static readonly DependencyProperty PlaceholderMarginProperty = DependencyProperty.Register(
		name: nameof(PlaceholderMargin),
		propertyType: typeof(Thickness),
		ownerType: typeof(QuickPickBox),
		typeMetadata: new FrameworkPropertyMetadata(new Thickness(9.0, 0.0, 0.0, 0.0))
	);

	/// <summary>Identifies the <see cref="IsBusy"/> dependency property.</summary>
	public static readonly DependencyProperty IsBusyProperty = DependencyProperty.Register(
		name: nameof(IsBusy),
		propertyType: typeof(bool),
		ownerType: typeof(QuickPickBox),
		typeMetadata: new FrameworkPropertyMetadata(false)
	);

	/// <summary>
	/// Identifies the <c>HighlightRuns</c> attached property, which a template sets on a text block to draw runs
	/// of text.
	/// </summary>
	public static readonly DependencyProperty HighlightRunsProperty = DependencyProperty.RegisterAttached(
		name: "HighlightRuns",
		propertyType: typeof(IReadOnlyList<(string Text, bool IsBold)>),
		ownerType: typeof(QuickPickBox),
		defaultMetadata: new FrameworkPropertyMetadata(null, HandleHighlightRunsChanged)
	);

	private static readonly DependencyPropertyKey s_hasRowsPropertyKey = DependencyProperty.RegisterReadOnly(
		name: nameof(HasRows),
		propertyType: typeof(bool),
		ownerType: typeof(QuickPickBox),
		typeMetadata: new FrameworkPropertyMetadata(false)
	);

	private static readonly DependencyPropertyKey s_hasTextPropertyKey = DependencyProperty.RegisterReadOnly(
		name: nameof(HasText),
		propertyType: typeof(bool),
		ownerType: typeof(QuickPickBox),
		typeMetadata: new FrameworkPropertyMetadata(false)
	);

	/// <summary>Identifies the <see cref="HasRows"/> dependency property.</summary>
	public static readonly DependencyProperty HasRowsProperty = s_hasRowsPropertyKey.DependencyProperty;

	/// <summary>Identifies the <see cref="HasText"/> dependency property.</summary>
	public static readonly DependencyProperty HasTextProperty = s_hasTextPropertyKey.DependencyProperty;

	static QuickPickBox() => DefaultStyleKeyProperty.OverrideMetadata(typeof(QuickPickBox), new FrameworkPropertyMetadata(typeof(QuickPickBox)));

	/// <summary>
	/// The rows the list shows, or <see langword="null"/> for none; defaults to <see langword="null"/>.
	/// </summary>
	public IReadOnlyList<QuickPickRowModel>? Rows
	{
		get => (IReadOnlyList<QuickPickRowModel>?)GetValue(RowsProperty);
		set => SetValue(RowsProperty, value);
	}

	/// <summary>
	/// The text that hints at the mode while the input is empty, and the name of the input for a screen reader;
	/// defaults to an empty text.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is <see langword="null"/>.</exception>
	public string Placeholder
	{
		get => (string)GetValue(PlaceholderProperty);
		set => SetValue(PlaceholderProperty, value);
	}

	/// <summary>
	/// The template that draws every row and receives a <see cref="QuickPickRowModel"/>; while it is unset,
	/// the default theme draws one layout for each kind of row.
	/// </summary>
	public DataTemplate? ItemTemplate
	{
		get => (DataTemplate?)GetValue(ItemTemplateProperty);
		set => SetValue(ItemTemplateProperty, value);
	}

	/// <summary>
	/// The number of rows the list shows before it scrolls, and the number a page key moves; defaults to <c>10</c>.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is not positive.</exception>
	public int MaxVisibleRows
	{
		get => (int)GetValue(MaxVisibleRowsProperty);
		set => SetValue(MaxVisibleRowsProperty, value);
	}

	/// <summary>The least height of a row; defaults to <c>24</c>.</summary>
	/// <exception cref="ArgumentException">The assigned value is zero, negative, or not finite.</exception>
	public double MinRowHeight
	{
		get => (double)GetValue(MinRowHeightProperty);
		set => SetValue(MinRowHeightProperty, value);
	}

	/// <summary>The distance between the top of the host and the popup; defaults to <c>12</c>.</summary>
	/// <exception cref="ArgumentException">The assigned value is negative or not finite.</exception>
	public double TopOffset
	{
		get => (double)GetValue(TopOffsetProperty);
		set => SetValue(TopOffsetProperty, value);
	}

	/// <summary>
	/// The background of the input, which the default style sets from the key
	/// <see cref="QuickPickResourceKeys.QuickPickBoxInputBackground"/> when a host defines it; defaults to
	/// <see langword="null"/>, which gives the input the <c>Background</c> of the box.
	/// </summary>
	public Brush? InputBackground
	{
		get => (Brush?)GetValue(InputBackgroundProperty);
		set => SetValue(InputBackgroundProperty, value);
	}

	/// <summary>
	/// The border brush of the input, which the default style sets from the key
	/// <see cref="QuickPickResourceKeys.QuickPickBoxInputBorderBrush"/> when a host defines it; defaults to
	/// <see langword="null"/>, which gives the input the <c>BorderBrush</c> of the box.
	/// </summary>
	public Brush? InputBorderBrush
	{
		get => (Brush?)GetValue(InputBorderBrushProperty);
		set => SetValue(InputBorderBrushProperty, value);
	}

	/// <summary>
	/// The text color of the input, of its caret and of the placeholder, which the default style sets from the key
	/// <see cref="QuickPickResourceKeys.QuickPickBoxInputForeground"/> when a host defines it; defaults to
	/// <see langword="null"/>, which gives them the <c>Foreground</c> of the box.
	/// </summary>
	public Brush? InputForeground
	{
		get => (Brush?)GetValue(InputForegroundProperty);
		set => SetValue(InputForegroundProperty, value);
	}

	/// <summary>The space between the border of the input and its text; defaults to <c>6,4,6,4</c>.</summary>
	public Thickness InputPadding
	{
		get => (Thickness)GetValue(InputPaddingProperty);
		set => SetValue(InputPaddingProperty, value);
	}

	/// <summary>The margin of the placeholder over the input, which lines it up with the text; defaults to <c>9,0,0,0</c>.</summary>
	public Thickness PlaceholderMargin
	{
		get => (Thickness)GetValue(PlaceholderMarginProperty);
		set => SetValue(PlaceholderMarginProperty, value);
	}

	/// <summary>The radius of the corners of the frame, which the default template gives its border; defaults to <c>0</c>.</summary>
	public CornerRadius CornerRadius
	{
		get => (CornerRadius)GetValue(CornerRadiusProperty);
		set => SetValue(CornerRadiusProperty, value);
	}

	/// <summary>
	/// Whether the bar of a slow query shows; the presenter sets it while the controller waits for a provider.
	/// </summary>
	public bool IsBusy
	{
		get => (bool)GetValue(IsBusyProperty);
		set => SetValue(IsBusyProperty, value);
	}

	/// <summary>Whether <see cref="Rows"/> holds a row, so the list shows.</summary>
	public bool HasRows => (bool)GetValue(HasRowsProperty);

	/// <summary>Whether the input holds text, so the placeholder hides.</summary>
	public bool HasText => (bool)GetValue(HasTextProperty);

	/// <summary>Returns the runs of text that the text block draws.</summary>
	/// <param name="element">The text block.</param>
	public static IReadOnlyList<(string Text, bool IsBold)>? GetHighlightRuns(TextBlock element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return (IReadOnlyList<(string Text, bool IsBold)>?)element.GetValue(HighlightRunsProperty);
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
	public override void OnApplyTemplate()
	{
		base.OnApplyTemplate();

		AttachParts(
			input: GetTemplateChild(InputPartName) as TextBox,
			placeholder: GetTemplateChild(PlaceholderPartName) as TextBlock,
			busyBar: GetTemplateChild(BusyBarPartName) as ProgressBar,
			list: GetTemplateChild(ListPartName) as ListBox
		);
	}

	private static void HandleHighlightRunsChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
	{
		if (sender is TextBlock textBlock)
			QuickPickSeam.SetRuns(textBlock, (IReadOnlyList<(string Text, bool IsBold)>?)e.NewValue ?? []);
	}

	// WPF raises TextChanged while the text is set.
	private void SubscribeInputText(TextBox input) => input.TextChanged += HandleInputTextChanged;

	private void UnsubscribeInputText(TextBox input) => input.TextChanged -= HandleInputTextChanged;

	private void HandleInputTextChanged(object sender, TextChangedEventArgs e) => UpdateHasText();

	private void SetHasRows(bool value) => SetValue(s_hasRowsPropertyKey, value);

	private void SetHasText(bool value) => SetValue(s_hasTextPropertyKey, value);
}
