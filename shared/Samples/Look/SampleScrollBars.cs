using Nickelony.CodeKit.Editor.Media;
#if AVALONIAEDIT
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Styling;
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.Media;
#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.Media;
#endif // AVALONIAEDIT

namespace Nickelony.Samples;

/// <summary>
/// Thin scroll bars for one editor: no arrow buttons, a translucent thumb that follows the theme, a track that draws nothing, and bars that
/// float over the text instead of taking a column beside it.
/// </summary>
/// <remarks>
/// WPF gets an implicit scroll bar style and an implicit scroll viewer style in the resources of the editor, which reach the controls inside its
/// template and no other control; the scroll viewer template lays the bars over the content. Avalonia already draws a thin bar over the content that
/// grows on hover, so the resources of the editor only recolor it and a style hides its arrows.
/// </remarks>
internal sealed class SampleScrollBars : IDisposable
{
	private const string ThumbKey = "SampleEditorScrollThumb";
	private const string ThumbHoverKey = "SampleEditorScrollThumbHover";
	private const string ThumbActiveKey = "SampleEditorScrollThumbActive";

	private readonly TextEditor _editor;

#if AVALONIAEDIT
	private readonly Style _hideArrows;
#else
	private const string ScrollBarStyle = """
		<Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
		       xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
		       TargetType="{x:Type ScrollBar}">
		  <Setter Property="Background" Value="Transparent" />
		  <Setter Property="SnapsToDevicePixels" Value="True" />
		  <Setter Property="Template">
		    <Setter.Value>
		      <ControlTemplate TargetType="{x:Type ScrollBar}">
		        <Grid Background="Transparent">
		          <Track x:Name="PART_Track" IsDirectionReversed="True">
		            <Track.DecreaseRepeatButton>
		              <RepeatButton Command="ScrollBar.PageUpCommand" Focusable="False" IsTabStop="False">
		                <RepeatButton.Template>
		                  <ControlTemplate TargetType="{x:Type RepeatButton}"><Border Background="Transparent" /></ControlTemplate>
		                </RepeatButton.Template>
		              </RepeatButton>
		            </Track.DecreaseRepeatButton>
		            <Track.IncreaseRepeatButton>
		              <RepeatButton Command="ScrollBar.PageDownCommand" Focusable="False" IsTabStop="False">
		                <RepeatButton.Template>
		                  <ControlTemplate TargetType="{x:Type RepeatButton}"><Border Background="Transparent" /></ControlTemplate>
		                </RepeatButton.Template>
		              </RepeatButton>
		            </Track.IncreaseRepeatButton>
		            <Track.Thumb>
		              <Thumb MinHeight="28" MinWidth="28">
		                <Thumb.Template>
		                  <ControlTemplate TargetType="{x:Type Thumb}">
		                    <Border x:Name="Bar" Background="{DynamicResource SampleEditorScrollThumb}" CornerRadius="3" Margin="3" />
		                    <ControlTemplate.Triggers>
		                      <Trigger Property="IsMouseOver" Value="True">
		                        <Setter TargetName="Bar" Property="Background" Value="{DynamicResource SampleEditorScrollThumbHover}" />
		                      </Trigger>
		                      <Trigger Property="IsDragging" Value="True">
		                        <Setter TargetName="Bar" Property="Background" Value="{DynamicResource SampleEditorScrollThumbActive}" />
		                      </Trigger>
		                    </ControlTemplate.Triggers>
		                  </ControlTemplate>
		                </Thumb.Template>
		              </Thumb>
		            </Track.Thumb>
		          </Track>
		        </Grid>
		        <ControlTemplate.Triggers>
		          <Trigger Property="Orientation" Value="Horizontal">
		            <Setter TargetName="PART_Track" Property="IsDirectionReversed" Value="False" />
		          </Trigger>
		        </ControlTemplate.Triggers>
		      </ControlTemplate>
		    </Setter.Value>
		  </Setter>
		  <Style.Triggers>
		    <Trigger Property="Orientation" Value="Vertical">
		      <Setter Property="Width" Value="14" />
		      <Setter Property="MinWidth" Value="14" />
		    </Trigger>
		    <Trigger Property="Orientation" Value="Horizontal">
		      <Setter Property="Height" Value="14" />
		      <Setter Property="MinHeight" Value="14" />
		    </Trigger>
		  </Style.Triggers>
		</Style>
		""";

	private const string ScrollViewerStyle = """
		<Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
		       xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
		       TargetType="{x:Type ScrollViewer}">
		  <Setter Property="Template">
		    <Setter.Value>
		      <ControlTemplate TargetType="{x:Type ScrollViewer}">
		        <Grid Background="{TemplateBinding Background}">
		          <ScrollContentPresenter x:Name="PART_ScrollContentPresenter"
		                                  CanContentScroll="{TemplateBinding CanContentScroll}"
		                                  CanHorizontallyScroll="False"
		                                  CanVerticallyScroll="False"
		                                  Content="{TemplateBinding Content}"
		                                  ContentTemplate="{TemplateBinding ContentTemplate}"
		                                  Margin="{TemplateBinding Padding}" />
		          <ScrollBar x:Name="PART_VerticalScrollBar" HorizontalAlignment="Right" Orientation="Vertical" Cursor="Arrow"
		                     Maximum="{TemplateBinding ScrollableHeight}"
		                     ViewportSize="{TemplateBinding ViewportHeight}"
		                     Value="{Binding VerticalOffset, Mode=OneWay, RelativeSource={RelativeSource TemplatedParent}}"
		                     Visibility="{TemplateBinding ComputedVerticalScrollBarVisibility}" />
		          <ScrollBar x:Name="PART_HorizontalScrollBar" VerticalAlignment="Bottom" Orientation="Horizontal" Cursor="Arrow"
		                     Maximum="{TemplateBinding ScrollableWidth}"
		                     ViewportSize="{TemplateBinding ViewportWidth}"
		                     Value="{Binding HorizontalOffset, Mode=OneWay, RelativeSource={RelativeSource TemplatedParent}}"
		                     Visibility="{TemplateBinding ComputedHorizontalScrollBarVisibility}" />
		        </Grid>
		        <ControlTemplate.Triggers>
		          <Trigger SourceName="PART_VerticalScrollBar" Property="Visibility" Value="Visible">
		            <Setter TargetName="PART_HorizontalScrollBar" Property="Margin" Value="0,0,14,0" />
		          </Trigger>
		        </ControlTemplate.Triggers>
		      </ControlTemplate>
		    </Setter.Value>
		  </Setter>
		</Style>
		""";
#endif // AVALONIAEDIT

	/// <param name="editor">The editor whose scroll bars get the look.</param>
	internal SampleScrollBars(TextEditor editor)
	{
		_editor = editor;

#if AVALONIAEDIT
		// The arrows appear when the bar grows; the line buttons are the only buttons of the bar that are not its track.
		_hideArrows = new Style(selector => selector.OfType<ScrollBar>().Template().OfType<RepeatButton>().Not(button => button.Class("largeIncrease")));
		_hideArrows.Setters.Add(new Setter(Visual.IsVisibleProperty, false));

		editor.Styles.Add(_hideArrows);
#else
		editor.Resources[typeof(ScrollBar)] = XamlReader.Parse(ScrollBarStyle);
		editor.Resources[typeof(ScrollViewer)] = XamlReader.Parse(ScrollViewerStyle);
#endif
	}

	/// <summary>Takes the colors of the thumb from the text color of a theme.</summary>
	internal void ApplyTheme(SampleTheme theme)
	{
		ArgbColor ink = theme.Foreground;

#if AVALONIAEDIT
		var idle = (ink with { A = 0x40 }).ToBrush();
		var hover = (ink with { A = 0x70 }).ToBrush();
		var pressed = (ink with { A = 0x90 }).ToBrush();

		_editor.Resources["ScrollBarPanningThumbBackground"] = idle;
		_editor.Resources["ScrollBarThumbBackgroundColor"] = idle;
		_editor.Resources["ScrollBarThumbFillPointerOver"] = hover;
		_editor.Resources["ScrollBarThumbFillPressed"] = pressed;
		_editor.Resources["ScrollBarTrackFill"] = (ink with { A = 0 }).ToBrush();
		_editor.Resources["ScrollBarTrackFillPointerOver"] = (ink with { A = 0 }).ToBrush();
		_editor.Resources["ScrollBarSize"] = 14.0;
#else
		_editor.Resources[ThumbKey] = (ink with { A = 0x40 }).ToBrush();
		_editor.Resources[ThumbHoverKey] = (ink with { A = 0x70 }).ToBrush();
		_editor.Resources[ThumbActiveKey] = (ink with { A = 0x90 }).ToBrush();
#endif // AVALONIAEDIT
	}

	public void Dispose()
	{
#if AVALONIAEDIT
		_editor.Styles.Remove(_hideArrows);

		foreach (string key in new[]
		{
			"ScrollBarPanningThumbBackground",
			"ScrollBarThumbBackgroundColor",
			"ScrollBarThumbFillPointerOver",
			"ScrollBarThumbFillPressed",
			"ScrollBarTrackFill",
			"ScrollBarTrackFillPointerOver",
			"ScrollBarSize",
		})
		{
			_editor.Resources.Remove(key);
		}
#else
		_editor.Resources.Remove(typeof(ScrollBar));
		_editor.Resources.Remove(typeof(ScrollViewer));
		_editor.Resources.Remove(ThumbKey);
		_editor.Resources.Remove(ThumbHoverKey);
		_editor.Resources.Remove(ThumbActiveKey);
#endif // AVALONIAEDIT
	}
}
