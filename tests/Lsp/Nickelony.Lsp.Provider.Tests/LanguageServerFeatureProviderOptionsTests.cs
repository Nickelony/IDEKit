namespace Nickelony.Lsp.Provider.Tests;

/// <summary>Covers the range checks of the provider options, which each property runs when it is assigned.</summary>
[TestClass]
public sealed class LanguageServerFeatureProviderOptionsTests
{
	[TestMethod]
	public void Default_HoldsTheDocumentedValues()
	{
		LanguageServerFeatureProviderOptions options = LanguageServerFeatureProviderOptions.Default;

		Assert.AreEqual(TimeSpan.FromSeconds(10), options.RequestTimeout);
		Assert.AreEqual(2, options.RequestTimeoutRestartThreshold);
		Assert.AreEqual(3, options.MaxConsecutiveStartupFailures);
		Assert.AreEqual(16, options.MaxTrackedIdleDocuments);
		Assert.AreEqual(TimeSpan.FromMilliseconds(150), options.RefreshDebounceDelay);
		Assert.AreEqual(new DocumentIdentityPolicy(), options.IdentityPolicy);
		Assert.AreEqual(FileUriAuthorityPolicy.LocalOnly, options.FileUriAuthority);
		Assert.AreSame(LanguageServerOutputOptions.Default, options.ServerOutput);
		Assert.AreSame(HangReportOptions.Default, options.HangReport);
		Assert.AreEqual(ServerTraceMode.Off, options.Trace);
		Assert.IsNull(options.Locale);
		Assert.IsNull(options.ClientInfo);
		Assert.AreEqual(LanguageServerClientOptions.Default.InitializeRequestTimeout, options.InitializeRequestTimeout);
		Assert.AreEqual(LanguageServerClientOptions.Default.ShutdownRequestTimeout, options.ShutdownRequestTimeout);
		Assert.AreEqual(LanguageServerClientOptions.Default.DisposeWaitTimeout, options.DisposeWaitTimeout);
	}

	[TestMethod]
	public void LifecycleBudgets_ReachTheClientThatTheProviderCreates()
	{
		using var provider = new LanguageServerFeatureProvider(
			profile: TestProviders.Profile,
			workspaceRootFolderPaths: [TestPaths.Root],
			serverExecutablePath: Path.Combine(TestPaths.Root, "server.exe"),

			options: new LanguageServerFeatureProviderOptions
			{
				InitializeRequestTimeout = TimeSpan.FromSeconds(41),
				ShutdownRequestTimeout = TimeSpan.FromSeconds(7),
				DisposeWaitTimeout = TimeSpan.FromSeconds(9),
			}
		);

		LanguageServerClientOptions? clientOptions = provider.ClientSpecification?.Options;

		Assert.AreEqual(TimeSpan.FromSeconds(41), clientOptions?.InitializeRequestTimeout);
		Assert.AreEqual(TimeSpan.FromSeconds(7), clientOptions?.ShutdownRequestTimeout);
		Assert.AreEqual(TimeSpan.FromSeconds(9), clientOptions?.DisposeWaitTimeout);
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(-1)]
	public void LifecycleBudgets_ThatAreNotPositive_Throw(int seconds)
	{
		TimeSpan value = TimeSpan.FromSeconds(seconds);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new LanguageServerFeatureProviderOptions { InitializeRequestTimeout = value });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new LanguageServerFeatureProviderOptions { ShutdownRequestTimeout = value });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new LanguageServerFeatureProviderOptions { DisposeWaitTimeout = value });
	}

	[TestMethod]
	public void LifecycleBudgets_ThatAreInfinite_Throw()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			_ = new LanguageServerFeatureProviderOptions { InitializeRequestTimeout = Timeout.InfiniteTimeSpan }
		);
	}

	[TestMethod]
	public void Default_KeepsTheStockWatcherChoicesTheFirstDocumentVersionAndNoFolderNames()
	{
		LanguageServerFeatureProviderOptions options = LanguageServerFeatureProviderOptions.Default;

		Assert.AreSame(FileWatcherOptions.Default, options.FileWatching);
		Assert.AreEqual(TimeSpan.FromSeconds(5), options.MissingRootRetryInterval);
		Assert.AreEqual(1, options.InitialDocumentVersion);
		Assert.IsNull(options.GetWorkspaceFolderName);
		Assert.IsFalse(options.ApplyResourceOperations);
		Assert.IsFalse(options.ConfirmAnnotatedEdits);
	}

	[TestMethod]
	public void FileWatching_Null_ThrowsArgumentNullException() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new LanguageServerFeatureProviderOptions { FileWatching = null! });

	[TestMethod]
	[DataRow(0)]
	[DataRow(-3)]
	public void MissingRootRetryInterval_NotGreaterThanZero_ThrowsArgumentOutOfRangeException(int seconds)
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			_ = new LanguageServerFeatureProviderOptions { MissingRootRetryInterval = TimeSpan.FromSeconds(seconds) }
		);
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(-3)]
	public void InitialDocumentVersion_BelowOne_ThrowsArgumentOutOfRangeException(int version) =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new LanguageServerFeatureProviderOptions { InitialDocumentVersion = version });

	[TestMethod]
	public void Trace_UndefinedValue_ThrowsArgumentOutOfRangeException() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new LanguageServerFeatureProviderOptions { Trace = (ServerTraceMode)99 });

	[TestMethod]
	public void IdentityPolicy_Null_ThrowsArgumentNullException() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new LanguageServerFeatureProviderOptions { IdentityPolicy = null! });

	[TestMethod]
	public void ServerOutput_Null_ThrowsArgumentNullException() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new LanguageServerFeatureProviderOptions { ServerOutput = null! });

	[TestMethod]
	public void HangReport_Null_ThrowsArgumentNullException() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new LanguageServerFeatureProviderOptions { HangReport = null! });

	[TestMethod]
	public void FileUriAuthority_UndefinedValue_ThrowsArgumentOutOfRangeException()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			_ = new LanguageServerFeatureProviderOptions { FileUriAuthority = (FileUriAuthorityPolicy)99 }
		);
	}

	[TestMethod]
	public void RequestTimeout_NotGreaterThanZero_ThrowsArgumentOutOfRangeException()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new LanguageServerFeatureProviderOptions { RequestTimeout = TimeSpan.Zero });

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			_ = new LanguageServerFeatureProviderOptions { RequestTimeout = TimeSpan.FromMilliseconds(-2) }
		);
	}

	[TestMethod]
	public void RequestTimeout_BeyondInt32Milliseconds_ThrowsArgumentOutOfRangeException()
	{
		var tooLarge = TimeSpan.FromMilliseconds((double)int.MaxValue + 1);

		ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			_ = new LanguageServerFeatureProviderOptions { RequestTimeout = tooLarge }
		);

		Assert.AreEqual(tooLarge, exception.ActualValue);
	}

	[TestMethod]
	public void RequestTimeout_AtItsBounds_IsAccepted()
	{
		Assert.AreEqual(TimeSpan.FromTicks(1), new LanguageServerFeatureProviderOptions { RequestTimeout = TimeSpan.FromTicks(1) }.RequestTimeout);

		Assert.AreEqual(
			TimeSpan.FromMilliseconds(int.MaxValue),
			new LanguageServerFeatureProviderOptions { RequestTimeout = TimeSpan.FromMilliseconds(int.MaxValue) }.RequestTimeout
		);
	}

	[TestMethod]
	public void RequestTimeoutRestartThreshold_Negative_ThrowsArgumentOutOfRangeException() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new LanguageServerFeatureProviderOptions { RequestTimeoutRestartThreshold = -1 });

	[TestMethod]
	public void RequestTimeoutRestartThreshold_Zero_IsAcceptedAndDisablesTimeoutRestarts() =>
		Assert.AreEqual(0, new LanguageServerFeatureProviderOptions { RequestTimeoutRestartThreshold = 0 }.RequestTimeoutRestartThreshold);

	[TestMethod]
	public void MaxConsecutiveStartupFailures_BelowOne_ThrowsArgumentOutOfRangeException() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new LanguageServerFeatureProviderOptions { MaxConsecutiveStartupFailures = 0 });

	[TestMethod]
	public void MaxConsecutiveStartupFailures_One_IsAccepted() =>
		Assert.AreEqual(1, new LanguageServerFeatureProviderOptions { MaxConsecutiveStartupFailures = 1 }.MaxConsecutiveStartupFailures);

	[TestMethod]
	public void MaxTrackedIdleDocuments_Negative_ThrowsArgumentOutOfRangeException() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new LanguageServerFeatureProviderOptions { MaxTrackedIdleDocuments = -1 });

	[TestMethod]
	public void MaxTrackedIdleDocuments_Zero_IsAcceptedAndDisablesIdleRetention() =>
		Assert.AreEqual(0, new LanguageServerFeatureProviderOptions { MaxTrackedIdleDocuments = 0 }.MaxTrackedIdleDocuments);

	[TestMethod]
	public void RefreshDebounceDelay_Negative_ThrowsArgumentOutOfRangeException()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			_ = new LanguageServerFeatureProviderOptions { RefreshDebounceDelay = TimeSpan.FromMilliseconds(-1) }
		);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			_ = new LanguageServerFeatureProviderOptions { RefreshDebounceDelay = Timeout.InfiniteTimeSpan }
		);
	}

	[TestMethod]
	public void RefreshDebounceDelay_BeyondInt32Milliseconds_ThrowsArgumentOutOfRangeException()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			_ = new LanguageServerFeatureProviderOptions { RefreshDebounceDelay = TimeSpan.FromMilliseconds((double)int.MaxValue + 1) }
		);
	}

	[TestMethod]
	public void RefreshDebounceDelay_AtItsBounds_IsAccepted()
	{
		Assert.AreEqual(TimeSpan.Zero, new LanguageServerFeatureProviderOptions { RefreshDebounceDelay = TimeSpan.Zero }.RefreshDebounceDelay);

		Assert.AreEqual(
			TimeSpan.FromMilliseconds(int.MaxValue),
			new LanguageServerFeatureProviderOptions { RefreshDebounceDelay = TimeSpan.FromMilliseconds(int.MaxValue) }.RefreshDebounceDelay
		);
	}

	[TestMethod]
	public void With_AnOutOfRangeValue_ThrowsArgumentOutOfRangeException()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			_ = LanguageServerFeatureProviderOptions.Default with { MaxTrackedIdleDocuments = -1 }
		);
	}

	[TestMethod]
	public void With_AValidValue_KeepsTheOtherValues()
	{
		LanguageServerFeatureProviderOptions options = LanguageServerFeatureProviderOptions.Default with { MaxConsecutiveStartupFailures = 5 };

		Assert.AreEqual(5, options.MaxConsecutiveStartupFailures);
		Assert.AreEqual(LanguageServerFeatureProviderOptions.Default.RequestTimeout, options.RequestTimeout);
		Assert.AreEqual(LanguageServerFeatureProviderOptions.Default.MaxTrackedIdleDocuments, options.MaxTrackedIdleDocuments);
	}
}
