using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using Nickelony.CodeKit.Editor.Diff;

namespace Nickelony.CodeKit.Editor.Wpf.Diff;

public sealed partial class MergePanel : Control
{
	/// <summary>Identifies the <see cref="ShowBase"/> dependency property.</summary>
	public static readonly DependencyProperty ShowBaseProperty = DependencyProperty.Register(
		name: nameof(ShowBase),
		propertyType: typeof(bool),
		ownerType: typeof(MergePanel),
		typeMetadata: new FrameworkPropertyMetadata(false, (sender, _) => ((MergePanel)sender).UpdateBaseColumn())
	);

	/// <summary>Identifies the <see cref="IncomingTitle"/> dependency property.</summary>
	public static readonly DependencyProperty IncomingTitleProperty = RegisterTitle(nameof(IncomingTitle), "Incoming");

	/// <summary>Identifies the <see cref="CurrentTitle"/> dependency property.</summary>
	public static readonly DependencyProperty CurrentTitleProperty = RegisterTitle(nameof(CurrentTitle), "Current");

	/// <summary>Identifies the <see cref="BaseTitle"/> dependency property.</summary>
	public static readonly DependencyProperty BaseTitleProperty = RegisterTitle(nameof(BaseTitle), "Base");

	/// <summary>Identifies the <see cref="ResultTitle"/> dependency property.</summary>
	public static readonly DependencyProperty ResultTitleProperty = RegisterTitle(nameof(ResultTitle), "Result");

	/// <summary>Identifies the <see cref="Labels"/> dependency property.</summary>
	public static readonly DependencyProperty LabelsProperty = DependencyProperty.Register(
		name: nameof(Labels),
		propertyType: typeof(MergePanelLabels),
		ownerType: typeof(MergePanel),
		typeMetadata: new FrameworkPropertyMetadata(MergePanelLabels.Default, static (panel, _) => ((MergePanel)panel).HandleLabelsChanged()),
		validateValueCallback: static value => value is not null
	);

	static MergePanel()
	{
		DefaultStyleKeyProperty.OverrideMetadata(typeof(MergePanel), new FrameworkPropertyMetadata(typeof(MergePanel)));
		FocusableProperty.OverrideMetadata(typeof(MergePanel), new FrameworkPropertyMetadata(false));
	}

	/// <summary>
	/// Whether the base shows as a third editor beside the two sides, and a template
	/// triggers on it; defaults to <see langword="false"/>.
	/// </summary>
	public bool ShowBase
	{
		get => (bool)GetValue(ShowBaseProperty);
		set => SetValue(ShowBaseProperty, value);
	}

	/// <summary>The caption above the incoming editor; defaults to <c>Incoming</c>.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public string IncomingTitle
	{
		get => (string)GetValue(IncomingTitleProperty);
		set => SetValue(IncomingTitleProperty, value ?? throw new ArgumentNullException(nameof(value)));
	}

	/// <summary>The caption above the current editor; defaults to <c>Current</c>.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public string CurrentTitle
	{
		get => (string)GetValue(CurrentTitleProperty);
		set => SetValue(CurrentTitleProperty, value ?? throw new ArgumentNullException(nameof(value)));
	}

	/// <summary>The caption above the base editor; defaults to <c>Base</c>.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public string BaseTitle
	{
		get => (string)GetValue(BaseTitleProperty);
		set => SetValue(BaseTitleProperty, value ?? throw new ArgumentNullException(nameof(value)));
	}

	/// <summary>The caption above the result editor; defaults to <c>Result</c>.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public string ResultTitle
	{
		get => (string)GetValue(ResultTitleProperty);
		set => SetValue(ResultTitleProperty, value ?? throw new ArgumentNullException(nameof(value)));
	}

	/// <summary>
	/// The names that assistive technology reads for the panel and for its two conflict gutters;
	/// defaults to <see cref="MergePanelLabels.Default"/>.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// A change applies to the panel at once. An automation name that the host set on the panel itself outranks the name
	/// of the labels.
	/// </remarks>
	public MergePanelLabels Labels
	{
		get => (MergePanelLabels)GetValue(LabelsProperty);
		set => SetValue(LabelsProperty, value);
	}

	/// <inheritdoc/>
	public override void OnApplyTemplate()
	{
		base.OnApplyTemplate();

		CountTemplate();

		AttachParts(
			incomingHost: GetTemplateChild(IncomingEditorHostPartName) as ContentPresenter,
			currentHost: GetTemplateChild(CurrentEditorHostPartName) as ContentPresenter,
			baseHost: GetTemplateChild(BaseEditorHostPartName) as ContentPresenter,
			resultHost: GetTemplateChild(ResultEditorHostPartName) as ContentPresenter,
			sides: GetTemplateChild(SidesPartName) as Grid
		);
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new MergePanelAutomationPeer(this);

	private static DependencyProperty RegisterTitle(string name, string defaultValue)
	{
		return DependencyProperty.Register(
			name,
			propertyType: typeof(string),
			ownerType: typeof(MergePanel),
			typeMetadata: new FrameworkPropertyMetadata(defaultValue),
			validateValueCallback: static value => value is not null
		);
	}

	private sealed class MergePanelAutomationPeer(MergePanel owner) : FrameworkElementAutomationPeer(owner)
	{
		protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

		protected override string GetClassNameCore() => nameof(MergePanel);

		protected override string GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : owner.Labels.AutomationName;
	}
}
