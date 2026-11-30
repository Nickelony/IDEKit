using System.Diagnostics;
using System.Text;

namespace Nickelony.Toolkit.Imaging.Bmp.Tests;

/// <summary>
/// Covers what the Windows Imaging Component, the decoder of the Windows shell and of WPF, reads from the output of
/// the encoder, which settles whether a reader other than this package takes the alpha.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
public sealed class BmpWindowsDecoderTests
{
	private const string Script = """
		Add-Type -AssemblyName PresentationCore
		$stream = [System.IO.File]::OpenRead('{path}')
		$decoder = [System.Windows.Media.Imaging.BitmapDecoder]::Create($stream, [System.Windows.Media.Imaging.BitmapCreateOptions]::None, [System.Windows.Media.Imaging.BitmapCacheOption]::OnLoad)
		$converted = New-Object System.Windows.Media.Imaging.FormatConvertedBitmap($decoder.Frames[0], [System.Windows.Media.PixelFormats]::Bgra32, $null, 0)
		$pixels = New-Object byte[] ($converted.PixelWidth * $converted.PixelHeight * 4)
		$converted.CopyPixels($pixels, $converted.PixelWidth * 4, 0)
		[Console]::Out.Write(([BitConverter]::ToString($pixels)))
		$stream.Dispose()
		""";

	private static readonly RasterImage s_translucent = new(
		3,
		2,
		new byte[] { 200, 10, 20, 255, 30, 220, 40, 128, 50, 60, 230, 64, 70, 80, 90, 200, 100, 110, 120, 10, 130, 140, 150, 255 }
	);

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void Encode_AnImageWithTransparency_IsReadWithItsAlphaByTheWindowsImagingComponent()
	{
		using var folder = new TemporaryFolder("bmp-wic-");

		string path = folder.GetFilePath("translucent.bmp");

		File.WriteAllBytes(path, BmpCodec.Encode(s_translucent));

		Assert.AreSequenceEqual(ExpectedBgra(s_translucent), ReadWithWic(path));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void Encode_AnOpaqueImage_IsReadByTheWindowsImagingComponent()
	{
		using var folder = new TemporaryFolder("bmp-wic-");

		var image = new RasterImage(2, 1, new byte[] { 1, 2, 3, 255, 4, 5, 6, 255 });
		string path = folder.GetFilePath("opaque.bmp");

		File.WriteAllBytes(path, BmpCodec.Encode(image));

		Assert.AreSequenceEqual(ExpectedBgra(image), ReadWithWic(path));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void EncodeDib_AnImageWithTransparency_IsReadByTheWindowsImagingComponentOnceTheFileHeaderIsPrepended()
	{
		using var folder = new TemporaryFolder("bmp-wic-");

		byte[] dib = BmpCodec.EncodeDib(s_translucent);
		string path = folder.GetFilePath("dib.bmp");

		File.WriteAllBytes(path, BmpTestHelpers.WrapAsFile(dib, dataStart: 108));

		Assert.AreSequenceEqual(ExpectedBgra(s_translucent), ReadWithWic(path));
	}

	private static byte[] ExpectedBgra(RasterImage image)
	{
		byte[] bgra = image.Pixels.ToArray();

		PixelOperations.SwapRedBlue(bgra, bgra);

		return bgra;
	}

	private static byte[] ReadWithWic(string path)
	{
		string script = Script.Replace("{path}", path.Replace("'", "''", StringComparison.Ordinal), StringComparison.Ordinal);

		using var process = Process.Start(
			new ProcessStartInfo
			{
				FileName = "powershell.exe",
				ArgumentList = { "-NoProfile", "-NonInteractive", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(script)) },
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				UseShellExecute = false,
				CreateNoWindow = true,
			}
		) ?? throw new InvalidOperationException("PowerShell did not start.");

		Task<string> errorTask = process.StandardError.ReadToEndAsync();
		string output = process.StandardOutput.ReadToEnd();
		string error = errorTask.GetAwaiter().GetResult();

		process.WaitForExit();

		Assert.AreEqual(0, process.ExitCode, error);

		return Convert.FromHexString(output.Trim().Replace("-", string.Empty, StringComparison.Ordinal));
	}
}
