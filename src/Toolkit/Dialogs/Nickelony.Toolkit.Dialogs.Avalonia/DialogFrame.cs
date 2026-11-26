using System.Windows.Input;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Metadata;
using Avalonia.VisualTree;
using Nickelony.Toolkit.Modal;
using Nickelony.Toolkit.Theming.Avalonia;

namespace Nickelony.Toolkit.Dialogs.Avalonia;

public sealed partial class DialogFrame : TemplatedControl, IModalContent
{
	/// <summary>Identifies the <see cref="Content"/> styled property.</summary>
	public static readonly StyledProperty<object?> ContentProperty = AvaloniaProperty.Register<DialogFrame, object?>(nameof(Content));

	/// <summary>Identifies the <see cref="AcceptCommand"/> styled property.</summary>
	public static readonly StyledProperty<ICommand?> AcceptCommandProperty = AvaloniaProperty.Register<DialogFrame, ICommand?>(
		nameof(AcceptCommand)
	);

	/// <summary>Identifies the <see cref="CancelCommand"/> styled property.</summary>
	public static readonly StyledProperty<ICommand?> CancelCommandProperty = AvaloniaProperty.Register<DialogFrame, ICommand?>(
		nameof(CancelCommand)
	);

	/// <summary>Identifies the <see cref="AcceptText"/> styled property.</summary>
	public static readonly StyledProperty<string> AcceptTextProperty = AvaloniaProperty.Register<DialogFrame, string>(
		nameof(AcceptText),
		DialogLabels.Default.Accept,
		validate: value => value is not null
	);

	/// <summary>Identifies the <see cref="CancelText"/> styled property.</summary>
	public static readonly StyledProperty<string> CancelTextProperty = AvaloniaProperty.Register<DialogFrame, string>(
		nameof(CancelText),
		DialogLabels.Default.Cancel,
		validate: value => value is not null
	);

	/// <summary>Identifies the <see cref="IsBusy"/> styled property.</summary>
	public static readonly StyledProperty<bool> IsBusyProperty = AvaloniaProperty.Register<DialogFrame, bool>(nameof(IsBusy));

	/// <summary>Identifies the <see cref="HasAcceptButton"/> direct property.</summary>
	public static readonly DirectProperty<DialogFrame, bool> HasAcceptButtonProperty = AvaloniaProperty.RegisterDirect<DialogFrame, bool>(
		nameof(HasAcceptButton),
		frame => frame.HasAcceptButton
	);

	/// <summary>Identifies the <see cref="HasCancelButton"/> direct property.</summary>
	public static readonly DirectProperty<DialogFrame, bool> HasCancelButtonProperty = AvaloniaProperty.RegisterDirect<DialogFrame, bool>(
		nameof(HasCancelButton),
		frame => frame.HasCancelButton
	);

	private bool _hasAcceptButton;
	private bool _hasCancelButton;
	private ContentPresenter? _contentPart;

	static DialogFrame()
	{
		// The frame is no stop of the keyboard: the focus belongs to the content and the buttons.
		FocusableProperty.OverrideDefaultValue<DialogFrame>(false);
		IsTabStopProperty.OverrideDefaultValue<DialogFrame>(false);

		AcceptCommandProperty.Changed.AddClassHandler<DialogFrame>((frame, _) => frame.UpdateHasAcceptButton());
		CancelCommandProperty.Changed.AddClassHandler<DialogFrame>((frame, _) => frame.UpdateHasCancelButton());
		IsBusyProperty.Changed.AddClassHandler<DialogFrame>((frame, e) => frame.PseudoClasses.Set(":busy", e.GetNewValue<bool>()));
	}

	/// <summary>Creates a frame with no content and no buttons.</summary>
	public DialogFrame() { }

	/// <summary>
	/// The content of the dialog, which is the view that the locator found, or the view model that a data template gives its
	/// look; defaults to <see langword="null"/>.
	/// </summary>
	[Content]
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
		get => GetValue(AcceptCommandProperty);
		set => SetValue(AcceptCommandProperty, value);
	}

	/// <summary>
	/// The command of the cancel button, or <see langword="null"/> to hide the button; defaults to <see langword="null"/>.
	/// </summary>
	public ICommand? CancelCommand
	{
		get => GetValue(CancelCommandProperty);
		set => SetValue(CancelCommandProperty, value);
	}

	/// <summary>The text of the accept button; defaults to the accept text of <see cref="DialogLabels.Default"/>.</summary>
	/// <exception cref="ArgumentException">The assigned value is <see langword="null"/>.</exception>
	public string AcceptText
	{
		get => GetValue(AcceptTextProperty);
		set => SetValue(AcceptTextProperty, value);
	}

	/// <summary>The text of the cancel button; defaults to the cancel text of <see cref="DialogLabels.Default"/>.</summary>
	/// <exception cref="ArgumentException">The assigned value is <see langword="null"/>.</exception>
	public string CancelText
	{
		get => GetValue(CancelTextProperty);
		set => SetValue(CancelTextProperty, value);
	}

	/// <summary>
	/// Whether the dialog works on something that only the cancel button may interrupt, so the default theme disables
	/// the content; defaults to <see langword="false"/>.
	/// </summary>
	public bool IsBusy
	{
		get => GetValue(IsBusyProperty);
		set => SetValue(IsBusyProperty, value);
	}

	/// <summary>Whether <see cref="AcceptCommand"/> is set, so the frame shows the accept button.</summary>
	public bool HasAcceptButton => _hasAcceptButton;

	/// <summary>Whether <see cref="CancelCommand"/> is set, so the frame shows the cancel button.</summary>
	public bool HasCancelButton => _hasCancelButton;

	/// <inheritdoc/>
	protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
	{
		base.OnApplyTemplate(e);

		_contentPart = e.NameScope.Find<ContentPresenter>(ContentPartName);

		if (_contentPart is null)
			MissingTemplateReporter.ReportMissingPart(this, ContentPartName);
	}

	/// <inheritdoc/>
	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		MissingTemplateReporter.ReportIfMissing(this, DialogsResourceKeys.ThemeUri);
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new DialogFrameAutomationPeer(this);

	/// <inheritdoc/>
	bool IModalContent.TryFocusInitial()
	{
		if (Content is IModalContent inner && inner.TryFocusInitial())
			return true;

		return _contentPart?.GetVisualDescendants().OfType<InputElement>().FirstOrDefault(IsFocusTarget)?.Focus() ?? false;
	}

	/// <inheritdoc/>
	void IModalContent.OnAccepting() => (Content as IModalContent)?.OnAccepting();

	private static bool IsFocusTarget(InputElement element) =>
		element is { Focusable: true, IsEffectivelyEnabled: true, IsEffectivelyVisible: true } && KeyboardNavigation.GetIsTabStop(element);

	private void UpdateHasAcceptButton()
	{
		SetAndRaise(HasAcceptButtonProperty, ref _hasAcceptButton, AcceptCommand is not null);
		PseudoClasses.Set(":has-accept-button", _hasAcceptButton);
	}

	private void UpdateHasCancelButton()
	{
		SetAndRaise(HasCancelButtonProperty, ref _hasCancelButton, CancelCommand is not null);
		PseudoClasses.Set(":has-cancel-button", _hasCancelButton);
	}

	private sealed class DialogFrameAutomationPeer(DialogFrame owner) : ControlAutomationPeer(owner)
	{
		protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;

		protected override string GetClassNameCore() => nameof(DialogFrame);
	}
}
