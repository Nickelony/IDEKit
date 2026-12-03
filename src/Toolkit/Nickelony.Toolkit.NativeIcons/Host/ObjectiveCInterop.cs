using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Nickelony.Toolkit.NativeIcons.Platform;

/// <summary>
/// Calls the Objective-C runtime of macOS through <c>objc_msgSend</c>, for the few AppKit calls that draw the icon
/// of a file.
/// </summary>
/// <remarks>
/// <c>objc_msgSend</c> takes the receiver, the selector and the arguments of the method it sends, so each method
/// shape that the renderer needs has an overload with that shape. A value that is a pointer or an integer
/// travels as <see cref="IntPtr"/> or <see cref="nint"/>, a <c>BOOL</c> as <see cref="sbyte"/>, and a rectangle
/// as <see cref="ImageBounds"/>.
/// </remarks>
[SupportedOSPlatform("macos")]
internal static class ObjectiveCInterop
{
	private const string ObjcLibrary = "/usr/lib/libobjc.A.dylib";
	private const string AppKitLibrary = "/System/Library/Frameworks/AppKit.framework/AppKit";

	/// <summary>
	/// Loads the AppKit framework, so its classes are registered with the runtime of a process that has not used
	/// it yet.
	/// </summary>
	internal static void LoadAppKit() => _ = NativeLibrary.TryLoad(AppKitLibrary, out _);

	/// <summary>Finds a class by its name.</summary>
	internal static IntPtr Class(string name) => GetClassByName(NullTerminated(name));

	/// <summary>Registers a selector name with the runtime and returns the selector.</summary>
	internal static IntPtr Selector(string name) => RegisterSelector(NullTerminated(name));

	/// <summary>Sends a message that takes no argument.</summary>
	internal static IntPtr Send(IntPtr receiver, string selector) => SendMessage(receiver, Selector(selector));

	/// <summary>Sends a message that takes one object or pointer argument.</summary>
	internal static IntPtr Send(IntPtr receiver, string selector, IntPtr argument) => SendMessage(receiver, Selector(selector), argument);

	/// <summary>Creates an <c>NSString</c> from text.</summary>
	/// <returns>The string, which an autorelease pool owns.</returns>
	internal static IntPtr String(string text)
	{
		IntPtr utf8 = Marshal.StringToCoTaskMemUTF8(text);

		try
		{
			return Send(Class("NSString"), "stringWithUTF8String:", utf8);
		}
		finally
		{
			Marshal.FreeCoTaskMem(utf8);
		}
	}

	/// <summary>
	/// Sends
	/// <c>initWithBitmapDataPlanes:pixelsWide:pixelsHigh:bitsPerSample:samplesPerPixel:hasAlpha:isPlanar:colorSpaceName:bytesPerRow:bitsPerPixel:</c>.
	/// </summary>
	internal static IntPtr InitBitmap(IntPtr allocated, nint width, nint height, IntPtr colorSpaceName)
	{
		return SendInitBitmap(
			receiver: allocated,

			selector: Selector(
				"initWithBitmapDataPlanes:pixelsWide:pixelsHigh:bitsPerSample:samplesPerPixel:hasAlpha:isPlanar:colorSpaceName:bytesPerRow:bitsPerPixel:"
			),

			planes: IntPtr.Zero,
			width,
			height,
			bitsPerSample: 8,
			samplesPerPixel: 4,
			hasAlpha: 1,
			isPlanar: 0,
			colorSpaceName,
			bytesPerRow: 0,
			bitsPerPixel: 0
		);
	}

	/// <summary>Sends <c>drawInRect:fromRect:operation:fraction:</c> to an image.</summary>
	internal static void DrawInRect(IntPtr image, ImageBounds destination, ImageBounds source, nuint operation, double fraction) =>
		SendDraw(receiver: image, selector: Selector("drawInRect:fromRect:operation:fraction:"), destination, source, operation, fraction);

	private static byte[] NullTerminated(string text) => [.. System.Text.Encoding.UTF8.GetBytes(text), 0];

	[DllImport(ObjcLibrary, EntryPoint = "objc_getClass")]
	private static extern IntPtr GetClassByName(byte[] name);

	[DllImport(ObjcLibrary, EntryPoint = "sel_registerName")]
	private static extern IntPtr RegisterSelector(byte[] name);

	[DllImport(ObjcLibrary, EntryPoint = "objc_msgSend")]
	private static extern IntPtr SendMessage(IntPtr receiver, IntPtr selector);

	[DllImport(ObjcLibrary, EntryPoint = "objc_msgSend")]
	private static extern IntPtr SendMessage(IntPtr receiver, IntPtr selector, IntPtr argument);

	[DllImport(ObjcLibrary, EntryPoint = "objc_msgSend")]
	private static extern IntPtr SendInitBitmap(
		IntPtr receiver,
		IntPtr selector,
		IntPtr planes,
		nint width,
		nint height,
		nint bitsPerSample,
		nint samplesPerPixel,
		sbyte hasAlpha,
		sbyte isPlanar,
		IntPtr colorSpaceName,
		nint bytesPerRow,
		nint bitsPerPixel
	);

	[DllImport(ObjcLibrary, EntryPoint = "objc_msgSend")]
	private static extern void SendDraw(
		IntPtr receiver,
		IntPtr selector,
		ImageBounds destination,
		ImageBounds source,
		nuint operation,
		double fraction
	);
}
