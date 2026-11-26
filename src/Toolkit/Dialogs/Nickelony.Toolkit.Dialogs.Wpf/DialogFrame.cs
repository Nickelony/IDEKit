using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Markup;
using Nickelony.Toolkit.Modal;
using Nickelony.Toolkit.Theming.Wpf;

namespace Nickelony.Toolkit.Dialogs.Wpf;

[ContentProperty(nameof(Content))]
public sealed partial class DialogFrame : Control, IModalContent
{
	/// <summary>Identifies the <see cref="Content"/> dependency property.</summary>
	public static readonly DependencyProperty ContentProperty = DependencyProperty.Register(
		name: nameof(Content),
		propertyType: typeof(object),
		ownerType: typeof(DialogFrame),
		typeMetadata: new FrameworkPropertyMetadata(null)
	);

	/// <summary>Identifies the <see cref="AcceptCommand"/> dependency property.</summary>
	public static readonly DependencyProperty AcceptCommandProperty = DependencyProperty.Register(
		name: nameof(AcceptCommand),
		propertyType: typeof(ICommand),
		ownerType: typeof(DialogFrame),
		typeMetadata: new FrameworkPropertyMetadata(null, (sender, _) => ((DialogFrame)sender).UpdateHasAcceptButton())
	);

	/// <summary>Identifies the <see cref="CancelCommand"/> dependency property.</summary>
	public static readonly DependencyProperty CancelCommandProperty = DependencyProperty.Register(
		name: nameof(CancelCommand),
		propertyType: typeof(ICommand),
		ownerType: typeof(DialogFrame),
		typeMetadata: new FrameworkPropertyMetadata(null, (sender, _) => ((DialogFrame)sender).UpdateHasCancelButton())
	);

	/// <summary>Identifies the <see cref="AcceptText"/> dependency property.</summary>
	public static readonly DependencyProperty AcceptTextProperty = DependencyProperty.Register(
		name: nameof(AcceptText),
		propertyType: typeof(string),
		ownerType: typeof(DialogFrame),
		typeMetadata: new FrameworkPropertyMetadata(DialogLabels.Default.Accept),
		validateValueCallback: value => value is not null
	);

	/// <summary>Identifies the <see cref="CancelText"/> dependency property.</summary>
	public static readonly DependencyProperty CancelTextProperty = DependencyProperty.Register(
		name: nameof(CancelText),
		propertyType: typeof(string),
		ownerType: typeof(DialogFrame),
		typeMetadata: new FrameworkPropertyMetadata(DialogLabels.Default.Cancel),
		validateValueCallback: value => value is not null
	);

	/// <summary>Identifies the <see cref="IsBusy"/> dependency property.</summary>
	public static readonly DependencyProperty IsBusyProperty = DependencyProperty.Register(
		name: nameof(IsBusy),
		propertyType: typeof(bool),
		ownerType: typeof(DialogFrame),
		typeMetadata: new FrameworkPropertyMetadata(false)
	);

	/// <summary>
	/// Identifies the <see cref="CornerRadius"/> dependency property, which is the one of <see cref="Border"/>.
	/// </summary>
	public static readonly DependencyProperty CornerRadiusProperty = Border.CornerRadiusProperty.AddOwner(typeof(DialogFrame));

	private static readonly DependencyPropertyKey s_hasAcceptButtonKey = DependencyProperty.RegisterReadOnly(
		name: nameof(HasAcceptButton),
		propertyType: typeof(bool),
		ownerType: typeof(DialogFrame),
		typeMetadata: new FrameworkPropertyMetadata(false)
	);

	private static readonly DependencyPropertyKey s_hasCancelButtonKey = DependencyProperty.RegisterReadOnly(
		name: nameof(HasCancelButton),
		propertyType: typeof(bool),
		ownerType: typeof(DialogFrame),
		typeMetadata: new FrameworkPropertyMetadata(false)
	);

	/// <summary>Identifies the <see cref="HasAcceptButton"/> dependency property.</summary>
	public static readonly DependencyProperty HasAcceptButtonProperty = s_hasAcceptButtonKey.DependencyProperty;

	/// <summary>Identifies the <see cref="HasCancelButton"/> dependency property.</summary>
	public static readonly DependencyProperty HasCancelButtonProperty = s_hasCancelButtonKey.DependencyProperty;

	private ContentPresenter? _contentPart;

	static DialogFrame()
	{
		DefaultStyleKeyProperty.OverrideMetadata(typeof(DialogFrame), new FrameworkPropertyMetadata(typeof(DialogFrame)));

		// The frame is no stop of the keyboard: the focus belongs to the content and the buttons.
		FocusableProperty.OverrideMetadata(typeof(DialogFrame), new FrameworkPropertyMetadata(false));
		IsTabStopProperty.OverrideMetadata(typeof(DialogFrame), new FrameworkPropertyMetadata(false));
	}

	/// <summary>Creates a frame with no content and no buttons.</summary>
	public DialogFrame() { }

	/// <summary>
	/// The content of the dialog, which is the view that the locator found, or the view model that a data template gives its
	/// look; defaults to <see langword="null"/>.
	/// </summary>
	public object? Content
	{
		get => GetValue(ContentProperty);
		set => SetValue(ContentProperty, value);
	}

	/// <summary>
	/// The command of the accept button, or <see langword="null"/> to hide the button; defaults to <see langword="null"/>.
	/// </summary>
	public ICommand? AcceptCommand
	{
		get => (ICommand?)GetValue(AcceptCommandProperty);
		set => SetValue(AcceptCommandProperty, value);
	}

	/// <summary>
	/// The command of the cancel button, or <see langword="null"/> to hide the button; defaults to <see langword="null"/>.
	/// </summary>
	public ICommand? CancelCommand
	{
		get => (ICommand?)GetValue(CancelCommandProperty);
		set => SetValue(CancelCommandProperty, value);
	}

	/// <summary>The text of the accept button; defaults to the accept text of <see cref="DialogLabels.Default"/>.</summary>
	/// <exception cref="ArgumentException">The assigned value is <see langword="null"/>.</exception>
	public string AcceptText
	{
		get => (string)GetValue(AcceptTextProperty);
		set => SetValue(AcceptTextProperty, value);
	}

	/// <summary>The text of the cancel button; defaults to the cancel text of <see cref="DialogLabels.Default"/>.</summary>
	/// <exception cref="ArgumentException">The assigned value is <see langword="null"/>.</exception>
	public string CancelText
	{
		get => (string)GetValue(CancelTextProperty);
		set => SetValue(CancelTextProperty, value);
	}

	/// <summary>
	/// Whether the dialog works on something that only the cancel button may interrupt, so the default template disables
	/// the content; defaults to <see langword="false"/>.
	/// </summary>
	public bool IsBusy
	{
		get => (bool)GetValue(IsBusyProperty);
		set => SetValue(IsBusyProperty, value);
	}

	/// <summary>The radius of the corners of the frame, which the default template gives its border; defaults to <c>0</c>.</summary>
	public CornerRadius CornerRadius
	{
		get => (CornerRadius)GetValue(CornerRadiusProperty);
		set => SetValue(CornerRadiusProperty, value);
	}

	/// <summary>Whether <see cref="AcceptCommand"/> is set, so the frame shows the accept button.</summary>
	public bool HasAcceptButton => (bool)GetValue(HasAcceptButtonProperty);

	/// <summary>Whether <see cref="CancelCommand"/> is set, so the frame shows the cancel button.</summary>
	public bool HasCancelButton => (bool)GetValue(HasCancelButtonProperty);

	/// <inheritdoc/>
	public override void OnApplyTemplate()
	{
		base.OnApplyTemplate();

		_contentPart = GetTemplateChild(ContentPartName) as ContentPresenter;

		if (_contentPart is null)
			MissingTemplateReporter.ReportMissingPart(this, ContentPartName);
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new DialogFrameAutomationPeer(this);

	/// <inheritdoc/>
	bool IModalContent.TryFocusInitial()
	{
		if (Content is IModalContent inner && inner.TryFocusInitial())
			return true;

		return _contentPart?.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)) ?? false;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// A text field of WPF writes its text to the view model when it loses the focus, so the frame writes the field that has the
	/// focus first, and the accept button then reads the state that the user sees.
	/// </remarks>
	void IModalContent.OnAccepting()
	{
		(Content as IModalContent)?.OnAccepting();

		if (Keyboard.FocusedElement is TextBox field)
			BindingOperations.GetBindingExpression(field, TextBox.TextProperty)?.UpdateSource();
	}

	private void UpdateHasAcceptButton() => SetValue(s_hasAcceptButtonKey, AcceptCommand is not null);

	private void UpdateHasCancelButton() => SetValue(s_hasCancelButtonKey, CancelCommand is not null);

	private sealed class DialogFrameAutomationPeer(DialogFrame owner) : FrameworkElementAutomationPeer(owner)
	{
		protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;

		protected override string GetClassNameCore() => nameof(DialogFrame);
	}
}
