using Nickelony.Toolkit.NativeIcons.Platform;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Covers the sources of the icon theme name and the order in which a KDE session and any other session read them.
/// </summary>
[TestClass]
public sealed class DesktopSettingsReaderTests : IDisposable
{
	private const string GsettingsCommand = "gsettings get org.gnome.desktop.interface icon-theme";

	private readonly DesktopTreeTestHost _tree = new();
	private readonly ScriptedProcessRunner _runner = new();

	public void Dispose() => _tree.Dispose();

	private DesktopSettingsReader Reader(string? desktop = null) => new(_tree.Roots, name => name == "XDG_CURRENT_DESKTOP" ? desktop : null, _runner);

	private void WriteGtk(string version, string theme)
	{
		_tree.Write(
			Path.Combine(path1: "home", path2: ".config", path3: version, path4: "settings.ini"),
			$"[Settings]\ngtk-theme-name=Adwaita\ngtk-icon-theme-name={theme}\n"
		);
	}

	private void WriteKde(string theme) =>
		_tree.Write(Path.Combine("home", ".config", "kdeglobals"), $"[General]\nname=x\n\n[Icons]\nTheme={theme}\n");

	[TestMethod]
	public void ReadIconTheme_Gsettings_ReturnsTheNameWithoutItsQuotes()
	{
		_runner.Answer(GsettingsCommand, 0, "'Papirus-Dark'\n");
		Assert.AreEqual("Papirus-Dark", Reader("GNOME").ReadIconTheme());
	}

	[TestMethod]
	public void ReadIconTheme_WithoutGsettings_ReadsTheGtkSettingsOfTheNewestVersion()
	{
		WriteGtk("gtk-3.0", "OldTheme");
		WriteGtk("gtk-4.0", "NewTheme");

		Assert.AreEqual("NewTheme", Reader("GNOME").ReadIconTheme());
	}

	[TestMethod]
	public void ReadIconTheme_WithoutGsettingsAndGtk_ReadsKdeglobals()
	{
		WriteKde("breeze");
		Assert.AreEqual("breeze", Reader("XFCE").ReadIconTheme());
	}

	[TestMethod]
	public void ReadIconTheme_AKdeSession_AsksKdeglobalsFirst()
	{
		_runner.Answer(GsettingsCommand, 0, "'Adwaita'\n");
		WriteKde("breeze-dark");

		Assert.AreEqual("breeze-dark", Reader("KDE").ReadIconTheme());
	}

	[TestMethod]
	public void ReadIconTheme_AKdeSessionWhoseKdeglobalsNamesNoTheme_ReturnsBreezeWithoutAskingTheOtherSources()
	{
		_runner.Answer(GsettingsCommand, 0, "'Adwaita'\n");
		WriteGtk("gtk-3.0", "FromGtk");
		_tree.Write(Path.Combine("home", ".config", "kdeglobals"), "[General]\nname=x\n");

		Assert.AreEqual("breeze", Reader("KDE").ReadIconTheme());
		Assert.IsEmpty(_runner.CommandLines);
	}

	[TestMethod]
	public void ReadIconTheme_AKdeSessionWithoutKdeglobals_ReturnsBreeze() => Assert.AreEqual("breeze", Reader("KDE").ReadIconTheme());

	[TestMethod]
	public void ReadIconTheme_AKdeFullSessionWithoutKdeglobals_ReturnsBreeze()
	{
		var reader = new DesktopSettingsReader(_tree.Roots, name => name == "KDE_FULL_SESSION" ? "true" : null, _runner);
		Assert.AreEqual("breeze", reader.ReadIconTheme());
	}

	[TestMethod]
	public void ReadIconTheme_AnotherSessionWhoseKdeglobalsNamesNoTheme_ReturnsNull()
	{
		_tree.Write(Path.Combine("home", ".config", "kdeglobals"), "[General]\nname=x\n");
		Assert.IsNull(Reader("XFCE").ReadIconTheme());
	}

	[TestMethod]
	public void ReadIconTheme_AnotherSession_AsksGsettingsBeforeKdeglobals()
	{
		_runner.Answer(GsettingsCommand, 0, "'Adwaita'\n");
		WriteKde("breeze-dark");

		Assert.AreEqual("Adwaita", Reader("ubuntu:GNOME").ReadIconTheme());
	}

	[TestMethod]
	public void ReadIconTheme_GsettingsThatFails_FallsThroughToTheFiles()
	{
		_runner.Answer(GsettingsCommand, 1);
		WriteGtk("gtk-3.0", "FromFile");

		Assert.AreEqual("FromFile", Reader().ReadIconTheme());
	}

	[TestMethod]
	public void ReadIconTheme_NoSource_ReturnsNull() => Assert.IsNull(Reader().ReadIconTheme());
}
