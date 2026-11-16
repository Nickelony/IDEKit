namespace Nickelony.Lsp.Provider;

/// <summary>The collaborators a <see cref="MirroredDocumentSynchronizer"/> is built from.</summary>
internal sealed record MirroredDocumentSynchronizerContext(
	ProviderContext Provider,
	DocumentOperationScheduler Scheduler,
	PendingCloseTracker PendingCloses,
	ProviderLifecycleCoordinator Lifecycle,
	DocumentNotificationSender NotificationSender,
	DocumentCloser Closer,
	DocumentSignals Signals,
	DocumentRenameCoordinator Renamer,
	LanguageServerFeatureProviderTestHooks TestHooks
);
