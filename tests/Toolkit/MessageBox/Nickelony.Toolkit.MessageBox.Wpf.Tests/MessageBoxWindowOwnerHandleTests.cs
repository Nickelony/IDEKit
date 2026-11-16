using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Form = System.Windows.Forms.Form;
using FormStartPosition = System.Windows.Forms.FormStartPosition;

namespace Nickelony.Toolkit.MessageBox.Wpf.Tests;

/// <summary>
/// Verifies <see cref="MessageBoxWindowOptions.OwnerHandle"/>: a WinForms window owns the box and the box
/// centers on it, a WPF owner wins, and a handle that is no window opens the box unowned.
/// </summary>
[STATestClass]
public sealed class MessageBoxWindowOwnerHandleTests
{
	private const uint GetOwnerCommand = 4;
	private const int CenterTolerance = 3;

	[TestMethod]
	public void Show_WithAHandle_OpensTheBoxOwnedByTheNativeWindow_CenteredOnIt()
	{
		using var host = new Form
		{
			StartPosition = FormStartPosition.Manual,
			Bounds = new Rectangle(x: 220, y: 160, width: 760, height: 480),
			ShowInTaskbar = false,
		};

		host.Show();

		Snapshot snapshot = Run(owner: null, ownerHandle: host.Handle);

		Assert.AreEqual(host.Handle, snapshot.NativeOwner);
		Assert.IsNull(snapshot.WpfOwner);

		(int hostX, int hostY) = Center(WindowRectangle(host.Handle));

		Assert.IsLessThanOrEqualTo(
			CenterTolerance,
			Math.Abs(snapshot.CenterX - hostX),
			$"The box is centered at {snapshot.CenterX}, the host at {hostX}."
		);

		Assert.IsLessThanOrEqualTo(
			CenterTolerance,
			Math.Abs(snapshot.CenterY - hostY),
			$"The box is centered at {snapshot.CenterY}, the host at {hostY}."
		);
	}

	[TestMethod]
	public void Show_WithAHandleAndAWpfOwner_TheWpfOwnerWins()
	{
		using var host = new Form
		{
			StartPosition = FormStartPosition.Manual,
			Bounds = new Rectangle(x: 220, y: 160, width: 760, height: 480),
			ShowInTaskbar = false,
		};

		host.Show();

		var wpfOwner = new Window
		{
			Left = 900,
			Top = 500,
			Width = 400,
			Height = 300,
			ShowInTaskbar = false,
		};

		try
		{
			wpfOwner.Show();

			Snapshot snapshot = Run(wpfOwner, ownerHandle: host.Handle);

			Assert.AreSame(wpfOwner, snapshot.WpfOwner);
			Assert.AreEqual(new WindowInteropHelper(wpfOwner).Handle, snapshot.NativeOwner);
		}
		finally
		{
			wpfOwner.Close();
		}
	}

	[TestMethod]
	public void Show_WithAHandleThatIsNoWindow_OpensTheBoxUnowned()
	{
		const nint noWindow = 0x7FFFFFF0;

		Snapshot snapshot = Run(owner: null, ownerHandle: noWindow);

		Assert.IsNull(snapshot.WpfOwner);
		Assert.AreNotEqual((IntPtr)noWindow, snapshot.NativeOwner);
	}

	[TestMethod]
	public void OwnerHandle_DefaultsToNone_AndIsKeptByAWithExpression()
	{
		Assert.AreEqual((nint)0, MessageBoxWindowOptions.Default.OwnerHandle);
		Assert.AreEqual((nint)42, (MessageBoxWindowOptions.Default with { OwnerHandle = 42 }).OwnerHandle);
	}

	[DllImport("user32.dll")]
	private static extern IntPtr GetWindow(IntPtr window, uint command);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetWindowRect(IntPtr window, out NativeRectangle rectangle);

	/// <summary>
	/// Makes the blocking call, and ends the modal box from a queued action that reads the owner and the position
	/// of the open box first.
	/// </summary>
	private static Snapshot Run(Window? owner, nint ownerHandle)
	{
		Snapshot? snapshot = null;
		Dispatcher dispatcher = Dispatcher.CurrentDispatcher;

		dispatcher.BeginInvoke(
			DispatcherPriority.Background,

			() =>
			{
				MessageBoxWindow box = PresentationSource
					.CurrentSources.OfType<PresentationSource>()
					.Select(source => source.RootVisual)
					.OfType<MessageBoxWindow>()
					.Single();

				IntPtr handle = new WindowInteropHelper(box).Handle;
				(int centerX, int centerY) = Center(WindowRectangle(handle));

				snapshot = new Snapshot(NativeOwner: GetWindow(handle, GetOwnerCommand), WpfOwner: box.Owner, centerX, centerY);
				box.Close();
			}
		);

		MessageBoxWindowOptions options = MessageBoxWindowTestHelpers.Quiet(MessageBoxWindowOptions.Default) with { OwnerHandle = ownerHandle };

		_ = MessageBoxWindow.Show(owner, message: "Text", caption: "Caption", options: options);

		return snapshot ?? throw new InvalidOperationException("The queued action did not run.");
	}

	private static NativeRectangle WindowRectangle(IntPtr window)
	{
		Assert.IsTrue(GetWindowRect(window, out NativeRectangle rectangle));
		return rectangle;
	}

	private static (int X, int Y) Center(NativeRectangle rectangle) =>
		((rectangle.Left + rectangle.Right) / 2, (rectangle.Top + rectangle.Bottom) / 2);

	/// <summary>What a test reads from the open box.</summary>
	private sealed record Snapshot(IntPtr NativeOwner, Window? WpfOwner, int CenterX, int CenterY);

	[StructLayout(LayoutKind.Sequential)]
	private readonly record struct NativeRectangle(int Left, int Top, int Right, int Bottom);
}
