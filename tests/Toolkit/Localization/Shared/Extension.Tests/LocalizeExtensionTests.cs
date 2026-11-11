#if AVALONIALOCALIZATION
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

namespace Nickelony.Toolkit.Localization.Avalonia.Tests;

#else
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Xaml;

namespace Nickelony.Toolkit.Localization.Wpf.Tests;

#endif // AVALONIALOCALIZATION

/// <summary>
/// Verifies the markup extension of the adapter: the key scope, the binding to the localizer, and that the bound text follows a language switch,
/// including a pseudo-language that grows every string.
/// </summary>
[STATestClass]
public sealed class LocalizeExtensionTests
{
	private static Localizer CreateLocalizer()
	{
		var english = new Dictionary<string, string> { ["Title"] = "Save the file" };

		var source = new FakeLocalizationFileSource()
			.With("en", "App", System.Text.Json.JsonSerializer.Serialize(english))
			.With("qps-ploc", "App", System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string> { ["Title"] = PseudoLocalizer.Convert("Save the file") }))
			.With("en", "Nickelony", """{ "SampleWindow": { "Title": "Scoped title" } }""");

		var localizer = new Localizer(source);

		Assert.IsTrue(localizer.LoadLanguage("en"));

		return localizer;
	}

	[TestMethod]
	public void ProvideValue_WithoutALocalizer_ThrowsInvalidOperationException()
	{
		Localizer? before = Localizer.Default;

		try
		{
			Localizer.Default = null;

			var extension = new LocalizeExtension("~App.Title");

			Assert.ThrowsExactly<InvalidOperationException>(() => extension.ProvideValue(new FakeServiceProvider(root: null)));
		}
		finally
		{
			Localizer.Default = before;
		}
	}

	[TestMethod]
	public void ProvideValue_AnAbsoluteKey_BindsTheTextToTheString()
	{
		TextBlock block = BindText(new LocalizeExtension("~App.Title") { Source = CreateLocalizer() }, root: null);
		Assert.AreEqual("Save the file", block.Text);
	}

	[TestMethod]
	public void ProvideValue_ARelativeKey_IsScopedByTheRootObject()
	{
		TextBlock block = BindText(new LocalizeExtension("Title") { Source = CreateLocalizer() }, root: new SampleWindow());
		Assert.AreEqual("Scoped title", block.Text);
	}

	[TestMethod]
	public void ProvideValue_ARelativeKeyWithoutARootObject_UsesTheKeyAsWritten()
	{
		TextBlock block = BindText(new LocalizeExtension("App.Title") { Source = CreateLocalizer() }, root: null);
		Assert.AreEqual("Save the file", block.Text);
	}

	[TestMethod]
	public void ProvideValue_TheDefaultLocalizer_IsReadWhenNoSourceIsSet()
	{
		Localizer? before = Localizer.Default;

		try
		{
			Localizer.Default = CreateLocalizer();
			Assert.AreEqual("Save the file", BindText(new LocalizeExtension("~App.Title"), root: null).Text);
		}
		finally
		{
			Localizer.Default = before;
		}
	}

	[TestMethod]
	public void BoundText_AfterALanguageSwitchToThePseudoLanguage_ShowsTheLongerStringAndSwitchesBack()
	{
		Localizer localizer = CreateLocalizer();

		TextBlock block = BindText(new LocalizeExtension("~App.Title") { Source = localizer }, root: null);

		string plain = block.Text!;

		Assert.IsTrue(localizer.LoadLanguage("qps-ploc"));
		Flush();

		Assert.AreEqual(PseudoLocalizer.Convert("Save the file"), block.Text);
		Assert.IsGreaterThan(plain.Length, block.Text!.Length, "The pseudo-language grows the string, so a layout that clips it shows.");

		Assert.IsTrue(localizer.LoadLanguage("en"));
		Flush();

		Assert.AreEqual(plain, block.Text);
	}

	private static TextBlock BindText(LocalizeExtension extension, object? root)
	{
		object value = extension.ProvideValue(new FakeServiceProvider(root));

		var block = new TextBlock();

#if AVALONIALOCALIZATION
		block.Bind(TextBlock.TextProperty, (global::Avalonia.Data.Binding)value);
#else
		BindingOperations.SetBinding(block, TextBlock.TextProperty, (Binding)value);
#endif

		Flush();

		return block;
	}

	private static void Flush()
	{
#if AVALONIALOCALIZATION
		Dispatcher.UIThread.RunJobs();
#else
		Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.ContextIdle);
#endif
	}

	private sealed class SampleWindow;

	private sealed class FakeServiceProvider(object? root) : IServiceProvider
	{
		public object? GetService(Type serviceType) =>
			serviceType == typeof(IRootObjectProvider) && root is not null ? new FakeRootObjectProvider(root) : null;
	}

	private sealed class FakeRootObjectProvider(object root) : IRootObjectProvider
	{
		public object RootObject => root;

#if AVALONIALOCALIZATION
		public object IntermediateRootObject => root;
#endif
	}
}
