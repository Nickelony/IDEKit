using System.Windows;
using System.Windows.Controls;

namespace Nickelony.Toolkit.DragAndDrop.Wpf;

public static partial class DragAndDropBehavior
{
	/// <summary>Identifies the <c>IsDragSource</c> attached property.</summary>
	public static readonly DependencyProperty IsDragSourceProperty = DependencyProperty.RegisterAttached(
		name: "IsDragSource",
		propertyType: typeof(bool),
		ownerType: typeof(DragAndDropBehavior),
		defaultMetadata: new PropertyMetadata(false, HandleRoleChanged)
	);

	/// <summary>
	/// Identifies the <c>IsDropTarget</c> attached property, which sets <c>AllowDrop</c> on the element while it holds.
	/// </summary>
	public static readonly DependencyProperty IsDropTargetProperty = DependencyProperty.RegisterAttached(
		name: "IsDropTarget",
		propertyType: typeof(bool),
		ownerType: typeof(DragAndDropBehavior),
		defaultMetadata: new PropertyMetadata(false, HandleRoleChanged)
	);

	/// <summary>Identifies the <c>Hub</c> attached property, which the descendants of an element inherit.</summary>
	public static readonly DependencyProperty HubProperty = DependencyProperty.RegisterAttached(
		name: "Hub",
		propertyType: typeof(DragHub),
		ownerType: typeof(DragAndDropBehavior),
		defaultMetadata: new FrameworkPropertyMetadata(defaultValue: null, FrameworkPropertyMetadataOptions.Inherits)
	);

	/// <summary>Identifies the <c>SourcePolicy</c> attached property.</summary>
	public static readonly DependencyProperty SourcePolicyProperty = DependencyProperty.RegisterAttached(
		name: "SourcePolicy",
		propertyType: typeof(IDragSourcePolicy),
		ownerType: typeof(DragAndDropBehavior),
		defaultMetadata: new PropertyMetadata(null)
	);

	/// <summary>Identifies the <c>DropPolicy</c> attached property.</summary>
	public static readonly DependencyProperty DropPolicyProperty = DependencyProperty.RegisterAttached(
		name: "DropPolicy",
		propertyType: typeof(IDropPolicy),
		ownerType: typeof(DragAndDropBehavior),
		defaultMetadata: new PropertyMetadata(null)
	);

	/// <summary>Identifies the <c>Options</c> attached property.</summary>
	public static readonly DependencyProperty OptionsProperty = DependencyProperty.RegisterAttached(
		name: "Options",
		propertyType: typeof(DragOptions),
		ownerType: typeof(DragAndDropBehavior),
		defaultMetadata: new PropertyMetadata(null)
	);

	/// <summary>Identifies the <c>AutoScroll</c> attached property.</summary>
	public static readonly DependencyProperty AutoScrollProperty = DependencyProperty.RegisterAttached(
		name: "AutoScroll",
		propertyType: typeof(bool),
		ownerType: typeof(DragAndDropBehavior),
		defaultMetadata: new PropertyMetadata(true)
	);

	/// <summary>Identifies the <c>Orientation</c> attached property.</summary>
	public static readonly DependencyProperty OrientationProperty = DependencyProperty.RegisterAttached(
		name: "Orientation",
		propertyType: typeof(Orientation?),
		ownerType: typeof(DragAndDropBehavior),
		defaultMetadata: new PropertyMetadata(null)
	);

	/// <summary>Identifies the <c>PreviewTemplate</c> attached property.</summary>
	public static readonly DependencyProperty PreviewTemplateProperty = DependencyProperty.RegisterAttached(
		name: "PreviewTemplate",
		propertyType: typeof(DataTemplate),
		ownerType: typeof(DragAndDropBehavior),
		defaultMetadata: new PropertyMetadata(null)
	);

	/// <summary>Identifies the <c>ShowsPreview</c> attached property.</summary>
	public static readonly DependencyProperty ShowsPreviewProperty = DependencyProperty.RegisterAttached(
		name: "ShowsPreview",
		propertyType: typeof(bool),
		ownerType: typeof(DragAndDropBehavior),
		defaultMetadata: new PropertyMetadata(true)
	);

	/// <summary>Identifies the <c>ReordersWithKeys</c> attached property.</summary>
	public static readonly DependencyProperty ReordersWithKeysProperty = DependencyProperty.RegisterAttached(
		name: "ReordersWithKeys",
		propertyType: typeof(bool),
		ownerType: typeof(DragAndDropBehavior),
		defaultMetadata: new PropertyMetadata(true)
	);

	/// <summary>Identifies the <c>ReportFault</c> attached property.</summary>
	public static readonly DependencyProperty ReportFaultProperty = DependencyProperty.RegisterAttached(
		name: "ReportFault",
		propertyType: typeof(Action<Exception>),
		ownerType: typeof(DragAndDropBehavior),
		defaultMetadata: new PropertyMetadata(null)
	);

	private static readonly DependencyProperty s_attacherProperty = DependencyProperty.RegisterAttached(
		name: "Attacher",
		propertyType: typeof(DragAndDropAttacher),
		ownerType: typeof(DragAndDropBehavior),
		defaultMetadata: new PropertyMetadata(null)
	);

	/// <include file="../../../../shared/docs/DragAndDropBehavior.xml" path="doc/members/member[@name='DragAndDropBehavior.IsDragSource']/*"/>
	public static bool GetIsDragSource(DependencyObject element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return (bool)element.GetValue(IsDragSourceProperty);
	}

	/// <summary>Sets whether the element starts a drag from a press of the primary button.</summary>
	/// <param name="element">The element that starts drags.</param>
	/// <param name="value"><see langword="true"/> to make the element a drag source.</param>
	public static void SetIsDragSource(DependencyObject element, bool value)
	{
		ArgumentNullException.ThrowIfNull(element);
		element.SetValue(IsDragSourceProperty, value);
	}

	/// <include file="../../../../shared/docs/DragAndDropBehavior.xml" path="doc/members/member[@name='DragAndDropBehavior.IsDropTarget']/*"/>
	public static bool GetIsDropTarget(DependencyObject element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return (bool)element.GetValue(IsDropTargetProperty);
	}

	/// <summary>Sets whether the element takes drops.</summary>
	/// <param name="element">The element that takes drops.</param>
	/// <param name="value"><see langword="true"/> to make the element a drop target.</param>
	public static void SetIsDropTarget(DependencyObject element, bool value)
	{
		ArgumentNullException.ThrowIfNull(element);
		element.SetValue(IsDropTargetProperty, value);
	}

	/// <include file="../../../../shared/docs/DragAndDropBehavior.xml" path="doc/members/member[@name='DragAndDropBehavior.Hub']/*"/>
	public static DragHub? GetHub(DependencyObject element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return (DragHub?)element.GetValue(HubProperty);
	}

	/// <summary>Sets the hub that holds the drags of the element and of the elements below it.</summary>
	/// <param name="element">The element whose drags the hub holds.</param>
	/// <param name="value">The hub, or <see langword="null"/> to clear it.</param>
	public static void SetHub(DependencyObject element, DragHub? value)
	{
		ArgumentNullException.ThrowIfNull(element);
		element.SetValue(HubProperty, value);
	}

	/// <include file="../../../../shared/docs/DragAndDropBehavior.xml" path="doc/members/member[@name='DragAndDropBehavior.SourcePolicy']/*"/>
	public static IDragSourcePolicy? GetSourcePolicy(DependencyObject element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return (IDragSourcePolicy?)element.GetValue(SourcePolicyProperty);
	}

	/// <summary>Sets what the element lets the user drag out.</summary>
	/// <param name="element">The element whose drags the policy decides.</param>
	/// <param name="value">The policy, or <see langword="null"/> for the default.</param>
	public static void SetSourcePolicy(DependencyObject element, IDragSourcePolicy? value)
	{
		ArgumentNullException.ThrowIfNull(element);
		element.SetValue(SourcePolicyProperty, value);
	}

	/// <include file="../../../../shared/docs/DragAndDropBehavior.xml" path="doc/members/member[@name='DragAndDropBehavior.DropPolicy']/*"/>
	public static IDropPolicy? GetDropPolicy(DependencyObject element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return (IDropPolicy?)element.GetValue(DropPolicyProperty);
	}

	/// <summary>Sets what the element accepts.</summary>
	/// <param name="element">The element whose drops the policy decides.</param>
	/// <param name="value">The policy, or <see langword="null"/> for the default.</param>
	public static void SetDropPolicy(DependencyObject element, IDropPolicy? value)
	{
		ArgumentNullException.ThrowIfNull(element);
		element.SetValue(DropPolicyProperty, value);
	}

	/// <include file="../../../../shared/docs/DragAndDropBehavior.xml" path="doc/members/member[@name='DragAndDropBehavior.Options']/*"/>
	public static DragOptions? GetOptions(DependencyObject element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return (DragOptions?)element.GetValue(OptionsProperty);
	}

	/// <summary>
	/// Sets the keys that turn a move into a copy or a link and the pause before a hovered container expands.
	/// </summary>
	/// <param name="element">The element whose drags the options govern.</param>
	/// <param name="value">The options, or <see langword="null"/> for <see cref="DragOptions.Default"/>.</param>
	public static void SetOptions(DependencyObject element, DragOptions? value)
	{
		ArgumentNullException.ThrowIfNull(element);
		element.SetValue(OptionsProperty, value);
	}

	/// <include file="../../../../shared/docs/DragAndDropBehavior.xml" path="doc/members/member[@name='DragAndDropBehavior.AutoScroll']/*"/>
	public static bool GetAutoScroll(DependencyObject element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return (bool)element.GetValue(AutoScrollProperty);
	}

	/// <summary>
	/// Sets whether an items control scrolls while the pointer is near its edge during a drag over it.
	/// </summary>
	/// <param name="element">The items control that scrolls during a drag.</param>
	/// <param name="value"><see langword="true"/> to scroll.</param>
	public static void SetAutoScroll(DependencyObject element, bool value)
	{
		ArgumentNullException.ThrowIfNull(element);
		element.SetValue(AutoScrollProperty, value);
	}

	/// <include file="../../../../shared/docs/DragAndDropBehavior.xml" path="doc/members/member[@name='DragAndDropBehavior.Orientation']/*"/>
	public static Orientation? GetOrientation(DependencyObject element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return (Orientation?)element.GetValue(OrientationProperty);
	}

	/// <summary>Sets the axis of the items.</summary>
	/// <param name="element">The element whose items lie along the axis.</param>
	/// <param name="value">The orientation, or <see langword="null"/> to read it from the panel.</param>
	public static void SetOrientation(DependencyObject element, Orientation? value)
	{
		ArgumentNullException.ThrowIfNull(element);
		element.SetValue(OrientationProperty, value);
	}

	/// <include file="../../../../shared/docs/DragAndDropBehavior.xml" path="doc/members/member[@name='DragAndDropBehavior.PreviewTemplate']/*"/>
	public static DataTemplate? GetPreviewTemplate(DependencyObject element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return (DataTemplate?)element.GetValue(PreviewTemplateProperty);
	}

	/// <summary>Sets the content template of the drag preview.</summary>
	/// <param name="element">The element whose drag preview the template draws.</param>
	/// <param name="value">The template, or <see langword="null"/> for the default.</param>
	public static void SetPreviewTemplate(DependencyObject element, DataTemplate? value)
	{
		ArgumentNullException.ThrowIfNull(element);
		element.SetValue(PreviewTemplateProperty, value);
	}

	/// <include file="../../../../shared/docs/DragAndDropBehavior.xml" path="doc/members/member[@name='DragAndDropBehavior.ShowsPreview']/*"/>
	public static bool GetShowsPreview(DependencyObject element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return (bool)element.GetValue(ShowsPreviewProperty);
	}

	/// <summary>Sets whether the source shows a preview that follows the pointer.</summary>
	/// <param name="element">The element whose drags show a preview.</param>
	/// <param name="value"><see langword="true"/> to show a preview.</param>
	public static void SetShowsPreview(DependencyObject element, bool value)
	{
		ArgumentNullException.ThrowIfNull(element);
		element.SetValue(ShowsPreviewProperty, value);
	}

	/// <include file="../../../../shared/docs/DragAndDropBehavior.xml" path="doc/members/member[@name='DragAndDropBehavior.ReordersWithKeys']/*"/>
	public static bool GetReordersWithKeys(DependencyObject element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return (bool)element.GetValue(ReordersWithKeysProperty);
	}

	/// <summary>Sets whether Alt+Up and Alt+Down move the selected items of a list by one place.</summary>
	/// <param name="element">The items control whose selected items the keys move.</param>
	/// <param name="value"><see langword="true"/> to move the items with the keys.</param>
	public static void SetReordersWithKeys(DependencyObject element, bool value)
	{
		ArgumentNullException.ThrowIfNull(element);
		element.SetValue(ReordersWithKeysProperty, value);
	}

	/// <include file="../../../../shared/docs/DragAndDropBehavior.xml" path="doc/members/member[@name='DragAndDropBehavior.ReportFault']/*"/>
	public static Action<Exception>? GetReportFault(DependencyObject element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return (Action<Exception>?)element.GetValue(ReportFaultProperty);
	}

	/// <summary>Sets what receives each failure the behavior contained.</summary>
	/// <param name="element">The element whose failures the callback receives.</param>
	/// <param name="value">The callback, or <see langword="null"/> to drop the failures.</param>
	public static void SetReportFault(DependencyObject element, Action<Exception>? value)
	{
		ArgumentNullException.ThrowIfNull(element);
		element.SetValue(ReportFaultProperty, value);
	}

	internal static DragAndDropAttacher? GetAttacher(FrameworkElement element) => (DragAndDropAttacher?)element.GetValue(s_attacherProperty);

	private static void SetAttacher(FrameworkElement element, DragAndDropAttacher? attacher) => element.SetValue(s_attacherProperty, attacher);

	private static void HandleRoleChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
	{
		if (sender is FrameworkElement element)
			Refresh(element);
	}
}
