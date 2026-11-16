using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;

namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

public static partial class DragAndDropBehavior
{
	/// <summary>Identifies the <c>IsDragSource</c> attached property.</summary>
	public static readonly AttachedProperty<bool> IsDragSourceProperty = AvaloniaProperty.RegisterAttached<Control, bool>(
		"IsDragSource",
		typeof(DragAndDropBehavior),
		defaultValue: false
	);

	/// <summary>
	/// Identifies the <c>IsDropTarget</c> attached property, which sets <c>AllowDrop</c> on the element while it holds.
	/// </summary>
	public static readonly AttachedProperty<bool> IsDropTargetProperty = AvaloniaProperty.RegisterAttached<Control, bool>(
		"IsDropTarget",
		typeof(DragAndDropBehavior),
		defaultValue: false
	);

	/// <summary>Identifies the <c>Hub</c> attached property, which the descendants of an element inherit.</summary>
	public static readonly AttachedProperty<DragHub?> HubProperty = AvaloniaProperty.RegisterAttached<Control, DragHub?>(
		name: "Hub",
		ownerType: typeof(DragAndDropBehavior),
		defaultValue: null,
		inherits: true
	);

	/// <summary>Identifies the <c>SourcePolicy</c> attached property.</summary>
	public static readonly AttachedProperty<IDragSourcePolicy?> SourcePolicyProperty = AvaloniaProperty.RegisterAttached<Control, IDragSourcePolicy?>(
		"SourcePolicy",
		typeof(DragAndDropBehavior)
	);

	/// <summary>Identifies the <c>DropPolicy</c> attached property.</summary>
	public static readonly AttachedProperty<IDropPolicy?> DropPolicyProperty = AvaloniaProperty.RegisterAttached<Control, IDropPolicy?>(
		"DropPolicy",
		typeof(DragAndDropBehavior)
	);

	/// <summary>Identifies the <c>Options</c> attached property.</summary>
	public static readonly AttachedProperty<DragOptions?> OptionsProperty = AvaloniaProperty.RegisterAttached<Control, DragOptions?>(
		"Options",
		typeof(DragAndDropBehavior)
	);

	/// <summary>Identifies the <c>AutoScroll</c> attached property.</summary>
	public static readonly AttachedProperty<bool> AutoScrollProperty = AvaloniaProperty.RegisterAttached<Control, bool>(
		"AutoScroll",
		typeof(DragAndDropBehavior),
		defaultValue: true
	);

	/// <summary>Identifies the <c>Orientation</c> attached property.</summary>
	public static readonly AttachedProperty<Orientation?> OrientationProperty = AvaloniaProperty.RegisterAttached<Control, Orientation?>(
		"Orientation",
		typeof(DragAndDropBehavior)
	);

	/// <summary>Identifies the <c>PreviewTemplate</c> attached property.</summary>
	public static readonly AttachedProperty<IDataTemplate?> PreviewTemplateProperty = AvaloniaProperty.RegisterAttached<Control, IDataTemplate?>(
		"PreviewTemplate",
		typeof(DragAndDropBehavior)
	);

	/// <summary>Identifies the <c>ShowsPreview</c> attached property.</summary>
	public static readonly AttachedProperty<bool> ShowsPreviewProperty = AvaloniaProperty.RegisterAttached<Control, bool>(
		"ShowsPreview",
		typeof(DragAndDropBehavior),
		defaultValue: true
	);

	/// <summary>Identifies the <c>ReordersWithKeys</c> attached property.</summary>
	public static readonly AttachedProperty<bool> ReordersWithKeysProperty = AvaloniaProperty.RegisterAttached<Control, bool>(
		"ReordersWithKeys",
		typeof(DragAndDropBehavior),
		defaultValue: true
	);

	/// <summary>Identifies the <c>ReportFault</c> attached property.</summary>
	public static readonly AttachedProperty<Action<Exception>?> ReportFaultProperty = AvaloniaProperty.RegisterAttached<Control, Action<Exception>?>(
		"ReportFault",
		typeof(DragAndDropBehavior)
	);

	private static readonly AttachedProperty<DragAndDropAttacher?> s_attacherProperty = AvaloniaProperty.RegisterAttached<Control, DragAndDropAttacher?>(
		"Attacher",
		typeof(DragAndDropBehavior)
	);

	static DragAndDropBehavior()
	{
		IsDragSourceProperty.Changed.AddClassHandler<Control>(HandleRoleChanged);
		IsDropTargetProperty.Changed.AddClassHandler<Control>(HandleRoleChanged);
	}

	/// <include file="../../../../shared/docs/DragAndDropBehavior.xml" path="doc/members/member[@name='DragAndDropBehavior.IsDragSource']/*"/>
	public static bool GetIsDragSource(AvaloniaObject element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return element.GetValue(IsDragSourceProperty);
	}

	/// <summary>Sets whether the element starts a drag from a press of the primary button.</summary>
	/// <param name="element">The element.</param>
	/// <param name="value"><see langword="true"/> to make the element a drag source.</param>
	public static void SetIsDragSource(AvaloniaObject element, bool value)
	{
		ArgumentNullException.ThrowIfNull(element);
		element.SetValue(IsDragSourceProperty, value);
	}

	/// <include file="../../../../shared/docs/DragAndDropBehavior.xml" path="doc/members/member[@name='DragAndDropBehavior.IsDropTarget']/*"/>
	public static bool GetIsDropTarget(AvaloniaObject element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return element.GetValue(IsDropTargetProperty);
	}

	/// <summary>Sets whether the element takes drops.</summary>
	/// <param name="element">The element.</param>
	/// <param name="value"><see langword="true"/> to make the element a drop target.</param>
	public static void SetIsDropTarget(AvaloniaObject element, bool value)
	{
		ArgumentNullException.ThrowIfNull(element);
		element.SetValue(IsDropTargetProperty, value);
	}

	/// <include file="../../../../shared/docs/DragAndDropBehavior.xml" path="doc/members/member[@name='DragAndDropBehavior.Hub']/*"/>
	public static DragHub? GetHub(AvaloniaObject element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return element.GetValue(HubProperty);
	}

	/// <summary>Sets the hub that holds the drags of the element and of the elements below it.</summary>
	/// <param name="element">The element.</param>
	/// <param name="value">The hub, or <see langword="null"/> to clear it.</param>
	public static void SetHub(AvaloniaObject element, DragHub? value)
	{
		ArgumentNullException.ThrowIfNull(element);
		element.SetValue(HubProperty, value);
	}

	/// <include file="../../../../shared/docs/DragAndDropBehavior.xml" path="doc/members/member[@name='DragAndDropBehavior.SourcePolicy']/*"/>
	public static IDragSourcePolicy? GetSourcePolicy(AvaloniaObject element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return element.GetValue(SourcePolicyProperty);
	}

	/// <summary>Sets what the element lets the user drag out.</summary>
	/// <param name="element">The element.</param>
	/// <param name="value">The policy, or <see langword="null"/> for the default.</param>
	public static void SetSourcePolicy(AvaloniaObject element, IDragSourcePolicy? value)
	{
		ArgumentNullException.ThrowIfNull(element);
		element.SetValue(SourcePolicyProperty, value);
	}

	/// <include file="../../../../shared/docs/DragAndDropBehavior.xml" path="doc/members/member[@name='DragAndDropBehavior.DropPolicy']/*"/>
	public static IDropPolicy? GetDropPolicy(AvaloniaObject element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return element.GetValue(DropPolicyProperty);
	}

	/// <summary>Sets what the element accepts.</summary>
	/// <param name="element">The element.</param>
	/// <param name="value">The policy, or <see langword="null"/> for the default.</param>
	public static void SetDropPolicy(AvaloniaObject element, IDropPolicy? value)
	{
		ArgumentNullException.ThrowIfNull(element);
		element.SetValue(DropPolicyProperty, value);
	}

	/// <include file="../../../../shared/docs/DragAndDropBehavior.xml" path="doc/members/member[@name='DragAndDropBehavior.Options']/*"/>
	public static DragOptions? GetOptions(AvaloniaObject element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return element.GetValue(OptionsProperty);
	}

	/// <summary>
	/// Sets the keys that turn a move into a copy or a link and the pause before a hovered container expands.
	/// </summary>
	/// <param name="element">The element.</param>
	/// <param name="value">The options, or <see langword="null"/> for <see cref="DragOptions.Default"/>.</param>
	public static void SetOptions(AvaloniaObject element, DragOptions? value)
	{
		ArgumentNullException.ThrowIfNull(element);
		element.SetValue(OptionsProperty, value);
	}

	/// <include file="../../../../shared/docs/DragAndDropBehavior.xml" path="doc/members/member[@name='DragAndDropBehavior.AutoScroll']/*"/>
	public static bool GetAutoScroll(AvaloniaObject element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return element.GetValue(AutoScrollProperty);
	}

	/// <summary>
	/// Sets whether an items control scrolls while the pointer is near its edge during a drag over it.
	/// </summary>
	/// <param name="element">The element.</param>
	/// <param name="value"><see langword="true"/> to scroll.</param>
	public static void SetAutoScroll(AvaloniaObject element, bool value)
	{
		ArgumentNullException.ThrowIfNull(element);
		element.SetValue(AutoScrollProperty, value);
	}

	/// <include file="../../../../shared/docs/DragAndDropBehavior.xml" path="doc/members/member[@name='DragAndDropBehavior.Orientation']/*"/>
	public static Orientation? GetOrientation(AvaloniaObject element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return element.GetValue(OrientationProperty);
	}

	/// <summary>Sets the axis of the items.</summary>
	/// <param name="element">The element.</param>
	/// <param name="value">The orientation, or <see langword="null"/> to read it from the panel.</param>
	public static void SetOrientation(AvaloniaObject element, Orientation? value)
	{
		ArgumentNullException.ThrowIfNull(element);
		element.SetValue(OrientationProperty, value);
	}

	/// <include file="../../../../shared/docs/DragAndDropBehavior.xml" path="doc/members/member[@name='DragAndDropBehavior.PreviewTemplate']/*"/>
	public static IDataTemplate? GetPreviewTemplate(AvaloniaObject element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return element.GetValue(PreviewTemplateProperty);
	}

	/// <summary>Sets the content template of the drag preview.</summary>
	/// <param name="element">The element.</param>
	/// <param name="value">The template, or <see langword="null"/> for the default.</param>
	public static void SetPreviewTemplate(AvaloniaObject element, IDataTemplate? value)
	{
		ArgumentNullException.ThrowIfNull(element);
		element.SetValue(PreviewTemplateProperty, value);
	}

	/// <include file="../../../../shared/docs/DragAndDropBehavior.xml" path="doc/members/member[@name='DragAndDropBehavior.ShowsPreview']/*"/>
	public static bool GetShowsPreview(AvaloniaObject element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return element.GetValue(ShowsPreviewProperty);
	}

	/// <summary>Sets whether the source shows a preview that follows the pointer.</summary>
	/// <param name="element">The element.</param>
	/// <param name="value"><see langword="true"/> to show a preview.</param>
	public static void SetShowsPreview(AvaloniaObject element, bool value)
	{
		ArgumentNullException.ThrowIfNull(element);
		element.SetValue(ShowsPreviewProperty, value);
	}

	/// <include file="../../../../shared/docs/DragAndDropBehavior.xml" path="doc/members/member[@name='DragAndDropBehavior.ReordersWithKeys']/*"/>
	public static bool GetReordersWithKeys(AvaloniaObject element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return element.GetValue(ReordersWithKeysProperty);
	}

	/// <summary>Sets whether Alt+Up and Alt+Down move the selected items of a list by one place.</summary>
	/// <param name="element">The element.</param>
	/// <param name="value"><see langword="true"/> to move the items with the keys.</param>
	public static void SetReordersWithKeys(AvaloniaObject element, bool value)
	{
		ArgumentNullException.ThrowIfNull(element);
		element.SetValue(ReordersWithKeysProperty, value);
	}

	/// <include file="../../../../shared/docs/DragAndDropBehavior.xml" path="doc/members/member[@name='DragAndDropBehavior.ReportFault']/*"/>
	public static Action<Exception>? GetReportFault(AvaloniaObject element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return element.GetValue(ReportFaultProperty);
	}

	/// <summary>Sets what receives each failure the behavior contained.</summary>
	/// <param name="element">The element.</param>
	/// <param name="value">The callback, or <see langword="null"/> to drop the failures.</param>
	public static void SetReportFault(AvaloniaObject element, Action<Exception>? value)
	{
		ArgumentNullException.ThrowIfNull(element);
		element.SetValue(ReportFaultProperty, value);
	}

	internal static DragAndDropAttacher? GetAttacher(Control element) => element.GetValue(s_attacherProperty);

	private static void SetAttacher(Control element, DragAndDropAttacher? attacher) => element.SetValue(s_attacherProperty, attacher);

	private static void HandleRoleChanged(Control element, AvaloniaPropertyChangedEventArgs e) => Refresh(element);
}
