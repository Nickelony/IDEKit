using Nickelony.Toolkit.NativeIcons.Platform;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Covers the lookup of an icon file in theme folders built in a temporary folder: the size rules,
/// the inheritance and the fallbacks.
/// </summary>
[TestClass]
public sealed class IconThemeResolverTests : IDisposable
{
	private readonly DesktopTreeTestHost _tree = new();

	public void Dispose() => _tree.Dispose();

	private IconThemeResolver Resolver() => new(_tree.Roots.IconFolders);

	private string Icon(string theme, string directory, string name, string extension = "png", string dataFolder = "usr-share") =>
		_tree.Write(Path.Combine(dataFolder, "icons", theme, directory, $"{name}.{extension}"), "x");

	[TestMethod]
	public void Find_AFixedFolderOfTheExactSize_WinsOverNearerThresholdFoldersBelow()
	{
		_tree.WriteTheme("usr-share", "test", string.Empty, "32x32/apps|Fixed|32", "48x48/apps|Fixed|48");
		Icon("test", "32x32/apps", "tool");
		string expected = Icon("test", "48x48/apps", "tool");

		Assert.AreEqual(expected, Resolver().Find(iconName: "tool", size: 48, theme: "test", extensions: ["png"]));
	}

	[TestMethod]
	public void Find_ASizeNoFolderServes_TakesTheNearestFolder()
	{
		_tree.WriteTheme("usr-share", "test", string.Empty, "16x16/apps|Fixed|16", "64x64/apps|Fixed|64", "256x256/apps|Fixed|256");
		Icon("test", "16x16/apps", "tool");
		string nearest = Icon("test", "64x64/apps", "tool");
		Icon("test", "256x256/apps", "tool");

		Assert.AreEqual(nearest, Resolver().Find(iconName: "tool", size: 45, theme: "test", extensions: ["png"]));
	}

	[TestMethod]
	public void Find_AThresholdFolder_ServesSizesWithinItsThreshold()
	{
		_tree.WriteTheme("usr-share", "test", string.Empty, "48x48/apps|Threshold|48", "128x128/apps|Threshold|128");
		string near = Icon("test", "48x48/apps", "tool");
		Icon("test", "128x128/apps", "tool");

		Assert.AreEqual(near, Resolver().Find(iconName: "tool", size: 50, theme: "test", extensions: ["png"]));
		Assert.AreEqual(near, Resolver().Find(iconName: "tool", size: 46, theme: "test", extensions: ["png"]));
	}

	[TestMethod]
	public void Find_AScalableFolder_ServesTheSizesBetweenItsBounds()
	{
		_tree.WriteTheme("usr-share", "test", string.Empty, "48x48/apps|Fixed|48", "scalable/apps|Scalable|64|8|512");
		Icon(theme: "test", directory: "48x48/apps", name: "tool", extension: "svg");
		string scalable = Icon(theme: "test", directory: "scalable/apps", name: "tool", extension: "svg");

		Assert.AreEqual(scalable, Resolver().Find(iconName: "tool", size: 300, theme: "test", extensions: ["svg"]));
	}

	[TestMethod]
	public void Find_TheExtensionAsked_FiltersTheFiles()
	{
		_tree.WriteTheme("usr-share", "test", string.Empty, "48x48/apps|Fixed|48", "scalable/apps|Scalable|64|8|512");

		string png = Icon("test", "48x48/apps", "tool");
		string svg = Icon(theme: "test", directory: "scalable/apps", name: "tool", extension: "svg");

		Assert.AreEqual(png, Resolver().Find(iconName: "tool", size: 48, theme: "test", extensions: ["png"]));
		Assert.AreEqual(svg, Resolver().Find(iconName: "tool", size: 48, theme: "test", extensions: ["svg"]));
		Assert.IsNull(Resolver().Find(iconName: "tool", size: 48, theme: "test", extensions: ["xpm"]));
	}

	[TestMethod]
	public void Find_ASvgInTheThemeItself_WinsOverAPngInItsParentWhenBothExtensionsAreAsked()
	{
		_tree.WriteTheme("usr-share", "child", "parent", "scalable/apps|Scalable|64|8|512");
		_tree.WriteTheme("usr-share", "parent", string.Empty, "48x48/apps|Fixed|48");

		string svg = Icon(theme: "child", directory: "scalable/apps", name: "tool", extension: "svg");
		string png = Icon("parent", "48x48/apps", "tool");

		Assert.AreEqual(svg, Resolver().Find(iconName: "tool", size: 48, theme: "child", extensions: ["png", "svg"]));
		Assert.AreEqual(png, Resolver().Find(iconName: "tool", size: 48, theme: "child", extensions: ["png"]));
	}

	[TestMethod]
	public void Find_ASvgInTheThemeItself_WinsOverAPngInHicolorWhenBothExtensionsAreAsked()
	{
		_tree.WriteTheme("usr-share", "child", string.Empty, "scalable/apps|Scalable|64|8|512");
		_tree.WriteTheme("usr-share", "hicolor", string.Empty, "48x48/apps|Fixed|48");

		string svg = Icon(theme: "child", directory: "scalable/apps", name: "tool", extension: "svg");
		Icon("hicolor", "48x48/apps", "tool");

		Assert.AreEqual(svg, Resolver().Find(iconName: "tool", size: 48, theme: "child", extensions: ["png", "svg"]));
	}

	[TestMethod]
	public void Find_BothExtensionsInOneFolder_TakesTheFirstExtensionAsked()
	{
		_tree.WriteTheme("usr-share", "test", string.Empty, "scalable/apps|Scalable|64|8|512");

		string png = Icon("test", "scalable/apps", "tool");
		string svg = Icon(theme: "test", directory: "scalable/apps", name: "tool", extension: "svg");

		Assert.AreEqual(png, Resolver().Find(iconName: "tool", size: 48, theme: "test", extensions: ["png", "svg"]));
		Assert.AreEqual(svg, Resolver().Find(iconName: "tool", size: 48, theme: "test", extensions: ["svg", "png"]));
	}

	[TestMethod]
	public void Find_AnIconOnlyInAParentTheme_IsFoundThroughInherits()
	{
		_tree.WriteTheme("usr-share", "child", "parent,other", "32x32/apps|Fixed|32");
		_tree.WriteTheme("usr-share", "parent", string.Empty, "32x32/apps|Fixed|32");
		_tree.WriteTheme("usr-share", "other", string.Empty, "32x32/apps|Fixed|32");

		string inherited = Icon("parent", "32x32/apps", "tool");
		Icon("other", "32x32/apps", "tool");

		Assert.AreEqual(inherited, Resolver().Find(iconName: "tool", size: 32, theme: "child", extensions: ["png"]));
	}

	[TestMethod]
	public void Find_TheIconOfTheThemeItself_WinsOverTheOneOfItsParent()
	{
		_tree.WriteTheme("usr-share", "child", "parent", "32x32/apps|Fixed|32");
		_tree.WriteTheme("usr-share", "parent", string.Empty, "32x32/apps|Fixed|32");

		string own = Icon("child", "32x32/apps", "tool");
		Icon("parent", "32x32/apps", "tool");

		Assert.AreEqual(own, Resolver().Find(iconName: "tool", size: 32, theme: "child", extensions: ["png"]));
	}

	[TestMethod]
	public void Find_AnIconOnlyInHicolor_IsFoundWithoutBeingInherited()
	{
		_tree.WriteTheme("usr-share", "child", string.Empty, "32x32/apps|Fixed|32");
		_tree.WriteTheme("usr-share", "hicolor", string.Empty, "32x32/apps|Fixed|32");

		string fallback = Icon("hicolor", "32x32/apps", "tool");

		Assert.AreEqual(fallback, Resolver().Find(iconName: "tool", size: 32, theme: "child", extensions: ["png"]));
	}

	[TestMethod]
	public void Find_ANameThatIsNoInstalledTheme_FallsBackToHicolor()
	{
		_tree.WriteTheme("usr-share", "hicolor", string.Empty, "32x32/apps|Fixed|32");
		string fallback = Icon("hicolor", "32x32/apps", "tool");

		Assert.AreEqual(fallback, Resolver().Find(iconName: "tool", size: 32, theme: "no-such-theme", extensions: ["png"]));
	}

	[TestMethod]
	public void Find_ThemesThatInheritEachOther_DoNotLoopForever()
	{
		_tree.WriteTheme("usr-share", "a", "b", "32x32/apps|Fixed|32");
		_tree.WriteTheme("usr-share", "b", "a", "32x32/apps|Fixed|32");

		Assert.IsNull(Resolver().Find(iconName: "tool", size: 32, theme: "a", extensions: ["png"]));
	}

	[TestMethod]
	public void Find_TheFilesOfOneThemeInTwoIconFolders_AreFoundInTheFolderOrder()
	{
		_tree.WriteTheme("usr-share", "test", string.Empty, "32x32/apps|Fixed|32");
		string user = Icon(theme: "test", directory: "32x32/apps", name: "tool", dataFolder: Path.Combine("home", ".local", "share"));
		Icon("test", "32x32/apps", "tool");

		Assert.AreEqual(user, Resolver().Find(iconName: "tool", size: 32, theme: "test", extensions: ["png"]));
	}

	[TestMethod]
	public void Find_AnIconNobodyHas_ReturnsNull()
	{
		_tree.WriteTheme("usr-share", "test", string.Empty, "32x32/apps|Fixed|32");
		Assert.IsNull(Resolver().Find(iconName: "missing", size: 32, theme: "test", extensions: ["png"]));
	}

	[TestMethod]
	public void Distance_TheRulesOfTheSpecification_MeasureEachFolderType()
	{
		var fixedFolder = new IconThemeDirectory(Path: "f", Size: 48, Scale: 1, Type: "Fixed", MinSize: 48, MaxSize: 48, Threshold: 2);
		var scalable = new IconThemeDirectory(Path: "s", Size: 64, Scale: 1, Type: "Scalable", MinSize: 16, MaxSize: 128, Threshold: 2);
		var threshold = new IconThemeDirectory(Path: "t", Size: 48, Scale: 1, Type: "Threshold", MinSize: 48, MaxSize: 48, Threshold: 2);

		Assert.AreEqual(8, fixedFolder.Distance(40));
		Assert.AreEqual(0, scalable.Distance(100));
		Assert.AreEqual(12, scalable.Distance(140));
		Assert.AreEqual(0, threshold.Distance(49));
		Assert.AreEqual(5, threshold.Distance(53));
		Assert.IsTrue(fixedFolder.Matches(48));
		Assert.IsFalse(fixedFolder.Matches(49));
		Assert.IsTrue(threshold.Matches(50));
		Assert.IsFalse(threshold.Matches(51));
	}
}
