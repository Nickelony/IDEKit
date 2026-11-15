namespace Nickelony.Toolkit.Windowing.Tests;

/// <summary>
/// Verifies that the progress of a taskbar button reaches the native call of its window system, and what the handle reports elsewhere.
/// </summary>
[TestClass]
public sealed class TaskbarProgressHandleTests
{
	[TestMethod]
	public void Create_OfAWin32Window_OpensTheTaskbarOfThatWindowAndIsShown()
	{
		var taskbar = new RecordingTaskbar();

		using TaskbarProgressHandle handle = TaskbarProgressHandle.Create(new NativeWindow(42, NativeWindowKind.Win32), taskbar.Primitives);

		Assert.AreEqual((nint)42, taskbar.Opened.Single());
		Assert.IsTrue(handle.IsShown);
	}

	[TestMethod]
	[DataRow(NativeWindowKind.Cocoa)]
	[DataRow(NativeWindowKind.X11)]
	[DataRow(NativeWindowKind.Unknown)]
	public void Create_OfAWindowSystemWithNoTaskbarProgress_OpensNothingAndIsNotShown(NativeWindowKind kind)
	{
		var taskbar = new RecordingTaskbar();

		using TaskbarProgressHandle handle = TaskbarProgressHandle.Create(new NativeWindow(42, kind), taskbar.Primitives);

		handle.Set(TaskbarProgressState.Normal, 0.5);

		Assert.IsEmpty(taskbar.Opened);
		Assert.IsEmpty(taskbar.Shown);
		Assert.IsFalse(handle.IsShown);
	}

	[TestMethod]
	public void Create_WhenTheShellOffersNoTaskbar_IsNotShownAndDisposesQuietly()
	{
		var taskbar = new RecordingTaskbar { Available = false };

		TaskbarProgressHandle handle = TaskbarProgressHandle.Create(new NativeWindow(1, NativeWindowKind.Win32), taskbar.Primitives);

		handle.Set(TaskbarProgressState.Indeterminate);
		handle.Dispose();

		Assert.IsFalse(handle.IsShown);
		Assert.IsEmpty(taskbar.Shown);
	}

	[TestMethod]
	[DataRow(TaskbarProgressState.Normal, 0.25, TaskbarProgressState.Normal, 0.25)]
	[DataRow(TaskbarProgressState.Error, 1.0, TaskbarProgressState.Error, 1.0)]
	[DataRow(TaskbarProgressState.Paused, 0.0, TaskbarProgressState.Paused, 0.0)]
	[DataRow(TaskbarProgressState.Indeterminate, 0.0, TaskbarProgressState.Indeterminate, 0.0)]
	[DataRow(TaskbarProgressState.Normal, 2.0, TaskbarProgressState.Normal, 1.0)]
	[DataRow(TaskbarProgressState.Normal, -3.0, TaskbarProgressState.Normal, 0.0)]
	[DataRow(TaskbarProgressState.Normal, double.NaN, TaskbarProgressState.Normal, 0.0)]
	public void Set_PassesTheStateAndTheFractionClampedToTheUnitRange(TaskbarProgressState state, double fraction, TaskbarProgressState shownState, double shownFraction)
	{
		var taskbar = new RecordingTaskbar();

		using TaskbarProgressHandle handle = TaskbarProgressHandle.Create(new NativeWindow(1, NativeWindowKind.Win32), taskbar.Primitives);

		handle.Set(state, fraction);

		Assert.AreEqual((shownState, shownFraction), taskbar.Shown.Single());
	}

	[TestMethod]
	public void Set_WithoutAFraction_ShowsAFractionOfZero()
	{
		var taskbar = new RecordingTaskbar();

		using TaskbarProgressHandle handle = TaskbarProgressHandle.Create(new NativeWindow(1, NativeWindowKind.Win32), taskbar.Primitives);

		handle.Set(TaskbarProgressState.Paused);

		Assert.AreEqual((TaskbarProgressState.Paused, 0.0), taskbar.Shown.Single());
	}

	[TestMethod]
	public void Set_WithAnUnknownState_Throws()
	{
		using TaskbarProgressHandle handle = TaskbarProgressHandle.Create(new NativeWindow(1, NativeWindowKind.Win32), new RecordingTaskbar().Primitives);
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => handle.Set((TaskbarProgressState)99));
	}

	[TestMethod]
	public void Dispose_ClearsTheProgressOnceWhateverTheNumberOfCalls()
	{
		var taskbar = new RecordingTaskbar();
		TaskbarProgressHandle handle = TaskbarProgressHandle.Create(new NativeWindow(1, NativeWindowKind.Win32), taskbar.Primitives);

		handle.Set(TaskbarProgressState.Normal, 0.5);

		handle.Dispose();
		handle.Dispose();

		Assert.AreSequenceEqual([(TaskbarProgressState.Normal, 0.5), (TaskbarProgressState.None, 0.0)], taskbar.Shown);
		Assert.IsFalse(handle.IsShown);
	}

	[TestMethod]
	public void Set_AfterDispose_Throws()
	{
		TaskbarProgressHandle handle = TaskbarProgressHandle.Create(new NativeWindow(1, NativeWindowKind.Win32), new RecordingTaskbar().Primitives);

		handle.Dispose();

		Assert.ThrowsExactly<ObjectDisposedException>(() => handle.Set(TaskbarProgressState.Normal, 0.5));
	}

	[TestMethod]
	public void Set_AfterDisposeOfAHandleThatShowsNothing_Throws()
	{
		TaskbarProgressHandle handle = TaskbarProgressHandle.Create(new NativeWindow(1, NativeWindowKind.Cocoa), new RecordingTaskbar().Primitives);

		handle.Dispose();

		Assert.ThrowsExactly<ObjectDisposedException>(() => handle.Set(TaskbarProgressState.Normal, 0.5));
	}

	[TestMethod]
	public void Create_OfAHandleThatNoWindowHas_DoesNotThrowOnThisPlatform()
	{
		foreach (NativeWindowKind kind in Enum.GetValues<NativeWindowKind>())
		{
			using TaskbarProgressHandle handle = TaskbarProgressHandle.Create(new NativeWindow(0, kind));
			Assert.IsFalse(handle.IsShown, $"{kind} with no window shows no progress.");
		}
	}

	[TestMethod]
	public void Set_OnAWindowThatDoesNotExist_ReachesTheShellWithoutThrowing()
	{
		// On Windows this opens the taskbar list of the shell and the shell rejects the handle; elsewhere nothing is shown. Neither throws.
		using TaskbarProgressHandle handle = TaskbarProgressHandle.Create(new NativeWindow(1, NativeWindowKind.Win32));

		handle.Set(TaskbarProgressState.Indeterminate);
		handle.Set(TaskbarProgressState.Normal, 0.5);
		handle.Set(TaskbarProgressState.Error, 1);
		handle.Set(TaskbarProgressState.Paused, 0.2);
		handle.Set(TaskbarProgressState.None);

		if (!OperatingSystem.IsWindows())
			Assert.IsFalse(handle.IsShown);
	}

	private sealed class RecordingTaskbar
	{
		public List<nint> Opened { get; } = [];

		public List<(TaskbarProgressState State, double Fraction)> Shown { get; } = [];

		public bool Available { get; init; } = true;

		public TaskbarProgressPrimitives Primitives => new(Win32: Open);

		private Action<TaskbarProgressState, double>? Open(nint window)
		{
			Opened.Add(window);
			return Available ? (state, fraction) => Shown.Add((state, fraction)) : null;
		}
	}
}
