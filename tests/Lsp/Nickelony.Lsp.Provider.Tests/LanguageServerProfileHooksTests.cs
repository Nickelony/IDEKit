using System.Text.Json.Nodes;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class LanguageServerProfileHooksTests
{
	[TestMethod]
	public void Default_DescribesALanguageWithoutConfigurationFilesAndWithEmptyPayloads()
	{
		LanguageServerProfileHooks hooks = LanguageServerProfileHooks.Default;

		Assert.IsFalse(hooks.IsConfigurationPath("any.file"));
		Assert.IsEmpty(hooks.SettingsFactory().AsObject());
		Assert.IsNotNull(hooks.InitializationOptionsFactory());
		Assert.IsNull(hooks.SessionStartNotificationsFactory);
		Assert.IsNull(hooks.ResponsivenessProbe);
	}

	[TestMethod]
	public void NullHooks_AreRejected()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new LanguageServerProfileHooks { IsConfigurationPath = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => new LanguageServerProfileHooks { SettingsFactory = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => new LanguageServerProfileHooks { InitializationOptionsFactory = null! });
	}

	[TestMethod]
	public void UnsetHooks_KeepTheirDefaults()
	{
		var hooks = new LanguageServerProfileHooks { IsConfigurationPath = static path => path == "settings.json" };

		Assert.IsTrue(hooks.IsConfigurationPath("settings.json"));
		Assert.AreSame(LanguageServerProfileHooks.Default.SettingsFactory, hooks.SettingsFactory);
		Assert.AreSame(LanguageServerProfileHooks.Default.InitializationOptionsFactory, hooks.InitializationOptionsFactory);
		Assert.IsNull(hooks.SessionStartNotificationsFactory);
	}

	[TestMethod]
	public void Settings_BuildAFreshDocumentOnEveryCall()
	{
		LanguageServerProfileHooks hooks = LanguageServerProfileHooks.Default;

		JsonNode first = hooks.SettingsFactory();
		JsonNode second = hooks.SettingsFactory();

		Assert.AreNotSame(first, second);
	}
}
