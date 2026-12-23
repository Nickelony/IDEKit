using System.Globalization;

namespace Nickelony.Toolkit.AsyncCoordination.Tests;

/// <summary>
/// Pins the context of a callback: it sees the values of the flow that the context was captured in and none of the caller,
/// it leaves nothing behind, and it keeps what belongs to the calling thread.
/// </summary>
[TestClass]
public sealed class CallbackContextTests
{
	private readonly AsyncLocal<string?> _caller = new();

	[TestMethod]
	public void Run_SeesTheFlowOfTheCapture_AndNotTheOneOfTheCaller()
	{
		_caller.Value = "owner";

		CallbackContext context = CallbackContext.Capture();

		_caller.Value = "assistant";

		string? seen = null;
		context.Run(() => { seen = _caller.Value; });

		Assert.AreEqual("owner", seen);
		Assert.AreEqual("owner", context.Run(() => _caller.Value));
		Assert.AreEqual("assistant", _caller.Value);
	}

	[TestMethod]
	public void Run_LeavesNothingThatTheCallbackSet()
	{
		CallbackContext context = CallbackContext.Capture();

		context.Run(() => { _caller.Value = "handler"; });

		Assert.IsNull(_caller.Value);
		Assert.IsNull(context.Run(() => _caller.Value));
	}

	[TestMethod]
	public void Capture_WhileTheFlowIsSuppressed_CapturesTheContextAndKeepsTheFlowSuppressed()
	{
		_caller.Value = "owner";
		CallbackContext context;

		using (ExecutionContext.SuppressFlow())
		{
			context = CallbackContext.Capture();
			Assert.IsTrue(ExecutionContext.IsFlowSuppressed());
		}

		Assert.IsFalse(ExecutionContext.IsFlowSuppressed());

		_caller.Value = "assistant";

		Assert.AreEqual("owner", context.Run(() => _caller.Value));
	}

	[TestMethod]
	public void Run_KeepsTheThreadItsSynchronizationContextAndItsCultures()
	{
		CallbackContext context = CallbackContext.Capture();

		SynchronizationContext? before = SynchronizationContext.Current;
		(CultureInfo culture, CultureInfo uiCulture) = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
		SynchronizationContext current = new();

		try
		{
			SynchronizationContext.SetSynchronizationContext(current);
			CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
			CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr-FR");

			context.Run(() =>
			{
				Assert.AreSame(current, SynchronizationContext.Current);
				Assert.AreEqual("de-DE", CultureInfo.CurrentCulture.Name);
				Assert.AreEqual("fr-FR", CultureInfo.CurrentUICulture.Name);
			});

			Assert.AreEqual("de-DE", CultureInfo.CurrentCulture.Name);
		}
		finally
		{
			SynchronizationContext.SetSynchronizationContext(before);
			(CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (culture, uiCulture);
		}
	}

	// The caller waits for the callback, so the owner of the operation has to know a call that would wait for the caller.
	[TestMethod]
	public void Run_TakesTheReentryMarksOfTheCallerAlong_AndLeavesTheOnesOfTheCallback()
	{
		ReentryMark<string> file = new();
		ReentryMark<string> undo = new();

		file.Value = "of the capture";

		CallbackContext context = CallbackContext.Capture();

		file.Value = null;
		undo.Value = "undo";

		context.Run(() =>
		{
			Assert.IsNull(file.Value);
			Assert.AreEqual("undo", undo.Value);

			file.Value = "of the callback";
			undo.Value = null;
		});

		Assert.IsNull(file.Value);
		Assert.AreEqual("undo", undo.Value);
	}

	[TestMethod]
	public void Run_LetsAnExceptionReachTheCaller()
	{
		CallbackContext context = CallbackContext.Capture();
		var failure = new InvalidOperationException("host failure");

		Assert.AreSame(failure, Assert.ThrowsExactly<InvalidOperationException>(() => context.Run(() => throw failure)));
	}
}
