#if AVALONIA
using Avalonia.Input;
using Avalonia.Media;

namespace Nickelony.Toolkit.QuickPick.Avalonia.Tests;

#else
using System.Windows.Input;
using System.Windows.Media;

namespace Nickelony.Toolkit.QuickPick.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the quick-pick presenter in its toolkit package: the popup that opens and closes with the session, the keys,
/// the rows it draws with their highlights, groups and hooks, and the events that end a session.
/// The ranking and the session rules are covered by the controller tests, which run without a toolkit.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class QuickPickPresenterTests
{
	private static ScriptedQuickPickProvider ProviderOf(params string[] keys)
	{
		var provider = new ScriptedQuickPickProvider();

		provider.Items.AddRange(keys.Select(key => ScriptedQuickPickProvider.Item(key)));

		return provider;
	}

	[TestMethod]
	public void Constructor_NullArguments_Throw()
	{
		using var host = new QuickPickPresenterTestHost(ProviderOf());

		Assert.ThrowsExactly<ArgumentNullException>(() => new QuickPickPresenter(null!, host.Controller));
		Assert.ThrowsExactly<ArgumentNullException>(() => new QuickPickPresenter(host.Host, null!));
	}

	[TestMethod]
	public void ATimedOutWait_NamesWhatItWaitedForAndTheCallThatClosedTheSession()
	{
		using var host = new QuickPickPresenterTestHost(ProviderOf("alpha"));

		host.Open();
		host.Controller.Dismiss();

		string state = host.DescribeState();

		Assert.Contains("closed", state);
		Assert.Contains(nameof(QuickPickController.Dismiss), state);

		var failure = Assert.ThrowsExactly<AssertFailedException>(() =>
			host.PumpUntil("a row that never comes", () => false, timeout: TimeSpan.FromMilliseconds(50.0))
		);

		Assert.Contains("Timed out waiting for a row that never comes.", failure.Message);
		Assert.Contains("The session is closed", failure.Message);
	}

	[TestMethod]
	public void Open_ShowsThePopupWithTheFirstRowActive()
	{
		using var host = new QuickPickPresenterTestHost(ProviderOf("alpha", "beta", "gamma"));

		Assert.IsFalse(host.Presenter.IsOpen);

		host.Open();

		Assert.IsTrue(host.Presenter.IsOpen);
		Assert.IsTrue(host.Presenter.Popup.IsOpen);
		Assert.HasCount(3, host.Presenter.List.Items);
		Assert.AreEqual(0, host.Presenter.List.SelectedIndex);
	}

	[TestMethod]
	public void Open_GivesTheInputTheKeyboardFocus()
	{
		using var host = new QuickPickPresenterTestHost(ProviderOf("alpha"));

		host.Open();

		Assert.IsTrue(TestQuickPickInput.IsFocused(host.Presenter.Input));
	}

	[TestMethod]
	public void Open_WithADisabledFirstItem_ActivatesTheFirstEnabledRow()
	{
		var provider = new ScriptedQuickPickProvider();

		provider.Items.Add(ScriptedQuickPickProvider.Item("off", isEnabled: false));
		provider.Items.Add(ScriptedQuickPickProvider.Item("on"));

		using var host = new QuickPickPresenterTestHost(provider);

		host.Open();

		Assert.AreEqual(1, host.Presenter.List.SelectedIndex);
	}

	[TestMethod]
	public void Open_ShowsThePlaceholderOfTheModeUntilTheUserTypes()
	{
		using var host = new QuickPickPresenterTestHost(ProviderOf("alpha", "beta"));

		host.Open();

		Assert.AreEqual(host.Provider.Placeholder, host.Presenter.Placeholder.Text);
		Assert.IsTrue(TestQuickPickInput.IsShown(host.Presenter.Placeholder));

		host.Type("a");

		Assert.IsFalse(TestQuickPickInput.IsShown(host.Presenter.Placeholder));
	}

	[TestMethod]
	public void Open_WithAThousandRows_RealizesFarFewerContainersThanRows()
	{
		const int rowCount = 1000;

		using var host = new QuickPickPresenterTestHost(ProviderOf([.. Enumerable.Range(0, rowCount).Select(index => $"item{index:D4}")]));

		host.Open();

		// The provider answers on a background thread and the list realizes its containers in a layout pass, so the test waits for both.
		DispatcherTestHelpers.PumpUntil(() =>
			host.Presenter.List.Items.Count == rowCount && TestQuickPickInput.RealizedRowCount(host.Presenter.List) > 0
		);

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.HasCount(rowCount, host.Presenter.List.Items);

		int realized = TestQuickPickInput.RealizedRowCount(host.Presenter.List);

		Assert.IsGreaterThan(0, realized);
		Assert.IsLessThan(rowCount / 10, realized);
	}

	[TestMethod]
	public void Open_TheNumberOfRealizedContainers_DoesNotFollowTheNumberOfRows()
	{
		int few = RealizedAfterOpeningWith(rowCount: 150);
		int many = RealizedAfterOpeningWith(rowCount: 900);

		Assert.IsGreaterThan(0, few);
		Assert.AreEqual(few, many, "The list templates the rows that fit and no more, whatever the number of rows.");
	}

	[TestMethod]
	public void Open_TheDefaultRows_RealizeNoMoreContainersThanTheVisibleRowCount()
	{
		using var host = new QuickPickPresenterTestHost(ProviderOf([.. Enumerable.Range(0, 60).Select(index => $"item{index:D2}")]));

		host.Open();

		DispatcherTestHelpers.PumpUntil(() => host.Presenter.List.Items.Count == 60);
		TestQuickPickInput.UpdateLayout(host.Presenter.List);

		Assert.IsLessThanOrEqualTo(host.Presenter.Box.MaxVisibleRows, TestQuickPickInput.RealizedRowCount(host.Presenter.List));
	}

	[TestMethod]
	public void Open_AKeystrokeAndTheRowsItBrings_ApplyTheTemplateOfTheBoxOnlyOnce()
	{
		using var host = new QuickPickPresenterTestHost(ProviderOf("alpha", "beta", "alps"));

		host.Open();

		object?[] parts = [host.Presenter.Input, host.Presenter.List, host.Presenter.BusyBar, host.Presenter.Placeholder];

		host.Type("al");
		host.Type("alp");

		Assert.AreSequenceEqual(parts, [host.Presenter.Input, host.Presenter.List, host.Presenter.BusyBar, host.Presenter.Placeholder]);
	}

	[TestMethod]
	public void Open_WithoutRows_HidesTheList()
	{
		using var host = new QuickPickPresenterTestHost(ProviderOf());

		host.Open();

		Assert.IsFalse(TestQuickPickInput.IsShown(host.Presenter.List));
	}

	[TestMethod]
	public void Open_AfterADismiss_ShowsThePopupAgain()
	{
		using var host = new QuickPickPresenterTestHost(ProviderOf("alpha"));

		host.Open();
		host.Controller.Dismiss();
		host.Open();

		Assert.IsTrue(host.Presenter.IsOpen);
	}

	[TestMethod]
	public void Dismiss_ClosesThePopupAndReturnsTheFocusToTheControlThatHadIt()
	{
		using var host = new QuickPickPresenterTestHost(ProviderOf("alpha"));

		host.Other.Focus();
		DispatcherTestHelpers.PumpUntilIdle();

		host.Open();
		host.Controller.Dismiss();
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsFalse(host.Presenter.IsOpen);
		Assert.IsFalse(host.Presenter.Popup.IsOpen);
		Assert.IsTrue(TestQuickPickInput.IsFocused(host.Other));
	}

	[TestMethod]
	public void Dismiss_ClearsTheInputForTheNextSession()
	{
		using var host = new QuickPickPresenterTestHost(ProviderOf("alpha", "beta"));

		host.Open();
		host.Type("be");
		host.Controller.Dismiss();
		host.Open();

		Assert.AreEqual(string.Empty, host.Presenter.Input.Text);
		Assert.HasCount(2, host.Presenter.List.Items);
	}

	[TestMethod]
	public void Rows_DrawTheMatchedCharactersOfTheLabelBold()
	{
		var provider = new ScriptedQuickPickProvider();

		provider.Items.Add(new QuickPickItem("fd", "Format Document"));
		provider.Items.Add(new QuickPickItem("cf", "Close File"));

		using var host = new QuickPickPresenterTestHost(provider);

		host.Open();
		host.Type("fmtdoc");

		Assert.HasCount(1, host.Presenter.List.Items);
		Assert.AreSequenceEqual(["F", "m", "t", "Doc"], TestQuickPickInput.BoldTextsOf(TestQuickPickInput.ContainerOf(host.Presenter.List, 0)));
	}

	[TestMethod]
	public void Rows_WithoutAQuery_DrawNoBoldText()
	{
		using var host = new QuickPickPresenterTestHost(ProviderOf("alpha"));

		host.Open();

		Assert.IsEmpty(TestQuickPickInput.BoldTextsOf(TestQuickPickInput.ContainerOf(host.Presenter.List, 0)));
	}

	[TestMethod]
	public void Rows_DrawTheDescriptionTheDetailAndTheTrailingText()
	{
		var provider = new ScriptedQuickPickProvider();

		provider.Items.Add(
			new QuickPickItem("save", "Save File")
			{
				Description = "File",
				Detail = "Writes the document",
				TrailingText = "Ctrl+S",
			}
		);

		using var host = new QuickPickPresenterTestHost(provider);

		host.Open();

		IReadOnlyList<string> texts = TestQuickPickInput.TextsOf(TestQuickPickInput.ContainerOf(host.Presenter.List, 0));

		Assert.Contains("Save File", texts);
		Assert.Contains("File", texts);
		Assert.Contains("Writes the document", texts);
		Assert.Contains("Ctrl+S", texts);
	}

	[TestMethod]
	public void Rows_DrawTheLabelOfADeprecatedItemStruckThrough_AndNoOtherText()
	{
		var provider = new ScriptedQuickPickProvider();

		provider.Items.Add(new QuickPickItem("old", "SpawnOld") { Description = "in Program", IsDeprecated = true });
		provider.Items.Add(new QuickPickItem("new", "SpawnEnemy") { Description = "in Program" });

		using var host = new QuickPickPresenterTestHost(provider);

		host.Open();

		Assert.AreSequenceEqual(["SpawnOld"], TestQuickPickInput.StruckThroughTextsOf(TestQuickPickInput.ContainerOf(host.Presenter.List, 0)));
		Assert.IsEmpty(TestQuickPickInput.StruckThroughTextsOf(TestQuickPickInput.ContainerOf(host.Presenter.List, 1)));
	}

	[TestMethod]
	public void Rows_DrawTheSeparatorOfAGroupWithItsCount()
	{
		var group = new QuickPickGroup("function", "Functions") { ShowCount = true };
		var provider = new ScriptedQuickPickProvider();

		provider.Items.Add(ScriptedQuickPickProvider.Item("f1", group));
		provider.Items.Add(ScriptedQuickPickProvider.Item("f2", group));

		using var host = new QuickPickPresenterTestHost(provider);

		host.Open();

		Assert.HasCount(3, host.Presenter.List.Items);
		Assert.AreSequenceEqual(["Functions (2)"], TestQuickPickInput.TextsOf(TestQuickPickInput.ContainerOf(host.Presenter.List, 0)));
		Assert.AreEqual(1, host.Presenter.List.SelectedIndex);
	}

	[TestMethod]
	public void Rows_DrawTheImageTheIconHookReturns()
	{
		QuickPickPresenterTestHost? host = null;

		var image = TestQuickPickInput.CreateImage();

		var requestedKeys = new List<string>();
		var provider = new ScriptedQuickPickProvider();

		provider.Items.Add(new QuickPickItem("a", "With icon") { IconKey = "file" });
		provider.Items.Add(new QuickPickItem("b", "Without icon"));

		try
		{
			host = new QuickPickPresenterTestHost(
				provider,

				hooks: new QuickPickPresenterHooks
				{
					ResolveIcon = key =>
					{
						requestedKeys.Add(key);
						return image;
					},
				}
			);

			host.Open();

			Assert.AreSequenceEqual(["file"], requestedKeys);
			Assert.AreSame(image, Assert.ContainsSingle(TestQuickPickInput.ImagesOf(TestQuickPickInput.ContainerOf(host.Presenter.List, 0))));
			Assert.IsEmpty(TestQuickPickInput.ImagesOf(TestQuickPickInput.ContainerOf(host.Presenter.List, 1)));
		}
		finally
		{
			host?.Dispose();
		}
	}

	[TestMethod]
	public void Rows_DrawNoImageWhenTheIconHookReturnsNull()
	{
		var provider = new ScriptedQuickPickProvider();
		provider.Items.Add(new QuickPickItem("a", "With icon") { IconKey = "file" });
		using var host = new QuickPickPresenterTestHost(provider, hooks: new QuickPickPresenterHooks { ResolveIcon = _ => null });

		host.Open();

		Assert.IsEmpty(TestQuickPickInput.ImagesOf(TestQuickPickInput.ContainerOf(host.Presenter.List, 0)));
	}

	[TestMethod]
	public void Rows_DrawNoImageAndReportTheFaultWhenTheIconHookThrows()
	{
		var provider = new ScriptedQuickPickProvider();
		var faults = new List<Exception>();
		var fault = new InvalidOperationException("The icon cannot be loaded.");

		provider.Items.Add(new QuickPickItem("a", "With icon") { IconKey = "file" });
		provider.Items.Add(new QuickPickItem("b", "Other icon") { IconKey = "folder" });

		using var host = new QuickPickPresenterTestHost(
			provider,
			hooks: new QuickPickPresenterHooks { ResolveIcon = _ => throw fault, ReportFault = faults.Add }
		);

		host.Open();

		Assert.IsTrue(host.Controller.State.IsOpen);
		Assert.IsEmpty(TestQuickPickInput.ImagesOf(TestQuickPickInput.ContainerOf(host.Presenter.List, 0)));
		Assert.IsEmpty(TestQuickPickInput.ImagesOf(TestQuickPickInput.ContainerOf(host.Presenter.List, 1)));

		// The list may build a row more than once, so the count of reports depends on virtualization.
		Assert.IsNotEmpty(faults);
		Assert.IsTrue(faults.All(reported => ReferenceEquals(reported, fault)));
	}

	[TestMethod]
	public void Rows_DrawNoImageWhenTheFaultHookThrowsToo()
	{
		var provider = new ScriptedQuickPickProvider();

		provider.Items.Add(new QuickPickItem("a", "With icon") { IconKey = "file" });

		using var host = new QuickPickPresenterTestHost(
			provider,

			hooks: new QuickPickPresenterHooks
			{
				ResolveIcon = _ => throw new InvalidOperationException("The icon cannot be loaded."),
				ReportFault = _ => throw new InvalidOperationException("The report failed."),
			}
		);

		host.Open();

		Assert.IsTrue(host.Controller.State.IsOpen);
		Assert.IsEmpty(TestQuickPickInput.ImagesOf(TestQuickPickInput.ContainerOf(host.Presenter.List, 0)));
	}

	[TestMethod]
	public void Rows_DrawNoImageWhenTheIconHookThrowsAndNoFaultHookIsSet()
	{
		var provider = new ScriptedQuickPickProvider();

		provider.Items.Add(new QuickPickItem("a", "With icon") { IconKey = "file" });

		using var host = new QuickPickPresenterTestHost(
			provider,
			hooks: new QuickPickPresenterHooks { ResolveIcon = _ => throw new InvalidOperationException("The icon cannot be loaded.") }
		);

		host.Open();

		Assert.IsEmpty(TestQuickPickInput.ImagesOf(TestQuickPickInput.ContainerOf(host.Presenter.List, 0)));
	}

	[TestMethod]
	public void Rows_UseTheItemTemplateOfTheBox()
	{
		using var host = new QuickPickPresenterTestHost(
			ProviderOf("alpha", "beta"),
			box => box.ItemTemplate = TestQuickPickInput.CreateMarkerTemplate()
		);

		host.Open();

		Assert.IsTrue(TestQuickPickInput.IsMarkerRow(TestQuickPickInput.ContainerOf(host.Presenter.List, 0)));
		Assert.IsTrue(TestQuickPickInput.IsMarkerRow(TestQuickPickInput.ContainerOf(host.Presenter.List, 1)));
	}

	[TestMethod]
	public void ItemTemplate_AssignedWhileOpen_SwitchesBetweenTheTemplateAndTheDefaultRows()
	{
		using var host = new QuickPickPresenterTestHost(ProviderOf("alpha"));

		host.Open();

		Assert.IsFalse(TestQuickPickInput.IsMarkerRow(TestQuickPickInput.ContainerOf(host.Presenter.List, 0)));

		host.Presenter.Box.ItemTemplate = TestQuickPickInput.CreateMarkerTemplate();
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsTrue(TestQuickPickInput.IsMarkerRow(TestQuickPickInput.ContainerOf(host.Presenter.List, 0)));

		host.Presenter.Box.ClearValue(QuickPickBox.ItemTemplateProperty);
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsFalse(TestQuickPickInput.IsMarkerRow(TestQuickPickInput.ContainerOf(host.Presenter.List, 0)));
		Assert.Contains("alpha", TestQuickPickInput.TextsOf(TestQuickPickInput.ContainerOf(host.Presenter.List, 0)));
	}

	[TestMethod]
	public void MinRowHeight_AssignedWhileOpen_ChangesTheLeastHeightOfTheRealizedRows()
	{
		using var host = new QuickPickPresenterTestHost(ProviderOf("alpha", "beta"), box => box.MinRowHeight = 24.0);

		host.Open();

		Assert.AreEqual(24.0, TestQuickPickInput.RowMinHeightOf(TestQuickPickInput.ContainerOf(host.Presenter.List, 0)));

		host.Presenter.Box.MinRowHeight = 40.0;
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual(40.0, TestQuickPickInput.RowMinHeightOf(TestQuickPickInput.ContainerOf(host.Presenter.List, 0)));
		Assert.AreEqual(40.0, TestQuickPickInput.RowMinHeightOf(TestQuickPickInput.ContainerOf(host.Presenter.List, 1)));
	}

	[TestMethod]
	public void Rows_AreNamedByTheirLabelDescriptionAndTrailingTextForAScreenReader()
	{
		var provider = new ScriptedQuickPickProvider();

		provider.Items.Add(new QuickPickItem("a", "Format Document") { Description = "Edit", TrailingText = "Ctrl+K" });
		provider.Items.Add(new QuickPickItem("b", "Close"));

		using var host = new QuickPickPresenterTestHost(provider);

		host.Open();

		Assert.AreEqual("Format Document, Edit, Ctrl+K", TestQuickPickInput.AutomationNameOf(TestQuickPickInput.ContainerOf(host.Presenter.List, 0)));
		Assert.AreEqual("Close", TestQuickPickInput.AutomationNameOf(TestQuickPickInput.ContainerOf(host.Presenter.List, 1)));
	}

	[TestMethod]
	public void Input_IsNamedByThePlaceholderOfTheMode()
	{
		using var host = new QuickPickPresenterTestHost(ProviderOf("alpha"));

		host.Open();

		Assert.AreEqual(host.Provider.Placeholder, TestQuickPickInput.AutomationNameOf(host.Presenter.Input));
	}

	[TestMethod]
	public void Rows_WithoutAnItemTemplate_DrawTheDefaultRows()
	{
		using var host = new QuickPickPresenterTestHost(ProviderOf("alpha"));

		host.Open();

		Assert.IsFalse(TestQuickPickInput.IsMarkerRow(TestQuickPickInput.ContainerOf(host.Presenter.List, 0)));
		Assert.Contains("alpha", TestQuickPickInput.TextsOf(TestQuickPickInput.ContainerOf(host.Presenter.List, 0)));
	}

	[TestMethod]
	public void Typing_FiltersTheRowsAndActivatesTheFirstOne()
	{
		using var host = new QuickPickPresenterTestHost(ProviderOf("alpha", "beta", "alps"));

		host.Open();
		host.Type("alp");

		Assert.AreSequenceEqual(["alps", "alpha"], host.RowTexts);
		Assert.AreEqual(0, host.Presenter.List.SelectedIndex);
	}

	[TestMethod]
	public void Typing_AQueryThatLeavesNoItem_ShowsTheEmptyRowThatNeverActivatesOrAccepts()
	{
		ScriptedQuickPickProvider provider = ProviderOf("alpha", "beta");
		using var host = new QuickPickPresenterTestHost(provider);

		host.Open();
		host.Type("zzz");

		Assert.IsTrue(TestQuickPickInput.IsShown(host.Presenter.List));
		Assert.HasCount(1, host.Presenter.List.Items);
		Assert.Contains("No matching results", TestQuickPickInput.TextsOf(TestQuickPickInput.ContainerOf(host.Presenter.List, 0)));
		Assert.AreEqual("No matching results", TestQuickPickInput.AutomationNameOf(TestQuickPickInput.ContainerOf(host.Presenter.List, 0)));
		Assert.AreEqual(-1, host.Presenter.List.SelectedIndex);

		TestQuickPickInput.PressKey(host.Presenter.Input, Key.Enter);
		DispatcherTestHelpers.PumpUntilIdle();
		TestQuickPickInput.ClickRow(host.Presenter.List, 0);
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsTrue(host.Presenter.IsOpen);
		Assert.DoesNotContain(entry => entry.StartsWith("accept:", StringComparison.Ordinal), provider.Log);
	}

	[TestMethod]
	public void Keys_DownAndUp_MoveTheActiveRowAndWrap()
	{
		using var host = new QuickPickPresenterTestHost(ProviderOf("a", "b", "c"));

		host.Open();

		Assert.IsTrue(TestQuickPickInput.PressKey(host.Presenter.Input, Key.Down));
		Assert.AreEqual(1, host.Presenter.List.SelectedIndex);

		Assert.IsTrue(TestQuickPickInput.PressKey(host.Presenter.Input, Key.Up));
		Assert.AreEqual(0, host.Presenter.List.SelectedIndex);

		Assert.IsTrue(TestQuickPickInput.PressKey(host.Presenter.Input, Key.Up));
		Assert.AreEqual(2, host.Presenter.List.SelectedIndex);
	}

	[TestMethod]
	public void Keys_PageDownAndPageUp_MoveByTheVisibleRowCountWithoutWrapping()
	{
		string[] keys = [.. Enumerable.Range(0, 30).Select(index => $"item{index:00}")];

		using var host = new QuickPickPresenterTestHost(ProviderOf(keys), box => box.MaxVisibleRows = 4);

		host.Open();

		Assert.IsTrue(TestQuickPickInput.PressKey(host.Presenter.Input, Key.PageDown));
		Assert.AreEqual(4, host.Presenter.List.SelectedIndex);

		TestQuickPickInput.PressKey(host.Presenter.Input, Key.PageDown);
		Assert.AreEqual(8, host.Presenter.List.SelectedIndex);

		for (int press = 0; press < 20; press++)
			TestQuickPickInput.PressKey(host.Presenter.Input, Key.PageDown);

		Assert.AreEqual(29, host.Presenter.List.SelectedIndex);

		for (int press = 0; press < 20; press++)
			TestQuickPickInput.PressKey(host.Presenter.Input, Key.PageUp);

		Assert.AreEqual(0, host.Presenter.List.SelectedIndex);
	}

	[TestMethod]
	public void Keys_Enter_AcceptsTheActiveItemOnceAndClosesThePopup()
	{
		ScriptedQuickPickProvider provider = ProviderOf("alpha", "beta");
		using var host = new QuickPickPresenterTestHost(provider);

		host.Open();
		TestQuickPickInput.PressKey(host.Presenter.Input, Key.Down);

		Assert.IsTrue(TestQuickPickInput.PressKey(host.Presenter.Input, Key.Enter));
		DispatcherTestHelpers.PumpUntilIdle();

		// The session is over, so a second accept finds nothing to accept.
		Assert.IsFalse(host.Controller.AcceptAsync().Result);

		Assert.AreSequenceEqual(["preview:alpha", "preview:beta", "accept:beta"], provider.Log);
		Assert.IsFalse(host.Presenter.IsOpen);
		Assert.IsFalse(host.Presenter.Popup.IsOpen);
	}

	[TestMethod]
	public void Keys_ControlEnter_AcceptsTheActiveItemWithTheSideFlag()
	{
		ScriptedQuickPickProvider provider = ProviderOf("alpha", "beta");
		using var host = new QuickPickPresenterTestHost(provider);

		host.Open();

		Assert.IsTrue(TestQuickPickInput.PressKey(host.Presenter.Input, Key.Enter, isControlHeld: true));
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.HasCount(1, provider.AcceptRequests);
		Assert.AreEqual("alpha", provider.AcceptRequests[0].Item.Key);
		Assert.IsTrue(provider.AcceptRequests[0].OpenToSide);
	}

	[TestMethod]
	public void Keys_PlainEnter_AcceptsWithoutTheSideFlag()
	{
		ScriptedQuickPickProvider provider = ProviderOf("alpha");
		using var host = new QuickPickPresenterTestHost(provider);

		host.Open();
		TestQuickPickInput.PressKey(host.Presenter.Input, Key.Enter);
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsFalse(provider.AcceptRequests[0].OpenToSide);
	}

	[TestMethod]
	public void Keys_Escape_EndsTheSessionAndRestoresThePreview()
	{
		ScriptedQuickPickProvider provider = ProviderOf("alpha", "beta");
		using var host = new QuickPickPresenterTestHost(provider);

		host.Open();
		TestQuickPickInput.PressKey(host.Presenter.Input, Key.Down);

		Assert.IsTrue(TestQuickPickInput.PressKey(host.Presenter.Input, Key.Escape));

		Assert.AreSequenceEqual(["preview:alpha", "preview:beta", "cancel"], provider.Log);
		Assert.IsFalse(host.Controller.State.IsOpen);
		Assert.IsFalse(host.Presenter.IsOpen);
	}

	[TestMethod]
	public void Keys_OtherKeys_AreLeftToTheInput()
	{
		using var host = new QuickPickPresenterTestHost(ProviderOf("alpha"));

		host.Open();

		Assert.IsFalse(TestQuickPickInput.PressKey(host.Presenter.Input, Key.A));
		Assert.IsFalse(TestQuickPickInput.PressKey(host.Presenter.Input, Key.Left));
	}

	[TestMethod]
	public void Click_OnARow_ActivatesAndAcceptsItsItem()
	{
		ScriptedQuickPickProvider provider = ProviderOf("alpha", "beta", "gamma");
		using var host = new QuickPickPresenterTestHost(provider);

		host.Open();
		TestQuickPickInput.ClickRow(host.Presenter.List, 2);
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.Contains("accept:gamma", provider.Log);
		Assert.IsFalse(host.Presenter.IsOpen);
	}

	[TestMethod]
	public void Click_OnARow_AcceptsWithoutTheSideFlag()
	{
		ScriptedQuickPickProvider provider = ProviderOf("alpha", "beta");
		using var host = new QuickPickPresenterTestHost(provider);

		host.Open();
		TestQuickPickInput.ClickRow(host.Presenter.List, 1);
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsFalse(provider.AcceptRequests[0].OpenToSide);
	}

#if AVALONIA
	// WPF reads the keyboard state of the system for a click, which a test cannot hold down.
	[TestMethod]
	public void Click_OnARowWithControlHeld_AcceptsWithTheSideFlag()
	{
		ScriptedQuickPickProvider provider = ProviderOf("alpha", "beta");
		using var host = new QuickPickPresenterTestHost(provider);

		host.Open();
		TestQuickPickInput.ClickRow(host.Presenter.List, 1, KeyModifiers.Control);
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual("beta", provider.AcceptRequests[0].Item.Key);
		Assert.IsTrue(provider.AcceptRequests[0].OpenToSide);
	}
#endif // AVALONIA

	[TestMethod]
	public void Click_OnTheSeparatorOfAGroup_DoesNothing()
	{
		var group = new QuickPickGroup("g", "Group");
		var provider = new ScriptedQuickPickProvider();

		provider.Items.Add(ScriptedQuickPickProvider.Item("a", group));
		using var host = new QuickPickPresenterTestHost(provider);

		host.Open();
		TestQuickPickInput.ClickRow(host.Presenter.List, 0);
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsTrue(host.Presenter.IsOpen);
		Assert.DoesNotContain(entry => entry.StartsWith("accept:", StringComparison.Ordinal), provider.Log);
	}

	[TestMethod]
	public void Click_OnADisabledItem_DoesNothing()
	{
		var provider = new ScriptedQuickPickProvider();

		provider.Items.Add(ScriptedQuickPickProvider.Item("on"));
		provider.Items.Add(ScriptedQuickPickProvider.Item("off", isEnabled: false));

		using var host = new QuickPickPresenterTestHost(provider);

		host.Open();
		TestQuickPickInput.ClickRow(host.Presenter.List, 1);
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsTrue(host.Presenter.IsOpen);
		Assert.AreEqual(0, host.Presenter.List.SelectedIndex);
	}

	[TestMethod]
	public void FocusMovingToAnotherControl_EndsTheSessionWithoutAnAccept()
	{
		ScriptedQuickPickProvider provider = ProviderOf("alpha");
		using var host = new QuickPickPresenterTestHost(provider);

		host.Open();
		host.Other.Focus();
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsFalse(host.Controller.State.IsOpen);
		Assert.IsFalse(host.Presenter.IsOpen);
		Assert.AreSequenceEqual(["preview:alpha", "cancel"], provider.Log);
	}

	[TestMethod]
	public void DeactivationOfTheHostWindow_EndsTheSession()
	{
		ScriptedQuickPickProvider provider = ProviderOf("alpha");
		using var host = new QuickPickPresenterTestHost(provider);

		host.Open();
		TestWindowActivation.Deactivate(host.Window);
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsFalse(host.Controller.State.IsOpen);
		Assert.IsFalse(host.Presenter.IsOpen);
	}

	[TestMethod]
	public void ThePopupClosingByItself_EndsTheSession()
	{
		ScriptedQuickPickProvider provider = ProviderOf("alpha");
		using var host = new QuickPickPresenterTestHost(provider);

		host.Open();
		host.Presenter.Popup.IsOpen = false;
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsFalse(host.Controller.State.IsOpen);
		Assert.IsFalse(host.Presenter.IsOpen);
		Assert.AreSequenceEqual(["preview:alpha", "cancel"], provider.Log);
	}

	[TestMethod]
	public void Busy_ASlowQuery_ShowsTheBusyBarUntilTheAnswerArrives()
	{
		ScriptedQuickPickProvider provider = ProviderOf("alpha");
		var gate = new TaskCompletionSource<IReadOnlyList<QuickPickItem>>();
		provider.Answer = (_, _) => gate.Task;
		using var host = new QuickPickPresenterTestHost(provider);

		host.Open();

		// The controller tests pin the moment of the busy state on a virtual clock; here the bar follows it.
		DispatcherTestHelpers.PumpUntil(() => TestQuickPickInput.IsShown(host.Presenter.BusyBar));

		gate.SetResult([ScriptedQuickPickProvider.Item("alpha")]);
		DispatcherTestHelpers.PumpUntil(() => !TestQuickPickInput.IsShown(host.Presenter.BusyBar));

		Assert.HasCount(1, host.Presenter.List.Items);
	}

	[TestMethod]
	public void ModeFromTheListOfModes_SetsTheTextOfTheInput()
	{
		var provider = new ScriptedQuickPickProvider(">");
		provider.Items.Add(ScriptedQuickPickProvider.Item("save"));
		using var host = new QuickPickPresenterTestHost(provider);

		host.Open("?");
		TestQuickPickInput.PressKey(host.Presenter.Input, Key.Enter);
		DispatcherTestHelpers.PumpUntil(() => provider.Requests.Count > 0);

		Assert.AreEqual(">", host.Presenter.Input.Text);
		Assert.IsTrue(host.Presenter.IsOpen);
		Assert.HasCount(1, host.Presenter.List.Items);
	}

	[TestMethod]
	public void TheTheme_ColorsTheFrameTheInputAndTheActiveRow()
	{
		using var host = new QuickPickPresenterTestHost(ProviderOf("alpha"));

		host.Open();

		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), TestQuickPickInput.ColorOf(host.Presenter.Box.Background));
		Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), TestQuickPickInput.ColorOf(host.Presenter.Input.Foreground));
		Assert.AreEqual(Color.FromRgb(0xA0, 0xA0, 0xA0), TestQuickPickInput.ColorOf(host.Presenter.Box.BorderBrush));

		Assert.AreEqual(
			Color.FromRgb(0x00, 0x78, 0xD4),
			TestQuickPickInput.ActiveBackgroundOf(TestQuickPickInput.ContainerOf(host.Presenter.List, 0))
		);
	}

	[TestMethod]
	public void AKeyChangedWhileOpen_RestylesTheOpenPopupWithoutRebuildingIt()
	{
		using var host = new QuickPickPresenterTestHost(ProviderOf("alpha"));

		host.Open();

		object input = host.Presenter.Input;
		object container = TestQuickPickInput.ContainerOf(host.Presenter.List, 0);

		host.Presenter.Box.Resources[QuickPickResourceKeys.QuickPickBoxBackground] = Brushes.Black;
		host.Presenter.Box.Resources[QuickPickResourceKeys.QuickPickBoxRowBackgroundSelected] = Brushes.Red;

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual(Colors.Black, TestQuickPickInput.ColorOf(host.Presenter.Box.Background));
		Assert.AreEqual(Colors.Red, TestQuickPickInput.ActiveBackgroundOf(TestQuickPickInput.ContainerOf(host.Presenter.List, 0)));
		Assert.AreSame(input, host.Presenter.Input, "A restyle keeps the realized parts.");
		Assert.AreSame(container, TestQuickPickInput.ContainerOf(host.Presenter.List, 0), "A restyle keeps the realized rows.");
		Assert.AreEqual(0, host.Presenter.List.SelectedIndex);
	}

	[TestMethod]
	public void MaxVisibleRows_BoundsTheHeightOfTheList()
	{
		using var host = new QuickPickPresenterTestHost(
			ProviderOf("a", "b", "c", "d", "e"),

			box =>
			{
				box.MaxVisibleRows = 3;
				box.MinRowHeight = 20.0;
			}
		);

		host.Open();

		Assert.AreEqual(60.0, host.Presenter.List.MaxHeight);
	}

	[TestMethod]
	public void Placement_ThePopupHangsFromTheTopOfTheHostAtTheOffsetOfTheBox()
	{
		using var host = new QuickPickPresenterTestHost(
			ProviderOf("alpha"),

			box =>
			{
				box.TopOffset = 20.0;
				box.Width = 400.0;
			}
		);

		host.Open();

		(double top, double left, double right) = TestQuickPickInput.MeasureGaps(host.Presenter.Box, host.Host);

		Assert.AreEqual(20.0, top, 1.0);
		Assert.IsGreaterThan(0.0, left);
		Assert.AreEqual(left, right, 1.0);
	}

	[TestMethod]
	public void Placement_AHostNarrowerThanTheBox_GetsABoxThatFits()
	{
		using var host = new QuickPickPresenterTestHost(ProviderOf("alpha"), box => box.Width = 5000.0);

		host.Open();

		Assert.IsLessThan(TestQuickPickInput.WidthOf(host.Host), TestQuickPickInput.WidthOf(host.Presenter.Box));
		Assert.AreEqual(5000.0, host.Presenter.Box.Width, "The width that the host set stays a wish.");
	}

	private static int RealizedAfterOpeningWith(int rowCount)
	{
		using var host = new QuickPickPresenterTestHost(ProviderOf([.. Enumerable.Range(0, rowCount).Select(index => $"item{index:D4}")]));

		host.Open();

		DispatcherTestHelpers.PumpUntil(() => host.Presenter.List.Items.Count == rowCount);
		TestQuickPickInput.UpdateLayout(host.Presenter.List);

		return TestQuickPickInput.RealizedRowCount(host.Presenter.List);
	}

	[TestMethod]
	public void Dispose_ClosesThePopupAndStopsFollowingTheController()
	{
		using var host = new QuickPickPresenterTestHost(ProviderOf("alpha"));

		host.Open();
		host.Presenter.Dispose();

		Assert.IsFalse(host.Presenter.IsOpen);
		Assert.IsFalse(host.Presenter.Popup.IsOpen);

		// The session of the controller goes on, and the disposed presenter shows nothing of it.
		Assert.IsTrue(host.Controller.State.IsOpen);

		host.Controller.Open();

		Assert.IsFalse(host.Presenter.Popup.IsOpen);
	}

	[TestMethod]
	public void Constructor_ForAControllerThatIsAlreadyOpen_ShowsThePopup()
	{
		using var host = new QuickPickPresenterTestHost(ProviderOf("alpha"));

		host.Presenter.Dispose();
		host.Controller.Open();

		using var late = new QuickPickPresenter(host.Host, host.Controller);

		Assert.IsTrue(late.IsOpen);
		Assert.IsTrue(late.Popup.IsOpen);
	}
}
