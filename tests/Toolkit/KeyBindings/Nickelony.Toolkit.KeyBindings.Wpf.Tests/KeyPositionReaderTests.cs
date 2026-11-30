using System.Windows.Input;
using System.Windows.Interop;
using Nickelony.Toolkit.KeyBindings.Testing;

namespace Nickelony.Toolkit.KeyBindings.Wpf.Tests;

/// <summary>
/// Covers how the WPF adapter finds the place of a key event: from the scan code of the routed key message,
/// or from the layout of the thread.
/// </summary>
[TestClass]
public sealed class KeyPositionReaderTests
{
	private const int WmKeyDown = 0x0100;
	private const int WmKeyUp = 0x0101;
	private const int WmSysKeyDown = 0x0104;

	private const nint UsLayout = 0x04090409;

	private static MSG KeyMessage(int message, char virtualKey, int scanCode, bool extended = false)
	{
		long lParam = 1 | ((long)scanCode << 16) | (extended ? 1L << 24 : 0);

		return new MSG
		{
			message = message,
			wParam = virtualKey,
			lParam = (nint)lParam,
		};
	}

	/// <summary>
	/// Primitives that fail the test when the reader asks the layout, so a test of the message proves the message
	/// was enough.
	/// </summary>
	private static KeyboardLayoutPrimitives LayoutNotAsked()
	{
		return new(
			GetCurrentThreadId: () => throw new InvalidOperationException("The thread was asked."),
			GetLayout: _ => throw new InvalidOperationException("The layout was asked."),
			GetVirtualKey: (_, _) => throw new InvalidOperationException("The layout was asked."),
			GetScanCode: (_, _) => throw new InvalidOperationException("The layout was asked."),
			GetCapLabel: (_, _, _) => throw new InvalidOperationException("The layout was asked."),
			GetKeyName: _ => throw new InvalidOperationException("The layout was asked.")
		);
	}

	/// <summary>The scan code of the routed key message names the place, whatever the layout gives the key.</summary>
	[TestMethod]
	[DataRow(WmKeyDown, 'W', 0x11, KeyCode.W)]
	[DataRow(WmKeyUp, 'W', 0x11, KeyCode.W)]
	[DataRow(WmSysKeyDown, 'W', 0x11, KeyCode.W)]
	[DataRow(WmKeyDown, 'A', 0x1E, KeyCode.A)]
	public void GetPosition_ACurrentKeyMessage_NamesThePlaceOfItsScanCode(int message, char virtualKey, int scanCode, KeyCode expected)
	{
		KeyCode? position = KeyPositionReader.GetPosition(
			KeyInterop.KeyFromVirtualKey(virtualKey),
			KeyMessage(message, virtualKey, scanCode),
			LayoutNotAsked()
		);

		Assert.AreEqual(expected, position);
	}

	/// <summary>
	/// On AZERTY the key that reports the virtual key Z sits at the place of W, so the scan code and not the virtual
	/// key names the place.
	/// </summary>
	[TestMethod]
	public void GetPosition_TheKeyOfAnotherLayout_NamesThePlaceOfTheScanCodeAndNotTheKey()
	{
		KeyCode? position = KeyPositionReader.GetPosition(Key.Z, KeyMessage(WmKeyDown, 'Z', 0x11), LayoutNotAsked());
		Assert.AreEqual(KeyCode.W, position);
	}

	[TestMethod]
	public void GetPosition_AnExtendedKeyMessage_NamesNoPlace()
	{
		// The extended Insert key and the keypad keys share scan codes with main-block keys, so the extended flag is the difference.
		Assert.IsNull(
			KeyPositionReader.GetPosition(
				Key.Insert,
				KeyMessage(message: WmKeyDown, virtualKey: (char)0x2D, scanCode: 0x52, extended: true),
				LayoutNotAsked()
			)
		);

		Assert.IsNull(
			KeyPositionReader.GetPosition(Key.W, KeyMessage(message: WmKeyDown, virtualKey: 'W', scanCode: 0x11, extended: true), LayoutNotAsked())
		);
	}

	[TestMethod]
	public void GetPosition_AMessageThatIsNoKeyMessage_IsNotTheMessageOfTheEvent()
	{
		var keyboard = new FakeWindowsKeyboard(UsLayout);

		var charMessage = new MSG
		{
			message = 0x0102,
			wParam = 'W',
			lParam = (nint)(1 | (0x20 << 16)),
		};

		// The scan code 0x20 of this message belongs to D, and the event is the key W, so the answer comes from the layout.
		Assert.AreEqual(KeyCode.W, KeyPositionReader.GetPosition(Key.W, charMessage, keyboard.Primitives));
	}

	/// <summary>
	/// A message of another key is stale for an event that code synthesized, so the reader asks the layout.
	/// </summary>
	[TestMethod]
	public void GetPosition_AMessageOfAnotherKey_FallsBackToTheLayout()
	{
		var keyboard = new FakeWindowsKeyboard(UsLayout);
		Assert.AreEqual(KeyCode.W, KeyPositionReader.GetPosition(Key.W, KeyMessage(WmKeyDown, 'D', 0x20), keyboard.Primitives));
	}

	[TestMethod]
	public void GetPosition_NoKeyMessage_ReadsTheScanCodeFromTheLayoutOfTheThread()
	{
		var keyboard = new FakeWindowsKeyboard(UsLayout);

		foreach ((_, KeyCode position) in WindowsKeyTable.s_places)
		{
			Key key = KeyInterop.KeyFromVirtualKey((int)FakeWindowsKeyboard.GetUsVirtualKey(position));
			Assert.AreEqual(position, KeyPositionReader.GetPosition(key, default, keyboard.Primitives), position.ToString());
		}
	}

	/// <summary>
	/// A virtual key that the layout puts at another place reads as that place: the key labeled Z of an AZERTY keyboard
	/// is at the place of W.
	/// </summary>
	[TestMethod]
	public void GetPosition_NoKeyMessageUnderAnotherLayout_NamesThePlaceTheLayoutGivesTheKey()
	{
		const nint azerty = 0x040C040C;

		FakeWindowsKeyboard keyboard = new FakeWindowsKeyboard(UsLayout).AddUsLayout(azerty);

		keyboard.SetPlace(handle: azerty, position: KeyCode.W, virtualKey: 0x5A).SetPlace(handle: azerty, position: KeyCode.Z, virtualKey: 0x57);
		keyboard.Active = azerty;

		Assert.AreEqual(KeyCode.W, KeyPositionReader.GetPosition(Key.Z, default, keyboard.Primitives));
		Assert.AreEqual(KeyCode.Z, KeyPositionReader.GetPosition(Key.W, default, keyboard.Primitives));
	}

	[TestMethod]
	public void GetPosition_NoKeyMessageAndAnExtendedScanCode_NamesNoPlace()
	{
		KeyboardLayoutPrimitives primitives = LayoutNotAsked() with { GetLayout = _ => UsLayout, GetScanCode = (_, _) => 0xE04D };
		Assert.IsNull(KeyPositionReader.GetPosition(Key.Right, default, primitives));
	}

	[TestMethod]
	public void GetPosition_AKeyThatTheLayoutGivesNoScanCode_NamesNoPlace()
	{
		var keyboard = new FakeWindowsKeyboard(UsLayout);
		Assert.IsNull(KeyPositionReader.GetPosition(Key.F5, default, keyboard.Primitives));
	}

	[TestMethod]
	public void GetPosition_NoKey_NamesNoPlace() =>
		Assert.IsNull(KeyPositionReader.GetPosition(Key.None, KeyMessage(WmKeyDown, 'W', 0x11), LayoutNotAsked()));

	/// <summary>
	/// The message of a key that an input method took carries the processing key and the scan code of the press.
	/// </summary>
	[TestMethod]
	public void GetPosition_TheProcessingKeyOfAnInputMethod_NamesThePlaceOfTheProcessedKey()
	{
		MSG message = KeyMessage(WmKeyDown, (char)0xE5, 0x1E);
		Assert.AreEqual(KeyCode.A, KeyPositionReader.GetPosition(Key.A, message, LayoutNotAsked()));
	}
}
