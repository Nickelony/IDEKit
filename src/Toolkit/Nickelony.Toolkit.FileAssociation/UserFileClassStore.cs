using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Nickelony.Toolkit.FileAssociation;

/// <summary>The classes of the current user in the Windows registry.</summary>
[SupportedOSPlatform("windows")]
internal sealed class UserFileClassStore : IFileClassStore
{
	private const string ClassesPath = @"Software\Classes\";
	private const string FileExtsPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\";

	public string? GetValue(string path, string name)
	{
		using RegistryKey? key = Registry.ClassesRoot.OpenSubKey(path);
		return key?.GetValue(name, null) as string;
	}

	public void SetValue(string path, string name, string value)
	{
		using RegistryKey key = Registry.CurrentUser.CreateSubKey(ClassesPath + path, writable: true);
		key.SetValue(name, value, RegistryValueKind.String);
	}

	public bool DeleteValue(string path, string name)
	{
		using (RegistryKey? key = Registry.CurrentUser.OpenSubKey(ClassesPath + path, writable: true))
		{
			if (key is null || key.GetValue(name, null) is null)
				return false;

			key.DeleteValue(name);

			if (key.SubKeyCount > 0 || key.ValueCount > 0)
				return true;
		}

		Registry.CurrentUser.DeleteSubKey(ClassesPath + path, throwOnMissingSubKey: false);

		return true;
	}

	public bool DeleteTree(string path)
	{
		using RegistryKey? existing = Registry.CurrentUser.OpenSubKey(ClassesPath + path);

		if (existing is null)
			return false;

		Registry.CurrentUser.DeleteSubKeyTree(ClassesPath + path, throwOnMissingSubKey: false);

		return true;
	}

	public string? GetUserChoice(string extension)
	{
		using RegistryKey? key = Registry.CurrentUser.OpenSubKey($@"{FileExtsPath}{extension}\UserChoice");
		return key?.GetValue("ProgId") as string;
	}

	public bool DeleteUserChoice(string extension)
	{
		string path = $@"{FileExtsPath}{extension}\UserChoice";

		using RegistryKey? existing = Registry.CurrentUser.OpenSubKey(path);

		if (existing is null)
			return false;

		try
		{
			Registry.CurrentUser.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
			return true;
		}
		catch (Exception exception) when (exception is UnauthorizedAccessException or System.Security.SecurityException)
		{
			// The shell protects the choice on some builds; the association still applies to files the user did not choose an app for.
			return false;
		}
	}

	public void NotifyAssociationChanged() => FileAssociationInterop.NotifyAssociationChanged();
}
