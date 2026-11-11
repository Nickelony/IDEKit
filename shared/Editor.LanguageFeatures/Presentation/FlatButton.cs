#if AVALONIAEDIT
using Avalonia.Controls;
using Avalonia.Media;
using Brush = Avalonia.Media.IBrush;
#else
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf;

#endif

/// <summary>Gives a button of a breadcrumb bar or a sticky-scroll strip the flat look of a row of text.</summary>
/// <remarks>
/// The button keeps no chrome of its own: its background is the one the caller assigns, and the pointer over it adds a translucent gray
/// over that background. The button never takes keyboard focus, so a click leaves the focus in the editor.
/// </remarks>
internal static class FlatButton
{
#if !AVALONIAEDIT
	// The template draws the assigned background under a hover layer, so a row with an opaque background stays opaque while the pointer is over it.
	private static readonly ControlTemplate s_template = (ControlTemplate)XamlReader.Parse(
		"""
		<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
		                 xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
		  <Border Background="{TemplateBinding Background}">
		    <Border x:Name="Hover" Background="Transparent" Padding="{TemplateBinding Padding}">
		      <ContentPresenter HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}"
		                        VerticalAlignment="{TemplateBinding VerticalContentAlignment}"/>
		    </Border>
		  </Border>
		  <ControlTemplate.Triggers>
		    <Trigger Property="IsMouseOver" Value="True">
		      <Setter TargetName="Hover" Property="Background" Value="#28808080"/>
		    </Trigger>
		  </ControlTemplate.Triggers>
		</ControlTemplate>
		"""
	);
#endif // !AVALONIAEDIT

	/// <summary>Creates a flat button.</summary>
	/// <param name="content">The content of the button.</param>
	/// <param name="background">The background under the content; a transparent one keeps the button clickable over its whole area.</param>
	/// <returns>The button, which the caller sizes and subscribes to.</returns>
	internal static Button Create(object content, Brush background)
	{
		var button = new Button
		{
			Content = content,
			Background = background,
			BorderThickness = new(0.0),
			Focusable = false,
		};

#if !AVALONIAEDIT
		button.Template = s_template;
#endif

		return button;
	}
}
