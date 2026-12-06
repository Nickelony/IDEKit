namespace Nickelony.Toolkit.QuickPick.Tests;

public sealed partial class QuickPickControllerTests
{
	[TestMethod]
	public void Dismiss_TellsTheModeItIsDeactivatedAfterThePreviewWasCanceled()
	{
		ScriptedQuickPickProvider provider = ProviderOf("", "alpha");

		using var host = new QuickPickTestHost(provider);

		host.Open();
		host.Controller.Dismiss();

		Assert.AreSequenceEqual([0], provider.DeactivationLog);
		Assert.AreSequenceEqual(["preview:alpha", "cancel"], provider.PreviewLog);
	}

	[TestMethod]
	public void Dismiss_WithoutAnOpenSession_DeactivatesNothing()
	{
		ScriptedQuickPickProvider provider = ProviderOf("", "alpha");

		using var host = new QuickPickTestHost(provider);

		host.Controller.Dismiss();

		Assert.IsEmpty(provider.DeactivationLog);
	}

	[TestMethod]
	public void AcceptAsync_DeactivatesTheModeBeforeTheProviderAccepts()
	{
		ScriptedQuickPickProvider provider = ProviderOf("", "alpha");

		using var host = new QuickPickTestHost(provider);

		host.Open();

		Assert.IsTrue(host.Accept());
		Assert.AreSequenceEqual([0], provider.DeactivationLog);
		Assert.HasCount(1, provider.Accepted);
	}

	[TestMethod]
	public void SetText_WithinOneMode_DoesNotDeactivateIt()
	{
		ScriptedQuickPickProvider provider = ProviderOf("", "alpha", "beta");

		using var host = new QuickPickTestHost(provider);

		host.Open();

		host.Type("al");
		host.Type("alp");

		Assert.IsEmpty(provider.DeactivationLog);
	}

	[TestMethod]
	public void SetText_ToAnotherMode_DeactivatesTheModeItLeft()
	{
		ScriptedQuickPickProvider files = ProviderOf("", "alpha");
		ScriptedQuickPickProvider commands = ProviderOf(">", "run");

		using var host = new QuickPickTestHost(files, commands);

		host.Open();
		host.Controller.SetText(">");

		Assert.AreSequenceEqual([0], files.DeactivationLog);
		Assert.IsEmpty(commands.DeactivationLog);

		host.Controller.Dismiss();

		Assert.HasCount(1, files.DeactivationLog);
		Assert.HasCount(1, commands.DeactivationLog);
	}

	[TestMethod]
	public void Open_WhileASessionIsOpen_DeactivatesTheModeOfTheEndedSession()
	{
		ScriptedQuickPickProvider provider = ProviderOf("", "alpha");

		using var host = new QuickPickTestHost(provider);

		host.Open();
		host.Controller.Open();

		Assert.HasCount(1, provider.DeactivationLog);
	}

	[TestMethod]
	public void Dispose_DeactivatesTheModeOfTheOpenSession()
	{
		ScriptedQuickPickProvider provider = ProviderOf("", "alpha");
		var host = new QuickPickTestHost(provider);

		host.Open();
		host.Dispose();

		Assert.HasCount(1, provider.DeactivationLog);
	}

	[TestMethod]
	public void Dismiss_AModeWhoseDeactivationThrows_IsContainedAndReported()
	{
		ScriptedQuickPickProvider provider = ProviderOf("", "alpha");

		provider.DeactivationFault = new InvalidOperationException("release failed");

		using var host = new QuickPickTestHost(provider);

		host.Open();
		host.Controller.Dismiss();

		Assert.IsFalse(host.Controller.State.IsOpen);
		Assert.AreEqual("release failed", host.Faults.Single().Message);
	}

	[TestMethod]
	public void SetText_AModeWithItsOwnQueryDelay_StartsTheQueryAfterThatDelayAndNotAfterTheDelayOfTheController()
	{
		ScriptedQuickPickProvider provider = ProviderOf("", "alpha");

		provider.QueryDelay = TimeSpan.FromMilliseconds(200);

		using var host = new QuickPickTestHost(provider);

		host.Open();
		host.Controller.SetText("a");
		host.Dispatcher.Advance(QuickPickControllerOptions.Default.QueryDebounceDelay);

		Assert.HasCount(1, provider.Requests);

		host.Dispatcher.Advance(TimeSpan.FromMilliseconds(149));

		Assert.HasCount(1, provider.Requests);

		host.Dispatcher.Advance(TimeSpan.FromMilliseconds(1));

		Assert.HasCount(2, provider.Requests);
	}

	[TestMethod]
	public void SetText_AModeWithoutADelayOfItsOwn_UsesTheDelayOfTheController()
	{
		ScriptedQuickPickProvider provider = ProviderOf("", "alpha");

		using var host = new QuickPickTestHost(provider);

		host.Open();
		host.Controller.SetText("a");
		host.Dispatcher.Advance(QuickPickControllerOptions.Default.QueryDebounceDelay);

		Assert.HasCount(2, provider.Requests);
	}

	[TestMethod]
	public void SetText_AModeWhoseDelayIsNegativeOrThrows_UsesTheDelayOfTheController()
	{
		ScriptedQuickPickProvider negative = ProviderOf("", "alpha");

		negative.QueryDelay = TimeSpan.FromMilliseconds(-5);

		using (var host = new QuickPickTestHost(negative))
		{
			host.Open();
			host.Controller.SetText("a");
			host.Dispatcher.Advance(QuickPickControllerOptions.Default.QueryDebounceDelay);

			Assert.HasCount(2, negative.Requests);
		}

		ScriptedQuickPickProvider throwing = ProviderOf("", "alpha");

		throwing.QueryDelayFault = new InvalidOperationException("no delay");

		using (var host = new QuickPickTestHost(throwing))
		{
			host.Open();
			host.Controller.SetText("a");
			host.Dispatcher.Advance(QuickPickControllerOptions.Default.QueryDebounceDelay);

			Assert.HasCount(2, throwing.Requests);
			Assert.IsNotEmpty(host.Faults);
		}
	}

	[TestMethod]
	public void SetText_ReadsTheDelayOfTheModeThatTheTextSelects()
	{
		ScriptedQuickPickProvider files = ProviderOf("", "alpha");
		ScriptedQuickPickProvider symbols = ProviderOf("#", "sym");

		symbols.QueryDelay = TimeSpan.FromMilliseconds(200);

		using var host = new QuickPickTestHost(files, symbols);

		host.Open("#");
		host.Controller.SetText("#s");
		host.Dispatcher.Advance(QuickPickControllerOptions.Default.QueryDebounceDelay);

		Assert.HasCount(1, symbols.Requests);

		host.Dispatcher.Advance(TimeSpan.FromMilliseconds(150));

		Assert.HasCount(2, symbols.Requests);
	}

	[TestMethod]
	public void ItemsChanged_WhileTheModeIsOpen_RefreshesTheQuery()
	{
		ScriptedQuickPickProvider provider = ProviderOf("", "alpha");

		using var host = new QuickPickTestHost(provider);

		host.Open();

		provider.Items.Add(ScriptedQuickPickProvider.Item("beta"));
		provider.RaiseItemsChanged();
		host.Dispatcher.PumpUntil(() => host.Keys.Count == 2);

		Assert.AreSequenceEqual(["alpha", "beta"], host.Keys);
		Assert.HasCount(2, provider.Requests);
	}

	[TestMethod]
	public void ItemsChanged_OnAPoolThread_RefreshesOnTheDispatcherThread()
	{
		ScriptedQuickPickProvider provider = ProviderOf("", "alpha");

		using var host = new QuickPickTestHost(provider);

		host.Open();

		provider.Items.Add(ScriptedQuickPickProvider.Item("beta"));

		// A dedicated thread is never the test thread, while Task.Run(...).Wait() can run the task inline on it.
		var raiser = new Thread(provider.RaiseItemsChanged);

		raiser.Start();
		raiser.Join();
		host.Dispatcher.PumpUntil(() => host.Keys.Count == 2);

		Assert.AreSequenceEqual(["alpha", "beta"], host.Keys);
		Assert.AreEqual(host.Dispatcher.OwnerThreadId, provider.RequestThreadIds[1]);
	}

	[TestMethod]
	public void ItemsChanged_OfAModeThatIsNotOpen_RefreshesNothing()
	{
		ScriptedQuickPickProvider files = ProviderOf("", "alpha");
		ScriptedQuickPickProvider commands = ProviderOf(">", "run");

		using var host = new QuickPickTestHost(files, commands);

		host.Open();

		Assert.AreEqual(1, files.ItemsChangedListenerCount);
		Assert.AreEqual(0, commands.ItemsChangedListenerCount);

		commands.RaiseItemsChanged();
		host.Dispatcher.Advance(TimeSpan.FromSeconds(1));

		Assert.IsEmpty(commands.Requests);
		Assert.HasCount(1, files.Requests);
	}

	[TestMethod]
	public void ItemsChanged_TheControllerListensOnlyToTheModeOfTheOpenSession()
	{
		ScriptedQuickPickProvider files = ProviderOf("", "alpha");
		ScriptedQuickPickProvider commands = ProviderOf(">", "run");

		using var host = new QuickPickTestHost(files, commands);

		Assert.AreEqual(0, files.ItemsChangedListenerCount);

		host.Open();
		host.Controller.SetText(">");

		Assert.AreEqual(0, files.ItemsChangedListenerCount);
		Assert.AreEqual(1, commands.ItemsChangedListenerCount);

		host.Controller.Dismiss();

		Assert.AreEqual(0, commands.ItemsChangedListenerCount);

		host.Open();
		host.Controller.Dispose();

		Assert.AreEqual(0, files.ItemsChangedListenerCount);
	}

	[TestMethod]
	public void SetModes_BeforeTheNextOpen_StartsTheSessionWithTheNewModes()
	{
		ScriptedQuickPickProvider oldFiles = ProviderOf("", "old");
		ScriptedQuickPickProvider newFiles = ProviderOf("", "new");
		ScriptedQuickPickProvider commands = ProviderOf(">", "run");

		using var host = new QuickPickTestHost(oldFiles);

		host.Controller.SetModes(Modes(newFiles, commands));
		host.Open();

		Assert.AreSequenceEqual(["new"], host.Keys);
		Assert.IsEmpty(oldFiles.Requests);

		host.Controller.SetText(">");
		host.PassDebounce();

		Assert.HasCount(1, commands.Requests);
	}

	[TestMethod]
	public void SetModes_WhileASessionIsOpen_KeepsTheModesOfThatSessionUntilTheNextOpen()
	{
		ScriptedQuickPickProvider oldFiles = ProviderOf("", "old");
		ScriptedQuickPickProvider newFiles = ProviderOf("", "new");

		using var host = new QuickPickTestHost(oldFiles);

		host.Open();
		host.Controller.SetModes(Modes(newFiles));
		host.Refresh();

		Assert.AreSequenceEqual(["old"], host.Keys);
		Assert.IsEmpty(newFiles.Requests);
		Assert.IsEmpty(oldFiles.DeactivationLog);
		Assert.AreEqual(1, oldFiles.ItemsChangedListenerCount);
		Assert.AreEqual(0, newFiles.ItemsChangedListenerCount);

		host.Controller.Dismiss();
		host.Open();

		Assert.AreSequenceEqual(["new"], host.Keys);
		Assert.HasCount(1, newFiles.Requests);
		Assert.AreEqual(0, oldFiles.ItemsChangedListenerCount);
		Assert.AreEqual(1, newFiles.ItemsChangedListenerCount);
	}

	[TestMethod]
	public void SetModes_AnAcceptInTheSessionThatWasOpenAtTheCall_RecordsUnderItsPrefix_AndTheNextOpenListsIt()
	{
		ScriptedQuickPickProvider oldFiles = ProviderOf("", "a", "b");
		ScriptedQuickPickProvider newFiles = ProviderOf("", "a", "b");

		oldFiles.RecentGroup = new QuickPickGroup("recent", "recently used");
		newFiles.RecentGroup = new QuickPickGroup("recent", "recently used");

		using var host = new QuickPickTestHost(oldFiles);
		var store = new RecordingQuickPickRecentStore();

		QuickPickController controller = host.CreateController(recentStore: store);

		host.Open();
		controller.SetModes(Modes(newFiles));
		controller.SetActiveRow(1);
		Assert.IsTrue(host.Accept());
		host.Open();

		Assert.AreSequenceEqual(["--recently used--", "b", "a"], host.RowTexts);
		Assert.HasCount(1, newFiles.Requests);
		Assert.AreSequenceEqual(["b"], [.. store.KeysOf("")]);
	}

	[TestMethod]
	public void SetModes_AnInvalidSet_ThrowsAndKeepsTheModes()
	{
		ScriptedQuickPickProvider files = ProviderOf("", "alpha");

		using var host = new QuickPickTestHost(files);

		Assert.ThrowsExactly<ArgumentNullException>(() => host.Controller.SetModes(null!));
		Assert.ThrowsExactly<ArgumentException>(() => host.Controller.SetModes([null!]));
		Assert.ThrowsExactly<ArgumentException>(() => host.Controller.SetModes(Modes(ProviderOf(">"), ProviderOf(">"))));
		Assert.ThrowsExactly<ArgumentException>(() => host.Controller.SetModes(Modes(ProviderOf("?"))));
		Assert.ThrowsExactly<ArgumentException>(() => host.Controller.SetModes([new QuickPickMode(files), new QuickPickMode(files, ">")]));
		Assert.ThrowsExactly<ArgumentException>(() => host.Controller.SetModes([new QuickPickMode(new ScriptedQuickPickProvider(null!))]));

		host.Open();

		Assert.AreSequenceEqual(["alpha"], host.Keys);
	}

	[TestMethod]
	public void SetModes_WithoutAnEmptyPrefixWhileTheHelpModeIsOff_ThrowsAndKeepsTheModes()
	{
		ScriptedQuickPickProvider files = ProviderOf("", "alpha");

		using var host = new QuickPickTestHost(files);

		QuickPickController controller = host.CreateController(options: QuickPickControllerOptions.Default with { EnableHelpMode = false });

		Assert.ThrowsExactly<ArgumentException>(() => controller.SetModes(Modes(ProviderOf(">"))));

		host.Open();

		Assert.AreSequenceEqual(["alpha"], host.Keys);
	}

	[TestMethod]
	public void SetModes_OnAnotherThread_Throws()
	{
		using var host = new QuickPickTestHost(ProviderOf("", "alpha"));
		QuickPickController controller = host.Controller;
		Exception? thrown = null;

		var thread = new Thread(() =>
		{
			try
			{
				controller.SetModes(Modes(ProviderOf("", "beta")));
			}
			catch (Exception exception)
			{
				thrown = exception;
			}
		});

		thread.Start();
		thread.Join();

		Assert.IsInstanceOfType<InvalidOperationException>(thrown);
	}

	[TestMethod]
	public void SetModes_AfterDispose_DoesNothing()
	{
		var host = new QuickPickTestHost(ProviderOf("", "alpha"));
		QuickPickController controller = host.Controller;

		host.Dispose();
		controller.SetModes(Modes(ProviderOf("", "beta")));
	}
}
