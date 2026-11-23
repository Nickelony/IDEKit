using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Controls;
using Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Themes;

namespace Nickelony.CodeKit.Markdown.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Media;
using Nickelony.CodeKit.Editor.Wpf.Themes;

namespace Nickelony.CodeKit.Markdown.Wpf.Tests;

#endif // AVALONIA

/// <summary>Covers the write of an imported color map into the keys of the Markdown renderer.</summary>
[STATestClass]
public sealed class MarkdownThemeColorTests
{
	private static Color ColorOf(object? brush) =>
#if AVALONIA
		((ISolidColorBrush)brush!).Color;
#else
		((SolidColorBrush)brush!).Color;
#endif

#if AVALONIA
	private static IResourceDictionary CreateResources() => new ResourceDictionary();
#else
	private static ResourceDictionary CreateResources() => [];
#endif

	[TestMethod]
	public void Apply_TheNamesOfTheKeysOfTheRenderer_WriteASolidBrushUnderEachKey()
	{
		var resources = CreateResources();

		using IDisposable _ = EditorThemeColorApplier.Apply(
			resources,
			new Dictionary<string, ArgbColor>
			{
				[nameof(MarkdownResourceKeys.MarkdownRendererForeground)] = ArgbColor.FromRgb(0xC0, 0xD0, 0xE0),
				[nameof(MarkdownResourceKeys.MarkdownRendererCodeBackground)] = ArgbColor.FromRgb(0x0A, 0x0B, 0x0C),
				[nameof(MarkdownResourceKeys.MarkdownRendererLinkForeground)] = ArgbColor.FromRgb(0x3F, 0xA9, 0xF5),
			}
		);

		Assert.AreEqual(Color.FromRgb(0xC0, 0xD0, 0xE0), ColorOf(resources[MarkdownResourceKeys.MarkdownRendererForeground]));
		Assert.AreEqual(Color.FromRgb(0x0A, 0x0B, 0x0C), ColorOf(resources[MarkdownResourceKeys.MarkdownRendererCodeBackground]));
		Assert.AreEqual(Color.FromRgb(0x3F, 0xA9, 0xF5), ColorOf(resources[MarkdownResourceKeys.MarkdownRendererLinkForeground]));
	}

	[TestMethod]
	public void Dispose_RemovesTheKeysOfTheRendererThatTheWriteAdded()
	{
		var resources = CreateResources();

		IDisposable lease = EditorThemeColorApplier.Apply(
			resources,
			new Dictionary<string, ArgbColor> { [nameof(MarkdownResourceKeys.MarkdownRendererMutedForeground)] = ArgbColor.White }
		);

		Assert.HasCount(1, resources);

		lease.Dispose();

		Assert.HasCount(0, resources);
	}
}
