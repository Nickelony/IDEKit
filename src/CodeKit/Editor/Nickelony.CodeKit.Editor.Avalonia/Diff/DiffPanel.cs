using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Nickelony.CodeKit.Editor.Diff;
using Nickelony.Toolkit.Theming.Avalonia;

namespace Nickelony.CodeKit.Editor.Avalonia.Diff;

public sealed partial class DiffPanel : TemplatedControl
{
	/// <summary>Identifies the <see cref="Layout"/> styled property.</summary>
	public static readonly StyledProperty<DiffLayoutMode> LayoutProperty = AvaloniaProperty.Register<DiffPanel, DiffLayoutMode>(
		nameof(Layout),
		DiffLayoutMode.SideBySide
	);

	/// <summary>Identifies the <see cref="Labels"/> styled property.</summary>
	public static readonly StyledProperty<DiffPanelLabels> LabelsProperty = AvaloniaProperty.Register<DiffPanel, DiffPanelLabels>(
		nameof(Labels),
		DiffPanelLabels.Default,
		validate: static value => value is not null
	);

	static DiffPanel()
	{
		FocusableProperty.OverrideDefaultValue<DiffPanel>(false);

		LabelsProperty.Changed.AddClassHandler<DiffPanel>(static (panel, _) => panel.HandleLabelsChanged());

		LayoutProperty.Changed.AddClassHandler<DiffPanel>(
			static (panel, _) =>
			{
				panel.UpdateLayoutState();
				panel.HandleLayoutChanged();
			}
		);
	}

	/// <summary>
	/// How the two texts are arranged, and a theme selects <c>:inline</c> for the inline layout;
	/// defaults to <see cref="DiffLayoutMode.SideBySide"/>.
	/// </summary>
	public DiffLayoutMode Layout
	{
		get => GetValue(LayoutProperty);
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
		get => GetValue(LabelsProperty);
		set => SetValue(LabelsProperty, value);
	}

	/// <inheritdoc/>
	protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
	{
		base.OnApplyTemplate(e);

		CountTemplate();

		AttachParts(
			originalHost: e.NameScope.Find<ContentPresenter>(OriginalEditorHostPartName),
			modifiedHost: e.NameScope.Find<ContentPresenter>(ModifiedEditorHostPartName),
			inlineHost: e.NameScope.Find<ContentPresenter>(InlineEditorHostPartName)
		);
	}

	/// <inheritdoc/>
	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		MissingTemplateReporter.ReportIfMissing(this, EditorResourceKeys.ThemeUri);
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new DiffPanelAutomationPeer(this);

	private void UpdateLayoutState() => PseudoClasses.Set(":inline", Layout == DiffLayoutMode.Inline);

	private sealed class DiffPanelAutomationPeer(DiffPanel owner) : ControlAutomationPeer(owner)
	{
		protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

		protected override string GetClassNameCore() => nameof(DiffPanel);

		protected override string? GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : owner.Labels.AutomationName;
	}
}
