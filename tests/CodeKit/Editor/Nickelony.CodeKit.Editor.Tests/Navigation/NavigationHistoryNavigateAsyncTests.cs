using Nickelony.Toolkit.LocalPaths;
using static Nickelony.CodeKit.Editor.Tests.NavigationHistoryTestHost;

namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>
/// Covers <see cref="NavigationHistory.NavigateAsync"/>, which runs the begin, show and complete loop of a host.
/// </summary>
[TestClass]
public sealed class NavigationHistoryNavigateAsyncTests
{
	[TestMethod]
	public async Task NavigateAsync_ATargetThatIsShown_CompletesTheStep()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 5);
		host.MoveTo(a, 120);

		var shown = new List<NavigationLocation>();

		bool navigated = await host.History.NavigateAsync(
			host.History.BeginBack,
			captureHere: () => At(a, 120),
			tryShowAsync: (place, _) =>
			{
				shown.Add(place);
				return Task.FromResult(true);
			}
		);

		Assert.IsTrue(navigated);
		Assert.AreSequenceEqual([At(a, 5)], shown);
		Assert.IsFalse(host.History.CanGoBack);
		Assert.IsTrue(host.History.CanGoForward);
	}

	[TestMethod]
	public async Task NavigateAsync_NoPlaceToGoTo_ReturnsFalseAndShowsNothing()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		bool shown = false;

		bool navigated = await host.History.NavigateAsync(
			host.History.BeginBack,
			captureHere: () => At(a, 1),
			tryShowAsync: (_, _) =>
			{
				shown = true;
				return Task.FromResult(true);
			}
		);

		Assert.IsFalse(navigated);
		Assert.IsFalse(shown);
	}

	[TestMethod]
	public async Task NavigateAsync_ATargetThatCannotBeShown_ForgetsItsDocumentAndReachesTheNextPlace()
	{
		var host = new NavigationHistoryTestHost();

		DocumentUri a = host.Open("a.lua");
		DocumentUri gone = host.Open("gone.lua");
		DocumentUri c = host.Open("c.lua");

		host.MoveTo(a, 10);
		host.MoveTo(gone, 20);
		host.MoveTo(c, 30);

		var attempts = new List<NavigationLocation>();

		bool navigated = await host.History.NavigateAsync(
			host.History.BeginBack,
			captureHere: () => At(c, 30),
			tryShowAsync: (place, _) =>
			{
				attempts.Add(place);
				return Task.FromResult(place.DocumentUri != gone);
			}
		);

		Assert.IsTrue(navigated);
		Assert.AreSequenceEqual([At(gone, 20), At(a, 10)], attempts);

		// Nothing of the document that could not be shown is left, so the next Back finds no place of it.
		Assert.IsNull(host.GoBack(At(a, 10)));
	}

	[TestMethod]
	public async Task NavigateAsync_EveryTargetCannotBeShown_ReturnsFalseWhenNoPlaceIsLeft()
	{
		var host = new NavigationHistoryTestHost();

		DocumentUri a = host.Open("a.lua");
		DocumentUri b = host.Open("b.lua");

		host.MoveTo(a, 10);
		host.MoveTo(b, 20);

		bool navigated = await host.History.NavigateAsync(
			host.History.BeginBack,
			captureHere: () => At(b, 20),
			tryShowAsync: (_, _) => Task.FromResult(false)
		);

		Assert.IsFalse(navigated);
		Assert.IsFalse(host.History.CanGoBack);
		Assert.IsNotNull(host.History.BeginJump(At(b, 20)), "No step is left pending.");
	}

	[TestMethod]
	public async Task NavigateAsync_ACanceledToken_ThrowsAndLeavesTheHistoryAsItWas()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 5);
		host.MoveTo(a, 120);

		using var source = new CancellationTokenSource();
		await source.CancelAsync();

		await Assert.ThrowsAsync<OperationCanceledException>(() =>
			host.History.NavigateAsync(host.History.BeginBack, () => At(a, 120), (_, _) => Task.FromResult(true), source.Token)
		);

		Assert.IsTrue(host.History.CanGoBack);
	}

	[TestMethod]
	public async Task NavigateAsync_AShowThatGivesUpBecauseOfTheCancel_ForgetsNothing()
	{
		var host = new NavigationHistoryTestHost();

		DocumentUri a = host.Open("a.lua");
		DocumentUri b = host.Open("b.lua");

		host.MoveTo(a, 10);
		host.MoveTo(b, 20);

		using var source = new CancellationTokenSource();

		await Assert.ThrowsAsync<OperationCanceledException>(() =>
			host.History.NavigateAsync(
				host.History.BeginBack,
				captureHere: () => At(b, 20),
				tryShowAsync: async (_, _) =>
				{
					await source.CancelAsync();

					// A host that answers false for a canceled show instead of throwing.
					return false;
				},
				source.Token
			)
		);

		Assert.IsTrue(host.History.CanGoBack, "The document of the place was not found gone.");
		Assert.AreEqual(At(a, 10), host.GoBack(At(b, 20)));
	}

	[TestMethod]
	public async Task NavigateAsync_ATokenCanceledWhileShowing_ThrowsAndAbandonsTheStep()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 5);
		host.MoveTo(a, 120);

		using var source = new CancellationTokenSource();

		await Assert.ThrowsAsync<OperationCanceledException>(() =>
			host.History.NavigateAsync(
				host.History.BeginBack,
				captureHere: () => At(a, 120),
				tryShowAsync: async (_, token) =>
				{
					await source.CancelAsync();
					token.ThrowIfCancellationRequested();

					return true;
				},
				source.Token
			)
		);

		Assert.IsTrue(host.History.CanGoBack);
		Assert.IsNotNull(host.History.BeginBack(At(a, 120)), "The abandoned step leaves no step pending.");
	}

	[TestMethod]
	public async Task NavigateAsync_ABeginThatNeedsASnapshot_GoesToTheLastEdit()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.Edit(a, 100);
		host.MoveTo(a, 5);

		var shown = new List<NavigationLocation>();

		bool navigated = await host.History.NavigateAsync(
			here => host.History.BeginPreviousEdit(here, host.Snapshot(a)),
			captureHere: () => At(a, 5),
			tryShowAsync: (place, _) =>
			{
				shown.Add(place);
				return Task.FromResult(true);
			}
		);

		Assert.IsTrue(navigated);
		Assert.AreEqual(1, shown.Count);
		Assert.AreEqual(100 * LineWidth + 1, shown[0].CaretOffset);
	}

	[TestMethod]
	public async Task NavigateAsync_ANullDelegate_FaultsTheTaskWithArgumentNull()
	{
		var history = new NavigationHistory();

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => history.NavigateAsync(null!, () => default, (_, _) => Task.FromResult(true)));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => history.NavigateAsync(_ => null, null!, (_, _) => Task.FromResult(true)));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => history.NavigateAsync(_ => null, () => default, null!));
	}
}
