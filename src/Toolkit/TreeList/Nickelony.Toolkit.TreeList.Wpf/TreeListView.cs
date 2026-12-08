using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Nickelony.Toolkit.TreeList.Wpf;

public sealed partial class TreeListView : Control
{
	private const double DefaultRowHeight = 22.0;
	private const double DefaultIndentWidth = 16.0;

	private static readonly DependencyPropertyKey s_hasEditErrorKey = RegisterState(nameof(HasEditError));
	private static readonly DependencyPropertyKey s_hasEditWarningKey = RegisterState(nameof(HasEditWarning));
	private static readonly DependencyPropertyKey s_hasNoMatchesKey = RegisterState(nameof(HasNoMatches));

	/// <summary>Identifies the <see cref="RowHeight"/> dependency property.</summary>
	public static readonly DependencyProperty RowHeightProperty = DependencyProperty.Register(
		name: nameof(RowHeight),
		propertyType: typeof(double),
		ownerType: typeof(TreeListView),
		typeMetadata: new FrameworkPropertyMetadata(DefaultRowHeight, HandleLayoutChanged),
		validateValueCallback: IsPositive
	);

	/// <summary>Identifies the <see cref="IndentWidth"/> dependency property.</summary>
	public static readonly DependencyProperty IndentWidthProperty = DependencyProperty.Register(
		name: nameof(IndentWidth),
		propertyType: typeof(double),
		ownerType: typeof(TreeListView),
		typeMetadata: new FrameworkPropertyMetadata(DefaultIndentWidth, HandleLayoutChanged),
		validateValueCallback: IsNonNegative
	);

	/// <summary>Identifies the <see cref="IsFilterBoxEnabled"/> dependency property.</summary>
	public static readonly DependencyProperty IsFilterBoxEnabledProperty = DependencyProperty.Register(
		name: nameof(IsFilterBoxEnabled),
		propertyType: typeof(bool),
		ownerType: typeof(TreeListView),
		typeMetadata: new FrameworkPropertyMetadata(true, HandleLayoutChanged)
	);

	// Holds whatever the key of the triangle resolves to, so a change of the resource reaches the list and refreshes it.
	private static readonly DependencyProperty s_expanderFontSizeResourceProperty = DependencyProperty.Register(
		name: "ExpanderFontSizeResource",
		propertyType: typeof(object),
		ownerType: typeof(TreeListView),
		typeMetadata: new PropertyMetadata(defaultValue: null, HandleLayoutChanged)
	);

	/// <summary>Identifies the <see cref="HasEditError"/> dependency property.</summary>
	public static readonly DependencyProperty HasEditErrorProperty = s_hasEditErrorKey.DependencyProperty;

	/// <summary>Identifies the <see cref="HasEditWarning"/> dependency property.</summary>
	public static readonly DependencyProperty HasEditWarningProperty = s_hasEditWarningKey.DependencyProperty;

	/// <summary>Identifies the <see cref="HasNoMatches"/> dependency property.</summary>
	public static readonly DependencyProperty HasNoMatchesProperty = s_hasNoMatchesKey.DependencyProperty;

	static TreeListView() => DefaultStyleKeyProperty.OverrideMetadata(typeof(TreeListView), new FrameworkPropertyMetadata(typeof(TreeListView)));

	/// <summary>The height of every row, in device-independent pixels; defaults to <c>22</c>.</summary>
	/// <exception cref="ArgumentException">The assigned value is not positive or not finite.</exception>
	public double RowHeight
	{
		get => (double)GetValue(RowHeightProperty);
		set => SetValue(RowHeightProperty, value);
	}

	/// <summary>The indent of each level of the tree, in device-independent pixels; defaults to <c>16</c>.</summary>
	/// <exception cref="ArgumentException">The assigned value is negative or not finite.</exception>
	public double IndentWidth
	{
		get => (double)GetValue(IndentWidthProperty);
		set => SetValue(IndentWidthProperty, value);
	}

	/// <summary>Whether the view shows its own filter box; defaults to <see langword="true"/>.</summary>
	/// <remarks>
	/// A host that filters from a search box of its own sets it to <see langword="false"/>. The controller still filters the rows
	/// and the view still draws the match highlight, but the view shows no box and the filter key (Ctrl+F) does nothing.
	/// </remarks>
	public bool IsFilterBoxEnabled
	{
		get => (bool)GetValue(IsFilterBoxEnabledProperty);
		set => SetValue(IsFilterBoxEnabledProperty, value);
	}

	/// <summary>Whether the name in the rename box has an error; the view sets it.</summary>
	public bool HasEditError
	{
		get => (bool)GetValue(HasEditErrorProperty);
		private set => SetValue(s_hasEditErrorKey, value);
	}

	/// <summary>Whether the name in the rename box has a warning; the view sets it.</summary>
	public bool HasEditWarning
	{
		get => (bool)GetValue(HasEditWarningProperty);
		private set => SetValue(s_hasEditWarningKey, value);
	}

	/// <summary>Whether the filter box holds text that no row contains; the view sets it.</summary>
	public bool HasNoMatches
	{
		get => (bool)GetValue(HasNoMatchesProperty);
		private set => SetValue(s_hasNoMatchesKey, value);
	}

	/// <inheritdoc/>
	public override void OnApplyTemplate()
	{
		base.OnApplyTemplate();

		AttachParts(
			canvas: GetTemplateChild(CanvasPartName) as Canvas,
			scrollBar: GetTemplateChild(VerticalScrollPartName) as ScrollBar,
			renameBox: GetTemplateChild(RenameInputPartName) as TextBox,
			renameMessageFrame: GetTemplateChild(RenameMessageFramePartName) as Border,
			renameMessage: GetTemplateChild(RenameMessagePartName) as TextBlock,
			filterBox: GetTemplateChild(FilterInputPartName) as TextBox
		);
	}

	/// <inheritdoc/>
	protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
	{
		base.OnPropertyChanged(e);

		if (e.Property == FontSizeProperty)
			Refresh();
	}

	private partial void TrackExpanderFontSize() =>
		SetResourceReference(s_expanderFontSizeResourceProperty, TreeListResourceKeys.TreeListRowElementExpanderFontSize);

	private static DependencyPropertyKey RegisterState(string name)
	{
		return DependencyProperty.RegisterReadOnly(
			name,
			propertyType: typeof(bool),
			ownerType: typeof(TreeListView),
			typeMetadata: new FrameworkPropertyMetadata(false)
		);
	}

	private static bool IsPositive(object value) => value is double number && double.IsFinite(number) && number > 0.0;

	private static bool IsNonNegative(object value) => value is double number && double.IsFinite(number) && number >= 0.0;

	private static void HandleLayoutChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e) => ((TreeListView)sender).Refresh();
}
