using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Dock.Avalonia.Themes.Fluent;
using Nickelony.CodeKit.Chat.Avalonia;
using Nickelony.CodeKit.Documents.Views.Avalonia;
using Nickelony.CodeKit.Editor.Avalonia;
using Nickelony.CodeKit.LanguageFeatures.Avalonia;
using Nickelony.CodeKit.Markdown.Avalonia;
using Nickelony.Toolkit.ColorPicker.Avalonia;
using Nickelony.Toolkit.DragAndDrop.Avalonia;
using Nickelony.Toolkit.MessageBox.Avalonia;
using Nickelony.Toolkit.QuickPick.Avalonia;
using Nickelony.Toolkit.TreeList.Avalonia;

namespace Nickelony.Samples.Avalonia;

/// <summary>
/// The Avalonia application of the sample: the Fluent theme and the AvaloniaEdit control themes, then the main window.
/// </summary>
internal sealed class SampleApplication : Application
{
	private const string EditorThemeUri = "avares://AvaloniaEdit/Themes/Fluent/AvaloniaEdit.xaml";

	public override void Initialize()
	{
		Styles.Add(new FluentTheme());
		Styles.Add(new DockFluentTheme());

		var editorThemeUri = new Uri(EditorThemeUri);
		Styles.Add(new StyleInclude(editorThemeUri) { Source = editorThemeUri });

		// The find bar and the colors of the editor surface are keys of the editor theme, which follow the variant of the application.
		Uri editorSurfaceThemeUri = EditorResourceKeys.ThemeUri;
		Styles.Add(new StyleInclude(editorSurfaceThemeUri) { Source = editorSurfaceThemeUri });

		// The popups of the language features and the Markdown they show are keys too.
		Uri languageFeaturesThemeUri = LanguageFeaturesResourceKeys.ThemeUri;
		Styles.Add(new StyleInclude(languageFeaturesThemeUri) { Source = languageFeaturesThemeUri });

		Uri markdownThemeUri = MarkdownResourceKeys.ThemeUri;
		Styles.Add(new StyleInclude(markdownThemeUri) { Source = markdownThemeUri });

		// The chat transcript is a lookless control too, and its theme includes the Markdown theme that draws its messages.
		Uri chatThemeUri = ChatResourceKeys.ThemeUri;
		Styles.Add(new StyleInclude(chatThemeUri) { Source = chatThemeUri });

		// The change review panel is a lookless control, so the application adds its theme once.
		Uri documentViewsThemeUri = DocumentViewsResourceKeys.ThemeUri;
		Styles.Add(new StyleInclude(documentViewsThemeUri) { Source = documentViewsThemeUri });

		// The message box is a lookless control, so the application adds its theme once.
		Uri messageBoxThemeUri = MessageBoxResourceKeys.ThemeUri;
		Styles.Add(new StyleInclude(messageBoxThemeUri) { Source = messageBoxThemeUri });

		// The color picker is a set of lookless controls too.
		Uri colorPickerThemeUri = ColorPickerResourceKeys.ThemeUri;
		Styles.Add(new StyleInclude(colorPickerThemeUri) { Source = colorPickerThemeUri });

		// The quick pick popup is a lookless control too.
		Uri quickPickThemeUri = QuickPickResourceKeys.ThemeUri;
		Styles.Add(new StyleInclude(quickPickThemeUri) { Source = quickPickThemeUri });

		// The tree list is a lookless control too, and it draws its drop indicator and its drag preview with the controls of the drag and drop package.
		Uri treeListThemeUri = TreeListResourceKeys.ThemeUri;
		Styles.Add(new StyleInclude(treeListThemeUri) { Source = treeListThemeUri });

		Uri dragAndDropThemeUri = DragAndDropResourceKeys.ThemeUri;
		Styles.Add(new StyleInclude(dragAndDropThemeUri) { Source = dragAndDropThemeUri });

		// The Fluent defaults size tabs and list rows for touch, and an editor window wants them compact.
		Styles.Add(
			new Style(selector => selector.OfType<TabItem>())
			{
				Setters =
				{
					new Setter(TemplatedControl.FontSizeProperty, 14.0),
					new Setter(Layoutable.MinHeightProperty, 30.0),
					new Setter(TemplatedControl.PaddingProperty, new Thickness(10, 2)),
				},
			}
		);

		Styles.Add(
			new Style(selector => selector.OfType<ListBoxItem>())
			{
				Setters = { new Setter(TemplatedControl.PaddingProperty, new Thickness(8, 3)), new Setter(Layoutable.MinHeightProperty, 0.0) },
			}
		);

		// The tree template reads its row height from a resource, so the explorer rows shrink through it.
		Resources["TreeViewItemMinHeight"] = 24.0;
	}

	public override async void OnFrameworkInitializationCompleted()
	{
		base.OnFrameworkInitializationCompleted();

		if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
		{
			SampleWorkbench workbench = await SampleWorkbench.CreateAsync(
				SampleFiles.FromCommandLine(desktop.Args ?? []),
				SampleServerOptions.FromEnvironment()
			);

			desktop.MainWindow = new SampleWindow(workbench);
			desktop.MainWindow.Show();
		}
	}
}
