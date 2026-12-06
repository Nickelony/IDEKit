using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using Nickelony.CodeKit.Editor.Diff;

namespace Nickelony.CodeKit.Editor.Wpf.Diff;

public sealed partial class DiffPanel : Control
{
	/// <summary>Identifies the <see cref="Layout"/> dependency property.</summary>
	public static readonly DependencyProperty LayoutProperty = DependencyProperty.Register(
		name: nameof(Layout),
		propertyType: typeof(DiffLayoutMode),
		ownerType: typeof(DiffPanel),
		typeMetadata: new FrameworkPropertyMetadata(DiffLayoutMode.SideBySide, (sender, _) => ((DiffPanel)sender).HandleLayoutChanged())
	);

	/// <summary>Identifies the <see cref="Labels"/> dependency property.</summary>
	public static readonly DependencyProperty LabelsProperty = DependencyProperty.Register(
		name: nameof(Labels),
		propertyType: typeof(DiffPanelLabels),
		ownerType: typeof(DiffPanel),
		typeMetadata: new FrameworkPropertyMetadata(DiffPanelLabels.Default, static (panel, _) => ((DiffPanel)panel).HandleLabelsChanged()),
		validateValueCallback: static value => value is not null
	);

	static DiffPanel()
	{
		DefaultStyleKeyProperty.OverrideMetadata(typeof(DiffPanel), new FrameworkPropertyMetadata(typeof(DiffPanel)));
		FocusableProperty.OverrideMetadata(typeof(DiffPanel), new FrameworkPropertyMetadata(false));
	}

	/// <summary>
	/// How the two texts are arranged, and a template
	/// triggers on it; defaults to <see cref="DiffLayoutMode.SideBySide"/>.
	/// </summary>
	public DiffLayoutMode Layout
	{
		get => (DiffLayoutMode)GetValue(LayoutProperty);
		set => SetValue(LayoutProperty, value);
	}

	/// <summary>
	/// The names that assistive technology reads for the panel and for its two hunk gutters;
	/// defaults to <see cref="DiffPanelLabels.Default"/>.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// A change applies to the panel at once. An automation name that the host set on the panel itself outranks the name
	/// of the labels.
	/// </remarks>
	public DiffPanelLabels Labels
	{
		get => (DiffPanelLabels)GetValue(LabelsProperty);
		set => SetValue(LabelsProperty, value);
	}

	/// <inheritdoc/>
	public override void OnApplyTemplate()
	{
		base.OnApplyTemplate();

		CountTemplate();

		AttachParts(
			originalHost: GetTemplateChild(OriginalEditorHostPartName) as ContentPresenter,
			modifiedHost: GetTemplateChild(ModifiedEditorHostPartName) as ContentPresenter,
			inlineHost: GetTemplateChild(InlineEditorHostPartName) as ContentPresenter
		);
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new DiffPanelAutomationPeer(this);

	private sealed class DiffPanelAutomationPeer(DiffPanel owner) : FrameworkElementAutomationPeer(owner)
	{
		protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

		protected override string GetClassNameCore() => nameof(DiffPanel);

		protected override string GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : owner.Labels.AutomationName;
	}
}
