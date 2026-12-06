using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Nickelony.CodeKit.Editor.Diff;
using Nickelony.Toolkit.Theming.Avalonia;

namespace Nickelony.CodeKit.Editor.Avalonia.Diff;

public sealed partial class MergePanel : TemplatedControl
{
	/// <summary>Identifies the <see cref="ShowBase"/> styled property.</summary>
	public static readonly StyledProperty<bool> ShowBaseProperty = AvaloniaProperty.Register<MergePanel, bool>(nameof(ShowBase));

	/// <summary>Identifies the <see cref="IncomingTitle"/> styled property.</summary>
	public static readonly StyledProperty<string> IncomingTitleProperty = AvaloniaProperty.Register<MergePanel, string>(
		nameof(IncomingTitle),
		"Incoming",
		validate: static value => value is not null
	);

	/// <summary>Identifies the <see cref="CurrentTitle"/> styled property.</summary>
	public static readonly StyledProperty<string> CurrentTitleProperty = AvaloniaProperty.Register<MergePanel, string>(
		nameof(CurrentTitle),
		"Current",
		validate: static value => value is not null
	);

	/// <summary>Identifies the <see cref="BaseTitle"/> styled property.</summary>
	public static readonly StyledProperty<string> BaseTitleProperty = AvaloniaProperty.Register<MergePanel, string>(
		nameof(BaseTitle),
		"Base",
		validate: static value => value is not null
	);

	/// <summary>Identifies the <see cref="ResultTitle"/> styled property.</summary>
	public static readonly StyledProperty<string> ResultTitleProperty = AvaloniaProperty.Register<MergePanel, string>(
		nameof(ResultTitle),
		"Result",
		validate: static value => value is not null
	);

	/// <summary>Identifies the <see cref="Labels"/> styled property.</summary>
	public static readonly StyledProperty<MergePanelLabels> LabelsProperty = AvaloniaProperty.Register<MergePanel, MergePanelLabels>(
		nameof(Labels),
		MergePanelLabels.Default,
		validate: static value => value is not null
	);

	static MergePanel()
	{
		FocusableProperty.OverrideDefaultValue<MergePanel>(false);

		LabelsProperty.Changed.AddClassHandler<MergePanel>(static (panel, _) => panel.HandleLabelsChanged());

		ShowBaseProperty.Changed.AddClassHandler<MergePanel>(
			static (panel, e) =>
			{
				panel.PseudoClasses.Set(":show-base", e.NewValue is true);
				panel.UpdateBaseColumn();
			}
		);
	}

	/// <summary>
	/// Whether the base shows as a third editor beside the two sides, and a theme selects <c>:show-base</c>;
	/// defaults to <see langword="false"/>.
	/// </summary>
	public bool ShowBase
	{
		get => GetValue(ShowBaseProperty);
		set => SetValue(ShowBaseProperty, value);
	}

	/// <summary>The caption above the incoming editor; defaults to <c>Incoming</c>.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public string IncomingTitle
	{
		get => GetValue(IncomingTitleProperty);
		set => SetValue(IncomingTitleProperty, value ?? throw new ArgumentNullException(nameof(value)));
	}

	/// <summary>The caption above the current editor; defaults to <c>Current</c>.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public string CurrentTitle
	{
		get => GetValue(CurrentTitleProperty);
		set => SetValue(CurrentTitleProperty, value ?? throw new ArgumentNullException(nameof(value)));
	}

	/// <summary>The caption above the base editor; defaults to <c>Base</c>.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public string BaseTitle
	{
		get => GetValue(BaseTitleProperty);
		set => SetValue(BaseTitleProperty, value ?? throw new ArgumentNullException(nameof(value)));
	}

	/// <summary>The caption above the result editor; defaults to <c>Result</c>.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public string ResultTitle
	{
		get => GetValue(ResultTitleProperty);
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
		get => GetValue(LabelsProperty);
		set => SetValue(LabelsProperty, value);
	}

	/// <inheritdoc/>
	protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
	{
		base.OnApplyTemplate(e);

		CountTemplate();

		AttachParts(
			incomingHost: e.NameScope.Find<ContentPresenter>(IncomingEditorHostPartName),
			currentHost: e.NameScope.Find<ContentPresenter>(CurrentEditorHostPartName),
			baseHost: e.NameScope.Find<ContentPresenter>(BaseEditorHostPartName),
			resultHost: e.NameScope.Find<ContentPresenter>(ResultEditorHostPartName),
			sides: e.NameScope.Find<Grid>(SidesPartName)
		);
	}

	/// <inheritdoc/>
	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		MissingTemplateReporter.ReportIfMissing(this, EditorResourceKeys.ThemeUri);
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new MergePanelAutomationPeer(this);

	private sealed class MergePanelAutomationPeer(MergePanel owner) : ControlAutomationPeer(owner)
	{
		protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

		protected override string GetClassNameCore() => nameof(MergePanel);

		protected override string? GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : owner.Labels.AutomationName;
	}
}
