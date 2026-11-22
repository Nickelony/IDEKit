using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using Nickelony.CodeKit.Documents.Views.Review;

namespace Nickelony.CodeKit.Documents.Views.Wpf;

public sealed partial class ChangeReviewPanel : Control
{
	/// <summary>Identifies the <see cref="Labels"/> dependency property.</summary>
	public static readonly DependencyProperty LabelsProperty = DependencyProperty.Register(
		name: nameof(Labels),
		propertyType: typeof(ChangeReviewLabels),
		ownerType: typeof(ChangeReviewPanel),
		typeMetadata: new FrameworkPropertyMetadata(ChangeReviewLabels.Default, static (panel, _) => ((ChangeReviewPanel)panel).HandleLabelsChanged()),
		validateValueCallback: static value => value is not null
	);

	private static readonly DependencyPropertyKey s_statusTextPropertyKey = DependencyProperty.RegisterReadOnly(
		name: nameof(StatusText),
		propertyType: typeof(string),
		ownerType: typeof(ChangeReviewPanel),
		typeMetadata: new FrameworkPropertyMetadata(string.Empty)
	);

	private static readonly DependencyPropertyKey s_hasSeveralDocumentsPropertyKey = DependencyProperty.RegisterReadOnly(
		name: nameof(HasSeveralDocuments),
		propertyType: typeof(bool),
		ownerType: typeof(ChangeReviewPanel),
		typeMetadata: new FrameworkPropertyMetadata(false)
	);

	/// <summary>Identifies the <see cref="StatusText"/> dependency property.</summary>
	public static readonly DependencyProperty StatusTextProperty = s_statusTextPropertyKey.DependencyProperty;

	/// <summary>Identifies the <see cref="HasSeveralDocuments"/> dependency property.</summary>
	public static readonly DependencyProperty HasSeveralDocumentsProperty = s_hasSeveralDocumentsPropertyKey.DependencyProperty;

	static ChangeReviewPanel()
	{
		DefaultStyleKeyProperty.OverrideMetadata(typeof(ChangeReviewPanel), new FrameworkPropertyMetadata(typeof(ChangeReviewPanel)));
		FocusableProperty.OverrideMetadata(typeof(ChangeReviewPanel), new FrameworkPropertyMetadata(false));
	}

	/// <summary>
	/// The captions of the default template, the status sentences and the automation name; defaults to
	/// <see cref="ChangeReviewLabels.Default"/>.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>A change applies to the panel at once, and the default template binds its captions to it.</remarks>
	public ChangeReviewLabels Labels
	{
		get => (ChangeReviewLabels)GetValue(LabelsProperty);
		set => SetValue(LabelsProperty, value);
	}

	/// <summary>
	/// The line that says how many changes are left to review, and what the last action did; a template shows
	/// it by binding it.
	/// </summary>
	public string StatusText => (string)GetValue(StatusTextProperty);

	/// <summary>
	/// Whether the review holds more than one document, so the list of the documents shows; a WPF template triggers
	/// on it.
	/// </summary>
	public bool HasSeveralDocuments => (bool)GetValue(HasSeveralDocumentsProperty);

	/// <inheritdoc/>
	public override void OnApplyTemplate()
	{
		base.OnApplyTemplate();

		CountTemplate();

		AttachParts(
			acceptAll: GetTemplateChild(AcceptAllPartName) as Button,
			rejectAll: GetTemplateChild(RejectAllPartName) as Button,
			restore: GetTemplateChild(RestorePartName) as Button,
			previous: GetTemplateChild(PreviousPartName) as Button,
			next: GetTemplateChild(NextPartName) as Button,
			documents: GetTemplateChild(DocumentListPartName) as ListBox,
			diffHost: GetTemplateChild(DiffHostPartName) as ContentPresenter
		);
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new ChangeReviewPanelAutomationPeer(this);

	private void SetStatusText(string text) => SetValue(s_statusTextPropertyKey, text);

	private void SetHasSeveralDocuments(bool value) => SetValue(s_hasSeveralDocumentsPropertyKey, value);

	private sealed class ChangeReviewPanelAutomationPeer(ChangeReviewPanel owner) : FrameworkElementAutomationPeer(owner)
	{
		protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

		protected override string GetClassNameCore() => nameof(ChangeReviewPanel);

		protected override string GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : owner.Labels.AutomationName;
	}
}
