#if AVALONIA

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf;

#endif

/// <summary>
/// The border, background and padding around the host content of a hover or signature-help popup, a lookless control.
/// </summary>
/// <remarks>
/// <para>
/// The presenters of the hover and of the signature help show the content that the host
/// builds as the <c>Content</c> of this control, and the control supplies the frame only. The look is a key
/// of <see cref="LanguageFeaturesResourceKeys"/> or a standard property of the control, so a switch
/// of the theme variant restyles an open popup, and the content follows it when it refers to resources as the Markdown
/// renderer does.
/// </para>
/// <para>
/// The default template names no part, because the control holds one content. The widest the frame grows
/// before its content wraps is the standard <c>MaxWidth</c>.
/// </para>
/// </remarks>
public sealed partial class FeaturePopupChrome
{
	/// <summary>
	/// The number of times the template was applied, which stays at one while the popup shows content again and again.
	/// </summary>
	internal int TemplateApplyCount { get; private set; }
	private void CountTemplate() => TemplateApplyCount++;
}
