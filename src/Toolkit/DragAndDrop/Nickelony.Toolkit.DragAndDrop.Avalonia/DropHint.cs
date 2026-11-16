using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Nickelony.Toolkit.Theming.Avalonia;

namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

public sealed partial class DropHint : TemplatedControl
{
	/// <summary>Identifies the <see cref="Text"/> styled property.</summary>
	public static readonly StyledProperty<string> TextProperty = AvaloniaProperty.Register<DropHint, string>(nameof(Text), string.Empty);

	/// <summary>Identifies the <see cref="DropEffect"/> styled property.</summary>
	public static readonly StyledProperty<TransferEffects> DropEffectProperty = AvaloniaProperty.Register<DropHint, TransferEffects>(
		nameof(DropEffect),
		TransferEffects.None,
		validate: IsDropEffect
	);

	static DropHint()
	{
		IsHitTestVisibleProperty.OverrideDefaultValue<DropHint>(false);

		DropEffectProperty.Changed.AddClassHandler<DropHint>(
			(hint, _) =>
			{
				hint.PseudoClasses.Set(":move", hint.DropEffect.HasFlag(TransferEffects.Move));
				hint.PseudoClasses.Set(":copy", hint.DropEffect.HasFlag(TransferEffects.Copy));
				hint.PseudoClasses.Set(":link", hint.DropEffect.HasFlag(TransferEffects.Link));
			}
		);
	}

	/// <summary>The text of the hint.</summary>
	public string Text
	{
		get => GetValue(TextProperty);
		set => SetValue(TextProperty, value ?? string.Empty);
	}

	/// <summary>
	/// The effect a drop at the pointer would have, which a theme of a host can select on; the host sets it.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value holds a flag that is not a transfer effect.</exception>
	public TransferEffects DropEffect
	{
		get => GetValue(DropEffectProperty);
		set => SetValue(DropEffectProperty, value);
	}

	/// <inheritdoc/>
	protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
	{
		base.OnApplyTemplate(e);
		AttachParts();
	}

	/// <inheritdoc/>
	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		MissingTemplateReporter.ReportIfMissing(this, DragAndDropResourceKeys.ThemeUri);
	}
}
