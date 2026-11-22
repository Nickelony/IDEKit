using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Nickelony.CodeKit.Documents.Views.Review;
using Nickelony.Toolkit.Theming.Avalonia;

namespace Nickelony.CodeKit.Documents.Views.Avalonia;

public sealed partial class ChangeReviewPanel : TemplatedControl
{
	/// <summary>Identifies the <see cref="StatusText"/> direct property.</summary>
	public static readonly DirectProperty<ChangeReviewPanel, string> StatusTextProperty = AvaloniaProperty.RegisterDirect<ChangeReviewPanel, string>(
		nameof(StatusText),
		panel => panel.StatusText
	);

	/// <summary>Identifies the <see cref="HasSeveralDocuments"/> direct property.</summary>
	public static readonly DirectProperty<ChangeReviewPanel, bool> HasSeveralDocumentsProperty = AvaloniaProperty.RegisterDirect<
		ChangeReviewPanel,
		bool
	>(nameof(HasSeveralDocuments), panel => panel.HasSeveralDocuments);

	/// <summary>Identifies the <see cref="Labels"/> styled property.</summary>
	public static readonly StyledProperty<ChangeReviewLabels> LabelsProperty = AvaloniaProperty.Register<ChangeReviewPanel, ChangeReviewLabels>(
		nameof(Labels),
		ChangeReviewLabels.Default,
		validate: static value => value is not null
	);

	private string _statusText = string.Empty;
	private bool _hasSeveralDocuments;

	static ChangeReviewPanel()
	{
		FocusableProperty.OverrideDefaultValue<ChangeReviewPanel>(false);

		LabelsProperty.Changed.AddClassHandler<ChangeReviewPanel>(static (panel, _) => panel.HandleLabelsChanged());
	}

	/// <summary>
	/// The captions of the default template, the status sentences and the automation name; defaults to
	/// <see cref="ChangeReviewLabels.Default"/>.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>A change applies to the panel at once, and the default template binds its captions to it.</remarks>
	public ChangeReviewLabels Labels
	{
		get => GetValue(LabelsProperty);
		set => SetValue(LabelsProperty, value);
	}

	/// <summary>
	/// The line that says how many changes are left to review, and what the last action did; a template shows
	/// it by binding it.
	/// </summary>
	public string StatusText => _statusText;

	/// <summary>
	/// Whether the review holds more than one document, so the list of the documents shows;
	/// a theme selects <c>:has-several-documents</c>.
	/// </summary>
	public bool HasSeveralDocuments => _hasSeveralDocuments;

	/// <inheritdoc/>
	protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
	{
		base.OnApplyTemplate(e);

		CountTemplate();

		AttachParts(
			acceptAll: e.NameScope.Find<Button>(AcceptAllPartName),
			rejectAll: e.NameScope.Find<Button>(RejectAllPartName),
			restore: e.NameScope.Find<Button>(RestorePartName),
			previous: e.NameScope.Find<Button>(PreviousPartName),
			next: e.NameScope.Find<Button>(NextPartName),
			documents: e.NameScope.Find<ListBox>(DocumentListPartName),
			diffHost: e.NameScope.Find<ContentPresenter>(DiffHostPartName)
		);
	}

	/// <inheritdoc/>
	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		MissingTemplateReporter.ReportIfMissing(this, DocumentViewsResourceKeys.ThemeUri);
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new ChangeReviewPanelAutomationPeer(this);

	private void SetStatusText(string text) => SetAndRaise(StatusTextProperty, ref _statusText, text);

	private void SetHasSeveralDocuments(bool value)
	{
		SetAndRaise(HasSeveralDocumentsProperty, ref _hasSeveralDocuments, value);
		PseudoClasses.Set(":has-several-documents", value);
	}

	private sealed class ChangeReviewPanelAutomationPeer(ChangeReviewPanel owner) : ControlAutomationPeer(owner)
	{
		protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

		protected override string GetClassNameCore() => nameof(ChangeReviewPanel);

		protected override string? GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : owner.Labels.AutomationName;
	}
}
