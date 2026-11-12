namespace Nickelony.Lsp.Provider;

public sealed partial class LanguageServerFeatureProvider
{
	/// <inheritdoc/>
	/// <remarks>
	/// See the class remarks for the disposal contract. The provider tears down what it owns, and unsubscribes from the owned client,
	/// before it disposes that client. A later caller waits for the teardown the first caller started instead of returning while it continues.
	/// </remarks>
	public void Dispose()
	{
		if (!Composition.Disposal.TryBegin())
		{
			// The first caller owns teardown; wait for it rather than returning a completed disposal while the
			// client is still being torn down.
			Composition.Disposal.Completed.GetAwaiter().GetResult();
			return;
		}

		GC.SuppressFinalize(this);

		try
		{
			DisposeCore();
			_client?.Dispose();
		}
		finally
		{
			Composition.Disposal.Complete();
		}
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Shares one teardown with <see cref="Dispose"/>: whichever overload runs first performs it, and a later caller waits for that teardown
	/// to finish instead of returning while it continues. This overload awaits the owned client's asynchronous teardown instead of blocking
	/// the calling thread on it, so a host with a synchronization context can dispose the provider without deadlocking its thread;
	/// a later synchronous caller still blocks its own thread until the shared teardown completes.
	/// </remarks>
	public async ValueTask DisposeAsync()
	{
		if (!Composition.Disposal.TryBegin())
		{
			await Composition.Disposal.Completed.ConfigureAwait(false);
			return;
		}

		GC.SuppressFinalize(this);

		try
		{
			DisposeCore();

			if (_client is not null)
				await _client.DisposeAsync().ConfigureAwait(false);
		}
		finally
		{
			Composition.Disposal.Complete();
		}
	}

	/// <summary>Performs the provider-owned teardown steps shared by <see cref="Dispose"/> and <see cref="DisposeAsync"/>.</summary>
	/// <remarks>
	/// Each step runs under its own guard: a step that throws is logged, and the steps after it still run, so the client is disposed
	/// after the provider has stopped listening to it. The disposal signal contains the failures of its cancellation callbacks itself.
	/// </remarks>
	private void DisposeCore()
	{
		// First, so that no step below can leave a held refresh and its timer behind.
		RunDisposeStep("held refreshes", Composition.Refreshes.Dispose);

		Composition.Disposal.Signal();

		RunDisposeStep("provider events", Composition.Events.Close);
		RunDisposeStep("provider state", () => Composition.Lifecycle.SetProviderState(LanguageServerFeatureProviderState.Disposed));

		if (_client is { } client)
		{
			RunDisposeStep("diagnostics subscription", () => client.DiagnosticsPublished -= Composition.DiagnosticsSource.HandlePublished);

			RunDisposeStep(
				"semantic tokens refresh subscription",
				() => client.SemanticTokensRefreshRequested -= Composition.SemanticTokensSource.HandleRefreshRequested
			);

			RunDisposeStep(
				"diagnostics refresh subscription",
				() => client.DiagnosticRefreshRequested -= Composition.DiagnosticsSource.HandleRefreshRequested
			);

			RunDisposeStep("server refresh subscription", () => client.ServerRefreshRequested -= HandleServerRefreshRequested);

			RunDisposeStep("connection subscription", () => client.ConnectionUnavailable -= HandleConnectionUnavailable);

			RunDisposeStep(
				"capability subscription",
				() => client.NegotiatedCapabilitiesChanged -= Composition.DiagnosticsSource.HandleCapabilitiesChanged
			);
		}

		// A search that waits on the load of the server ends with the provider.
		RunDisposeStep("work-done tracker", WorkDone.Reset);
		RunDisposeStep("workspace changes", Composition.WorkspaceChanges.Dispose);
		RunDisposeStep("latest updates", Composition.Scheduler.CancelAllLatestUpdates);
		RunDisposeStep("semantic tokens requests", Composition.SemanticTokensSource.CancelAll);
		RunDisposeStep("diagnostics requests", Composition.DiagnosticsSource.CancelAll);
	}

	private void RunDisposeStep(string step, Action action)
	{
		CallbackContainment.TryRun(
			action,

			exception =>
				Logger.LogWarning(
					exception,
					"{DisplayName} disposal failed in the step '{Step}'; continuing with the remaining steps.",
					ProviderDisplayName,
					step
				)
		);
	}
}
