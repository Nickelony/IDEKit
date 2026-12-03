using Nickelony.Toolkit.Subprocess;

namespace Nickelony.Toolkit.NativeIcons.Platform;

/// <summary>Finds the name of the icon theme that the desktop of the user is set to.</summary>
/// <remarks>
/// <para>
/// GNOME keeps the setting in its settings database, which <c>gsettings</c> reads; GTK applications also read
/// <c>gtk-icon-theme-name</c> from <c>settings.ini</c>, and KDE keeps <c>Theme</c> in the <c>Icons</c> section
/// of <c>kdeglobals</c>.
/// </para>
/// <para>
/// A KDE session reads <c>kdeglobals</c> alone, and a file without a <c>Theme</c>
/// means the default icon theme of KDE, which is <c>breeze</c>. Any other session asks <c>gsettings</c> first,
/// then the settings of GTK, then <c>kdeglobals</c>, and returns the first name that it finds.
/// </para>
/// </remarks>
internal sealed class DesktopSettingsReader(XdgRoots roots, Func<string, string?> getVariable, IProcessRunner runner)
{
	private const string KdeDefaultTheme = "breeze";

	/// <summary>Reads the name of the icon theme.</summary>
	/// <returns>The name, or <see langword="null"/> when no source names one in a session that is not KDE.</returns>
	internal string? ReadIconTheme()
	{
		bool kde =
			(getVariable("XDG_CURRENT_DESKTOP") ?? string.Empty).Contains("KDE", StringComparison.OrdinalIgnoreCase)
			|| getVariable("KDE_FULL_SESSION") == "true";

		if (kde)
			return ReadKde() ?? KdeDefaultTheme;

		foreach (Func<string?> source in new Func<string?>[] { ReadGsettings, ReadGtk, ReadKde })
		{
			if (source() is { Length: > 0 } name)
				return name;
		}

		return null;
	}

	private string? ReadGsettings()
	{
		string? output = DesktopToolRunner.RunForOutput(runner, "gsettings", "get", "org.gnome.desktop.interface", "icon-theme");
		return output?.Trim('\'', '"', ' ');
	}

	private string? ReadGtk()
	{
		foreach (string version in new[] { "gtk-4.0", "gtk-3.0" })
		{
			if (IniReader.ReadValue(Path.Combine(roots.ConfigHome, version, "settings.ini"), "Settings", "gtk-icon-theme-name") is { } name)
				return name;
		}

		return null;
	}

	private string? ReadKde() => IniReader.ReadValue(Path.Combine(roots.ConfigHome, "kdeglobals"), "Icons", "Theme");
}
