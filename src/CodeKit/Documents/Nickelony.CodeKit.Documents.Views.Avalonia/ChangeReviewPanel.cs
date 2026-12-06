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

	private const string PressedBackgroundPseudoClass = ":pressed-background";
	private const string PressedForegroundPseudoClass = ":pressed-foreground";
	private const string RowHoverPseudoClass = ":row-hover";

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

		ListBox? documents = e.NameScope.Find<ListBox>(DocumentListPartName);

		// A row carries the style class that a host selects, and the list of a replaced template goes away with its handler.
		if (documents is not null)
			documents.ContainerPrepared += HandleRowPrepared;

		AttachParts(
			acceptAll: e.NameScope.Find<Button>(AcceptAllPartName),
			rejectAll: e.NameScope.Find<Button>(RejectAllPartName),
			restore: e.NameScope.Find<Button>(RestorePartName),
			previous: e.NameScope.Find<Button>(PreviousPartName),
			next: e.NameScope.Find<Button>(NextPartName),
			documents,
			diffHost: e.NameScope.Find<ContentPresenter>(DiffHostPartName)
		);

		UpdateKeyedLookPseudoClasses();
	}

	/// <inheritdoc/>
	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		MissingTemplateReporter.ReportIfMissing(this, DocumentViewsResourceKeys.ThemeUri);

		// A host that defines a key or switches the theme variant while the panel shows is followed too.
		ResourcesChanged += HandleResourcesChanged;
		ActualThemeVariantChanged += HandleThemeVariantChanged;

		UpdateKeyedLookPseudoClasses();
	}

	/// <inheritdoc/>
	protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
	{
		ResourcesChanged -= HandleResourcesChanged;
		ActualThemeVariantChanged -= HandleThemeVariantChanged;

		base.OnDetachedFromVisualTree(e);
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new ChangeReviewPanelAutomationPeer(this);

	private static void HandleRowPrepared(object? sender, ContainerPreparedEventArgs e) =>
		e.Container.Classes.Add(DocumentViewsResourceKeys.ChangeReviewPanelListRowStyleClass);

	private void HandleResourcesChanged(object? sender, ResourcesChangedEventArgs e) => UpdateKeyedLookPseudoClasses();

	private void HandleThemeVariantChanged(object? sender, EventArgs e) => UpdateKeyedLookPseudoClasses();

	// A key without a value, referenced by a style, would set a null brush over what the platform theme draws. So the theme defines none for the
	// pressed pair and the row hover, and the style of each applies only under the pseudo-class that the panel sets while a host gave the key one.
	private void UpdateKeyedLookPseudoClasses()
	{
		PseudoClasses.Set(PressedBackgroundPseudoClass, HasValue(DocumentViewsResourceKeys.ChangeReviewPanelButtonBackgroundPressed));
		PseudoClasses.Set(PressedForegroundPseudoClass, HasValue(DocumentViewsResourceKeys.ChangeReviewPanelButtonForegroundPressed));
		PseudoClasses.Set(RowHoverPseudoClass, HasValue(DocumentViewsResourceKeys.ChangeReviewPanelListRowBackgroundHover));
	}

	private bool HasValue(string key) => this.TryFindResource(key, ActualThemeVariant, out _);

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
