using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Lsp.Client.Tests;

[TestClass]
public sealed class LanguageServerClientOptionsTests
{
	[TestMethod]
	public void WithNullSettingsFactory_ThrowsArgumentNullException()
	{
		// A settings factory is always required: the default pushes an empty payload, so an explicit null is a
		// contract violation the options reject at assignment instead of failing the later handshake.
		ArgumentNullException exception = Assert.ThrowsExactly<ArgumentNullException>(() =>
			LanguageServerClientOptions.Default with
			{
				SettingsFactory = null!,
			}
		);

		Assert.AreEqual("SettingsFactory", exception.ParamName);
	}

	[TestMethod]
	public void ResponsivenessProbe_DefaultsToTheUnknownRequestAndNullSendsNone()
	{
		Assert.AreSame(ResponsivenessProbe.UnknownRequest, LanguageServerClientOptions.Default.ResponsivenessProbe);
		Assert.IsNull((LanguageServerClientOptions.Default with { ResponsivenessProbe = null }).ResponsivenessProbe);
	}

	[TestMethod]
	public void RejectsInvalidTimeoutValues()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			LanguageServerClientOptions.Default with
			{
				InitializeRequestTimeout = TimeSpan.Zero,
			}
		);

		ArgumentOutOfRangeException infiniteTimeoutException = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			LanguageServerClientOptions.Default with
			{
				ShutdownRequestTimeout = Timeout.InfiniteTimeSpan,
			}
		);

		Assert.Contains("Infinite timeouts are not supported", infiniteTimeoutException.Message);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			LanguageServerClientOptions.Default with
			{
				DisposeWaitTimeout = TimeSpan.FromMilliseconds(-1),
			}
		);
	}

	[TestMethod]
	public void RejectsTimeoutsAboveThePlatformTimerLimit()
	{
		ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			LanguageServerClientOptions.Default with
			{
				InitializeRequestTimeout = TimeSpan.FromDays(50),
			}
		);

		Assert.Contains("platform limit", exception.Message);
	}

	[TestMethod]
	public void Default_HasTheDocumentedDefaults()
	{
		LanguageServerClientOptions defaults = LanguageServerClientOptions.Default;

		Assert.AreEqual(TimeSpan.FromSeconds(20), defaults.InitializeRequestTimeout);
		Assert.IsTrue(defaults.RequireTextDocumentSynchronization);
		Assert.AreEqual(new DocumentIdentityPolicy(), defaults.IdentityPolicy);
		Assert.IsEmpty(defaults.SessionStartNotificationsFactory([TestPaths.Root], CancellationToken.None));
	}

	[TestMethod]
	public void SessionStartNotificationsFactory_RejectsNull()
	{
		ArgumentNullException exception = Assert.ThrowsExactly<ArgumentNullException>(() =>
			LanguageServerClientOptions.Default with
			{
				SessionStartNotificationsFactory = null!,
			}
		);

		Assert.AreEqual("SessionStartNotificationsFactory", exception.ParamName);
	}

	[TestMethod]
	public void ClientCapabilitiesFactory_RejectsNull()
	{
		ArgumentNullException exception = Assert.ThrowsExactly<ArgumentNullException>(() =>
			LanguageServerClientOptions.Default with
			{
				ClientCapabilitiesFactory = null!,
			}
		);

		Assert.AreEqual("ClientCapabilitiesFactory", exception.ParamName);
	}

	[TestMethod]
	public void InitializationOptionsFactory_RejectsNull()
	{
		ArgumentNullException exception = Assert.ThrowsExactly<ArgumentNullException>(() =>
			LanguageServerClientOptions.Default with
			{
				InitializationOptionsFactory = null!,
			}
		);

		Assert.AreEqual("InitializationOptionsFactory", exception.ParamName);
	}

	[TestMethod]
	public void IdentityPolicy_RejectsNull()
	{
		ArgumentNullException exception = Assert.ThrowsExactly<ArgumentNullException>(() =>
			LanguageServerClientOptions.Default with
			{
				IdentityPolicy = null!,
			}
		);

		Assert.AreEqual("IdentityPolicy", exception.ParamName);
	}

	[TestMethod]
	public void InitializeParametersFactory_RejectsNull()
	{
		ArgumentNullException exception = Assert.ThrowsExactly<ArgumentNullException>(() =>
			LanguageServerClientOptions.Default with
			{
				InitializeParametersFactory = null!,
			}
		);

		Assert.AreEqual("InitializeParametersFactory", exception.ParamName);
	}
}
