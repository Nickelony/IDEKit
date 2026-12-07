using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Nickelony.Toolkit.TreeList.Wpf;

public sealed partial class TreeListRowElement : Control
{
	private static readonly DependencyPropertyKey s_isSelectedKey = RegisterState(nameof(IsSelected));
	private static readonly DependencyPropertyKey s_isSelectionActiveKey = RegisterState(nameof(IsSelectionActive));
	private static readonly DependencyPropertyKey s_isCurrentKey = RegisterState(nameof(IsCurrent));
	private static readonly DependencyPropertyKey s_isMutedKey = RegisterState(nameof(IsMuted));
	private static readonly DependencyPropertyKey s_isReadOnlyKey = RegisterState(nameof(IsReadOnly));

	private static readonly DependencyPropertyKey s_decorationKindKey = DependencyProperty.RegisterReadOnly(
		name: nameof(DecorationKind),
		propertyType: typeof(TreeListDecorationKind),
		ownerType: typeof(TreeListRowElement),
		typeMetadata: new FrameworkPropertyMetadata(TreeListDecorationKind.None)
	);

	/// <summary>Identifies the <see cref="IsSelected"/> dependency property.</summary>
	public static readonly DependencyProperty IsSelectedProperty = s_isSelectedKey.DependencyProperty;

	/// <summary>Identifies the <see cref="IsSelectionActive"/> dependency property.</summary>
	public static readonly DependencyProperty IsSelectionActiveProperty = s_isSelectionActiveKey.DependencyProperty;

	/// <summary>Identifies the <see cref="IsCurrent"/> dependency property.</summary>
	public static readonly DependencyProperty IsCurrentProperty = s_isCurrentKey.DependencyProperty;

	/// <summary>Identifies the <see cref="IsMuted"/> dependency property.</summary>
	public static readonly DependencyProperty IsMutedProperty = s_isMutedKey.DependencyProperty;

	/// <summary>Identifies the <see cref="IsReadOnly"/> dependency property.</summary>
	public static readonly DependencyProperty IsReadOnlyProperty = s_isReadOnlyKey.DependencyProperty;

	/// <summary>Identifies the <see cref="DecorationKind"/> dependency property.</summary>
	public static readonly DependencyProperty DecorationKindProperty = s_decorationKindKey.DependencyProperty;

	private bool _isFocusAnnounced;

	static TreeListRowElement() =>
		DefaultStyleKeyProperty.OverrideMetadata(typeof(TreeListRowElement), new FrameworkPropertyMetadata(typeof(TreeListRowElement)));

	internal TreeListRowElement(TreeListView view) => View = view;

	/// <summary>Whether the row is selected; the list sets it.</summary>
	public bool IsSelected
	{
		get => (bool)GetValue(IsSelectedProperty);
		private set => SetValue(s_isSelectedKey, value);
	}

	/// <summary>
	/// Whether the list has the keyboard focus, which tells a selection that is in use from one that rests;
	/// the list sets it.
	/// </summary>
	public bool IsSelectionActive
	{
		get => (bool)GetValue(IsSelectionActiveProperty);
		private set => SetValue(s_isSelectionActiveKey, value);
	}

	/// <summary>Whether the row is the current one of the list, which the keyboard acts on; the list sets it.</summary>
	public bool IsCurrent
	{
		get => (bool)GetValue(IsCurrentProperty);
		private set => SetValue(s_isCurrentKey, value);
	}

	/// <summary>Whether the row is no item but a loading row or a message; the list sets it.</summary>
	public bool IsMuted
	{
		get => (bool)GetValue(IsMutedProperty);
		private set => SetValue(s_isMutedKey, value);
	}

	/// <summary>
	/// Whether the item of the row is read-only, which the row shows in the font style of
	/// <see cref="TreeListResourceKeys.TreeListRowElementReadOnlyFontStyle"/> (italic by default); the list sets it.
	/// </summary>
	public bool IsReadOnly
	{
		get => (bool)GetValue(IsReadOnlyProperty);
		private set => SetValue(s_isReadOnlyKey, value);
	}

	/// <summary>
	/// The kind that the decoration of the row makes of it, such as <see cref="TreeListDecorationKind.Dimmed"/>;
	/// the list sets it.
	/// </summary>
	public TreeListDecorationKind DecorationKind
	{
		get => (TreeListDecorationKind)GetValue(DecorationKindProperty);
		private set => SetValue(s_decorationKindKey, value);
	}

	/// <inheritdoc/>
	public override void OnApplyTemplate()
	{
		base.OnApplyTemplate();

		AttachParts(
			indent: GetTemplateChild(IndentPartName) as Border,
			expander: GetTemplateChild(ExpanderPartName) as FrameworkElement,
			expanderGlyph: GetTemplateChild(ExpanderGlyphPartName) as ChevronPath,
			icon: GetTemplateChild(IconPartName) as ContentPresenter,
			label: GetTemplateChild(LabelPartName) as StackPanel,
			badge: GetTemplateChild(BadgePartName) as TextBlock
		);
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new TreeListRowAutomationPeer(this);

	private static DependencyPropertyKey RegisterState(string name)
	{
		return DependencyProperty.RegisterReadOnly(
			name,
			propertyType: typeof(bool),
			ownerType: typeof(TreeListRowElement),
			typeMetadata: new FrameworkPropertyMetadata(false)
		);
	}

	// The current row is the focused element for assistive technology while the list has the keyboard focus.
	private void NotifyRowChanged(TreeListRow? previous, TreeListRow? row, bool listHasFocus)
	{
		bool isFocused = row is { IsCurrent: true } && listHasFocus;

		if (UIElementAutomationPeer.FromElement(this) is TreeListRowAutomationPeer peer)
		{
			peer.NotifyRowChanged(previous, row);

			if (isFocused && !_isFocusAnnounced)
				peer.RaiseAutomationEvent(AutomationEvents.AutomationFocusChanged);
		}

		_isFocusAnnounced = isFocused;
	}
}
