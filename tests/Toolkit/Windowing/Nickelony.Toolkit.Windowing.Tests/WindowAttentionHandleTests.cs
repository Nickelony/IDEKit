namespace Nickelony.Toolkit.Windowing.Tests;

/// <summary>Verifies that a request for attention reaches the native call of its window system and is taken back once.</summary>
[TestClass]
public sealed class WindowAttentionHandleTests
{
	[TestMethod]
	[DataRow(NativeWindowKind.Win32)]
	[DataRow(NativeWindowKind.Cocoa)]
	[DataRow(NativeWindowKind.X11)]
	public void Request_OfAKnownKind_CallsOnlyThePrimitiveOfThatWindowSystem(NativeWindowKind kind)
	{
		var attention = new RecordingAttention();

		using WindowAttentionHandle handle = WindowAttentionHandle.Request(new NativeWindow(42, kind), attention.Primitives);

		Assert.AreEqual((kind, (nint)42), attention.Asked.Single());
		Assert.IsTrue(handle.IsInForce);
	}

	[TestMethod]
	public void Request_OfAnUnknownKind_AsksNothingAndIsNotInForce()
	{
		var attention = new RecordingAttention();

		using WindowAttentionHandle handle = WindowAttentionHandle.Request(new NativeWindow(42, NativeWindowKind.Unknown), attention.Primitives);

		Assert.IsEmpty(attention.Asked);
		Assert.IsFalse(handle.IsInForce);
	}

	[TestMethod]
	public void Request_WhenThePlatformCannotMarkTheWindow_IsNotInForceAndDisposesQuietly()
	{
		var attention = new RecordingAttention { Available = false };

		WindowAttentionHandle handle = WindowAttentionHandle.Request(new NativeWindow(1, NativeWindowKind.Win32), attention.Primitives);

		Assert.IsFalse(handle.IsInForce);
		handle.Dispose();
		Assert.AreEqual(0, attention.TakenBack);
	}

	[TestMethod]
	public void Dispose_TakesTheRequestBackOnceWhateverTheNumberOfCalls()
	{
		var attention = new RecordingAttention();
		WindowAttentionHandle handle = WindowAttentionHandle.Request(new NativeWindow(1, NativeWindowKind.X11), attention.Primitives);

		handle.Dispose();
		handle.Dispose();

		Assert.AreEqual(1, attention.TakenBack);
		Assert.IsFalse(handle.IsInForce);
	}

	[TestMethod]
	public void Request_OfAHandleThatNoWindowHas_DoesNotThrowOnThisPlatform()
	{
		foreach (NativeWindowKind kind in Enum.GetValues<NativeWindowKind>())
		{
			using WindowAttentionHandle handle = WindowAttentionHandle.Request(new NativeWindow(0, kind));
			Assert.IsFalse(handle.IsInForce, $"{kind} with no window cannot be marked.");
		}
	}

	private sealed class RecordingAttention
	{
		public List<(NativeWindowKind Kind, nint Handle)> Asked { get; } = [];

		public int TakenBack { get; private set; }

		public bool Available { get; init; } = true;

		public AttentionPrimitives Primitives =>
			new(Win32: handle => Ask(NativeWindowKind.Win32, handle), Cocoa: handle => Ask(NativeWindowKind.Cocoa, handle), X11: handle => Ask(NativeWindowKind.X11, handle));

		private Action? Ask(NativeWindowKind kind, nint handle)
		{
			Asked.Add((kind, handle));
			return Available ? () => TakenBack++ : null;
		}
	}
}
