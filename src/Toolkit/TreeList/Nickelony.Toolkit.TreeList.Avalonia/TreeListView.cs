using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Nickelony.Toolkit.Theming.Avalonia;

namespace Nickelony.Toolkit.TreeList.Avalonia;

public sealed partial class TreeListView : TemplatedControl
{
	private const double DefaultRowHeight = 22.0;
	private const double DefaultIndentWidth = 16.0;

	/// <summary>Identifies the <see cref="RowHeight"/> styled property.</summary>
	public static readonly StyledProperty<double> RowHeightProperty = AvaloniaProperty.Register<TreeListView, double>(
		nameof(RowHeight),
		DefaultRowHeight,
		validate: IsPositive
	);

	/// <summary>Identifies the <see cref="IndentWidth"/> styled property.</summary>
	public static readonly StyledProperty<double> IndentWidthProperty = AvaloniaProperty.Register<TreeListView, double>(
		nameof(IndentWidth),
		DefaultIndentWidth,
		validate: IsNonNegative
	);

	/// <summary>Identifies the <see cref="IsFilterBoxEnabled"/> styled property.</summary>
	public static readonly StyledProperty<bool> IsFilterBoxEnabledProperty = AvaloniaProperty.Register<TreeListView, bool>(
		nameof(IsFilterBoxEnabled),
		defaultValue: true
	);

	// Holds whatever the key of the triangle resolves to, so a change of the resource reaches the list and refreshes it.
	private static readonly StyledProperty<object?> s_expanderFontSizeResourceProperty = AvaloniaProperty.Register<TreeListView, object?>(
		"ExpanderFontSizeResource"
	);

	/// <summary>Identifies the <see cref="HasEditError"/> styled property.</summary>
	public static readonly StyledProperty<bool> HasEditErrorProperty = AvaloniaProperty.Register<TreeListView, bool>(nameof(HasEditError));

	/// <summary>Identifies the <see cref="HasEditWarning"/> styled property.</summary>
	public static readonly StyledProperty<bool> HasEditWarningProperty = AvaloniaProperty.Register<TreeListView, bool>(nameof(HasEditWarning));

	/// <summary>Identifies the <see cref="HasNoMatches"/> styled property.</summary>
	public static readonly StyledProperty<bool> HasNoMatchesProperty = AvaloniaProperty.Register<TreeListView, bool>(nameof(HasNoMatches));

	static TreeListView()
	{
		RowHeightProperty.Changed.AddClassHandler<TreeListView>((view, _) => view.Refresh());
		IndentWidthProperty.Changed.AddClassHandler<TreeListView>((view, _) => view.Refresh());
		IsFilterBoxEnabledProperty.Changed.AddClassHandler<TreeListView>((view, _) => view.Refresh());
		FontSizeProperty.Changed.AddClassHandler<TreeListView>((view, _) => view.Refresh());
		s_expanderFontSizeResourceProperty.Changed.AddClassHandler<TreeListView>((view, _) => view.Refresh());

		HasEditErrorProperty.Changed.AddClassHandler<TreeListView>((view, _) => view.PseudoClasses.Set(":has-edit-error", view.HasEditError));
		HasEditWarningProperty.Changed.AddClassHandler<TreeListView>((view, _) => view.PseudoClasses.Set(":has-edit-warning", view.HasEditWarning));
		HasNoMatchesProperty.Changed.AddClassHandler<TreeListView>((view, _) => view.PseudoClasses.Set(":has-no-matches", view.HasNoMatches));
	}

	/// <summary>The height of every row, in device-independent pixels; defaults to <c>22</c>.</summary>
	/// <exception cref="ArgumentException">The assigned value is not positive or not finite.</exception>
	public double RowHeight
	{
		get => GetValue(RowHeightProperty);
		set => SetValue(RowHeightProperty, value);
	}

	/// <summary>The indent of each level of the tree, in device-independent pixels; defaults to <c>16</c>.</summary>
	/// <exception cref="ArgumentException">The assigned value is negative or not finite.</exception>
	public double IndentWidth
	{
		get => GetValue(IndentWidthProperty);
		set => SetValue(IndentWidthProperty, value);
	}

	/// <summary>Whether the view shows its own filter box; defaults to <see langword="true"/>.</summary>
	/// <remarks>
	/// A host that filters from a search box of its own sets it to <see langword="false"/>. The controller still filters the rows
	/// and the view still draws the match highlight, but the view shows no box and the filter key (Ctrl+F) does nothing.
	/// </remarks>
	public bool IsFilterBoxEnabled
	{
		get => GetValue(IsFilterBoxEnabledProperty);
		set => SetValue(IsFilterBoxEnabledProperty, value);
	}

	/// <summary>Whether the name in the rename box has an error; the view sets it.</summary>
	public bool HasEditError
	{
		get => GetValue(HasEditErrorProperty);
		private set => SetValue(HasEditErrorProperty, value);
	}

	/// <summary>Whether the name in the rename box has a warning; the view sets it.</summary>
	public bool HasEditWarning
	{
		get => GetValue(HasEditWarningProperty);
		private set => SetValue(HasEditWarningProperty, value);
	}

	/// <summary>Whether the filter box holds text that no row contains; the view sets it.</summary>
	public bool HasNoMatches
	{
		get => GetValue(HasNoMatchesProperty);
		private set => SetValue(HasNoMatchesProperty, value);
	}

	/// <inheritdoc/>
	protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
	{
		base.OnApplyTemplate(e);

		AttachParts(
			canvas: e.NameScope.Find<Canvas>(CanvasPartName),
			scrollBar: e.NameScope.Find<ScrollBar>(VerticalScrollPartName),
			renameBox: e.NameScope.Find<TextBox>(RenameInputPartName),
			renameMessageFrame: e.NameScope.Find<Border>(RenameMessageFramePartName),
			renameMessage: e.NameScope.Find<TextBlock>(RenameMessagePartName),
			filterBox: e.NameScope.Find<TextBox>(FilterInputPartName)
		);
	}

	/// <inheritdoc/>
	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		MissingTemplateReporter.ReportIfMissing(this, TreeListResourceKeys.ThemeUri);
	}

	// The observable follows the resources of the list and of the application, and the theme variant, so a key that changes there refreshes the list.
	private partial void TrackExpanderFontSize() =>
		_ = this.Bind(s_expanderFontSizeResourceProperty, this.GetResourceObservable(TreeListResourceKeys.TreeListRowElementExpanderFontSize));

	private static bool IsPositive(double value) => double.IsFinite(value) && value > 0.0;

	private static bool IsNonNegative(double value) => double.IsFinite(value) && value >= 0.0;
}
