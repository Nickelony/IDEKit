using System.Runtime.InteropServices;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Copies a system executable whose icon the Windows shell reads from the file, so a test sees what the shell shows
/// for a rewritten icon.
/// </summary>
/// <remarks>
/// The shell ignores an icon group that a localized system executable keeps in its language resources,
/// so a test cannot take any system file: the helper tries a few candidates and keeps the first copy
/// for which <c>ExtractIconEx</c> finds an icon after the rewrite.
/// </remarks>
internal static class ShellExecutableTestHelpers
{
	/// <summary>Copies a system executable into the directory and replaces its icon.</summary>
	/// <returns>The path of the copy.</returns>
	internal static async Task<string> CopyWithIconAsync(TemporaryDirectory directory, IconImageSet icon, CancellationToken cancellationToken)
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("The shell belongs to Windows.");

		int attempt = 0;

		foreach (string candidate in Candidates())
		{
			if (!File.Exists(candidate) || CountIcons(candidate) == 0)
				continue;

			string copy = directory.GetFilePath($"copy{attempt++}-{Path.GetFileName(candidate)}");

			File.Copy(candidate, copy);

			try
			{
				await ExecutableIconWriter.ReplaceAsync(copy, icon, cancellationToken: cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is NotSupportedException or InvalidDataException)
			{
				continue;
			}

			if (CountIcons(copy) > 0)
				return copy;
		}

		Assert.Inconclusive("No system executable of this machine takes a rewritten icon that the shell reads.");
		return string.Empty;
	}

	/// <summary>Counts the icons that <c>ExtractIconEx</c> finds in the file.</summary>
	internal static int CountIcons(string path) => (int)ExtractIconExW(file: path, index: -1, large: null, small: null, count: 0);

	/// <summary>Makes an opaque square image of one color.</summary>
	internal static RasterImage Solid(int edge, byte red, byte green, byte blue)
	{
		byte[] pixels = new byte[edge * edge * 4];

		for (int i = 0; i < pixels.Length; i += 4)
		{
			pixels[i] = red;
			pixels[i + 1] = green;
			pixels[i + 2] = blue;
			pixels[i + 3] = 255;
		}

		return new RasterImage(edge, edge, pixels);
	}

	/// <summary>Reads the center pixel of an image.</summary>
	internal static (byte Red, byte Green, byte Blue, byte Alpha) Center(RasterImage image)
	{
		int at = ((image.Height / 2 * image.Width) + (image.Width / 2)) * 4;
		ReadOnlySpan<byte> pixels = image.Pixels.Span;

		return (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]);
	}

	private static IEnumerable<string> Candidates()
	{
		yield return Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", "dotnet.exe"));
		yield return Path.Combine(Environment.SystemDirectory, "notepad.exe");
		yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
		yield return Path.Combine(Environment.SystemDirectory, "mspaint.exe");
	}

	[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
	private static extern uint ExtractIconExW(string file, int index, IntPtr[]? large, IntPtr[]? small, uint count);
}
