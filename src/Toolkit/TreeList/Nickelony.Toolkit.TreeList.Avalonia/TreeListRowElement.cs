using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Nickelony.Toolkit.Theming.Avalonia;

namespace Nickelony.Toolkit.TreeList.Avalonia;

public sealed partial class TreeListRowElement : TemplatedControl
{
	/// <summary>Identifies the <see cref="IsSelected"/> styled property.</summary>
	public static readonly StyledProperty<bool> IsSelectedProperty = AvaloniaProperty.Register<TreeListRowElement, bool>(nameof(IsSelected));

	/// <summary>Identifies the <see cref="IsSelectionActive"/> styled property.</summary>
	public static readonly StyledProperty<bool> IsSelectionActiveProperty = AvaloniaProperty.Register<TreeListRowElement, bool>(
		nameof(IsSelectionActive)
	);

	/// <summary>Identifies the <see cref="IsCurrent"/> styled property.</summary>
	public static readonly StyledProperty<bool> IsCurrentProperty = AvaloniaProperty.Register<TreeListRowElement, bool>(nameof(IsCurrent));

	/// <summary>Identifies the <see cref="IsMuted"/> styled property.</summary>
	public static readonly StyledProperty<bool> IsMutedProperty = AvaloniaProperty.Register<TreeListRowElement, bool>(nameof(IsMuted));

	/// <summary>Identifies the <see cref="IsReadOnly"/> styled property.</summary>
	public static readonly StyledProperty<bool> IsReadOnlyProperty = AvaloniaProperty.Register<TreeListRowElement, bool>(nameof(IsReadOnly));

	/// <summary>Identifies the <see cref="DecorationKind"/> styled property.</summary>
	public static readonly StyledProperty<TreeListDecorationKind> DecorationKindProperty = AvaloniaProperty.Register<
		TreeListRowElement,
		TreeListDecorationKind
	>(nameof(DecorationKind));

	static TreeListRowElement()
	{
		IsSelectedProperty.Changed.AddClassHandler<TreeListRowElement>((row, _) => row.PseudoClasses.Set(":selected", row.IsSelected));

		IsSelectionActiveProperty.Changed.AddClassHandler<TreeListRowElement>(
			(row, _) => row.PseudoClasses.Set(":selection-active", row.IsSelectionActive)
		);

		IsCurrentProperty.Changed.AddClassHandler<TreeListRowElement>((row, _) => row.PseudoClasses.Set(":current", row.IsCurrent));
		IsMutedProperty.Changed.AddClassHandler<TreeListRowElement>((row, _) => row.PseudoClasses.Set(":muted", row.IsMuted));
		IsReadOnlyProperty.Changed.AddClassHandler<TreeListRowElement>((row, _) => row.PseudoClasses.Set(":read-only", row.IsReadOnly));

		DecorationKindProperty.Changed.AddClassHandler<TreeListRowElement>(
			(row, _) => row.PseudoClasses.Set(":dimmed", row.DecorationKind == TreeListDecorationKind.Dimmed)
		);
	}

	internal TreeListRowElement(TreeListView view) => View = view;

	/// <summary>Whether the row is selected; the list sets it.</summary>
	public bool IsSelected
	{
		get => GetValue(IsSelectedProperty);
		private set => SetValue(IsSelectedProperty, value);
	}

	/// <summary>
	/// Whether the list has the keyboard focus, which tells a selection that is in use from one that rests;
	/// the list sets it.
	/// </summary>
	public bool IsSelectionActive
	{
		get => GetValue(IsSelectionActiveProperty);
		private set => SetValue(IsSelectionActiveProperty, value);
	}

	/// <summary>Whether the row is the current one of the list, which the keyboard acts on; the list sets it.</summary>
	public bool IsCurrent
	{
		get => GetValue(IsCurrentProperty);
		private set => SetValue(IsCurrentProperty, value);
	}

	/// <summary>Whether the row is no item but a loading row or a message; the list sets it.</summary>
	public bool IsMuted
	{
		get => GetValue(IsMutedProperty);
		private set => SetValue(IsMutedProperty, value);
	}

	/// <summary>
	/// Whether the item of the row is read-only, which the row shows in the font style of
	/// <see cref="TreeListResourceKeys.TreeListRowElementReadOnlyFontStyle"/> (italic by default); the list sets it.
	/// </summary>
	public bool IsReadOnly
	{
		get => GetValue(IsReadOnlyProperty);
		private set => SetValue(IsReadOnlyProperty, value);
	}

	/// <summary>
	/// The kind that the decoration of the row makes of it; the list sets it, and a kind selects the pseudo-class
	/// of its name, such as <c>:dimmed</c>.
	/// </summary>
	public TreeListDecorationKind DecorationKind
	{
		get => GetValue(DecorationKindProperty);
		private set => SetValue(DecorationKindProperty, value);
	}

	/// <inheritdoc/>
	protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
	{
		base.OnApplyTemplate(e);

		AttachParts(
			indent: e.NameScope.Find<Border>(IndentPartName),
			expander: e.NameScope.Find(ExpanderPartName) as Control,
			expanderGlyph: e.NameScope.Find(ExpanderGlyphPartName) as ChevronPath,
			icon: e.NameScope.Find<ContentPresenter>(IconPartName),
			label: e.NameScope.Find<StackPanel>(LabelPartName),
			badge: e.NameScope.Find<TextBlock>(BadgePartName)
		);
	}

	/// <inheritdoc/>
	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		MissingTemplateReporter.ReportIfMissing(this, TreeListResourceKeys.ThemeUri);
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new TreeListRowAutomationPeer(this);

	// The toolkit keeps the keyboard focus on the list, so the focus of a row is not announced here.
	private void NotifyRowChanged(TreeListRow? previous, TreeListRow? row, bool listHasFocus)
	{
		if (ControlAutomationPeer.FromElement(this) is TreeListRowAutomationPeer peer)
			peer.NotifyRowChanged(previous, row);
	}
}
