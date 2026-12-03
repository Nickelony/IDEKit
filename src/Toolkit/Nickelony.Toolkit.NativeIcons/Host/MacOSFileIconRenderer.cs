using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Nickelony.Toolkit.NativeIcons.Platform;

/// <summary>
/// Draws the icon of <c>NSWorkspace</c> for a file into an off-screen bitmap, through the Objective-C runtime.
/// </summary>
/// <remarks>
/// <para>
/// The renderer asks <c>[[NSWorkspace sharedWorkspace] iconForFile:]</c>
/// for the <c>NSImage</c>, creates an <c>NSBitmapImageRep</c> of the size asked for, and draws the image
/// into it through a bitmap graphics context, which scales the image from the nearest of its representations.
/// The bitmap holds premultiplied red, green, blue and alpha bytes, which the renderer turns into straight alpha.
/// </para>
/// <para>
/// Every Objective-C object that the call creates belongs to an autorelease pool of its own, and the bitmap,
/// which the call allocates, is released before the pool drains.
/// </para>
/// </remarks>
[SupportedOSPlatform("macos")]
internal sealed class MacOSFileIconRenderer : IMacOSFileIconRenderer
{
	private const nuint SourceOver = 2;

	public RasterImage? Render(string filePath, int pixelSize)
	{
		ObjectiveCInterop.LoadAppKit();

		IntPtr pool = ObjectiveCInterop.Send(ObjectiveCInterop.Send(ObjectiveCInterop.Class("NSAutoreleasePool"), "alloc"), "init");

		try
		{
			IntPtr workspace = ObjectiveCInterop.Send(ObjectiveCInterop.Class("NSWorkspace"), "sharedWorkspace");
			IntPtr image = ObjectiveCInterop.Send(workspace, "iconForFile:", ObjectiveCInterop.String(filePath));

			if (image == IntPtr.Zero)
				return null;

			IntPtr bitmap = ObjectiveCInterop.InitBitmap(
				allocated: ObjectiveCInterop.Send(ObjectiveCInterop.Class("NSBitmapImageRep"), "alloc"),
				width: pixelSize,
				height: pixelSize,
				colorSpaceName: ObjectiveCInterop.String("NSDeviceRGBColorSpace")
			);

			if (bitmap == IntPtr.Zero)
				return null;

			try
			{
				DrawInto(image, bitmap, pixelSize);
				return ReadPixels(bitmap, pixelSize);
			}
			finally
			{
				_ = ObjectiveCInterop.Send(bitmap, "release");
			}
		}
		finally
		{
			_ = ObjectiveCInterop.Send(pool, "drain");
		}
	}

	private static void DrawInto(IntPtr image, IntPtr bitmap, int pixelSize)
	{
		IntPtr contextClass = ObjectiveCInterop.Class("NSGraphicsContext");
		IntPtr context = ObjectiveCInterop.Send(contextClass, "graphicsContextWithBitmapImageRep:", bitmap);

		_ = ObjectiveCInterop.Send(contextClass, "saveGraphicsState");
		_ = ObjectiveCInterop.Send(contextClass, "setCurrentContext:", context);

		try
		{
			ObjectiveCInterop.DrawInRect(
				image,
				destination: ImageBounds.Square(pixelSize),
				source: ImageBounds.WholeImage,
				operation: SourceOver,
				fraction: 1.0
			);

			_ = ObjectiveCInterop.Send(context, "flushGraphics");
		}
		finally
		{
			_ = ObjectiveCInterop.Send(contextClass, "restoreGraphicsState");
		}
	}

	private static RasterImage? ReadPixels(IntPtr bitmap, int pixelSize)
	{
		IntPtr data = ObjectiveCInterop.Send(bitmap, "bitmapData");
		int bytesPerRow = (int)ObjectiveCInterop.Send(bitmap, "bytesPerRow");

		if (data == IntPtr.Zero || bytesPerRow < pixelSize * 4)
			return null;

		byte[] row = new byte[bytesPerRow];
		byte[] pixels = new byte[pixelSize * pixelSize * 4];

		for (int y = 0; y < pixelSize; y++)
		{
			Marshal.Copy(source: data + (y * bytesPerRow), destination: row, startIndex: 0, length: bytesPerRow);

			for (int x = 0; x < pixelSize; x++)
				ShellPixelOperations.Unpremultiply(row.AsSpan(x * 4, 4), pixels.AsSpan(((y * pixelSize) + x) * 4, 4));
		}

		return new RasterImage(pixelSize, pixelSize, pixels);
	}
}
