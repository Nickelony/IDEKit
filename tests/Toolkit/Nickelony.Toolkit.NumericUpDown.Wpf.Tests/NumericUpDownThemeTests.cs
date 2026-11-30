using System.Reflection;
using System.Windows;
using System.Windows.Media;

namespace Nickelony.Toolkit.NumericUpDown.Wpf.Tests;

/// <summary>Verifies the three variants of the theme: every key has a brush in Light, Dark and Classic, and the field reads the keys.</summary>
[STATestClass]
public sealed class NumericUpDownThemeTests
{
	private static readonly Uri s_classic;

	static NumericUpDownThemeTests()
	{
		// A pack address loads only after the Application type registered its scheme, which a host does by starting one and a test does by touching the type.
		_ = System.Windows.Application.Current;

		s_classic = new Uri("pack://application:,,,/Nickelony.Toolkit.NumericUpDown.Wpf;component/Themes/Classic.xaml");
	}

	[TestMethod]
	public void EveryVariant_DefinesEveryKeyOfTheHolderAsABrush()
	{
		ComponentResourceKey[] keys = HolderKeys();

		Assert.HasCount(16, keys);

		foreach ((string name, Uri source) in Variants())
		{
			var dictionary = new ResourceDictionary { Source = source };

			Assert.HasCount(keys.Length, dictionary.Keys.Cast<object>().ToArray(), name);

			foreach (ComponentResourceKey key in keys)
				Assert.IsInstanceOfType<SolidColorBrush>(dictionary[key], $"{name}: {key.ResourceId}");
		}
	}

	[TestMethod]
	public void TheDefaultTemplate_ReadsTheLightKeysWithNothingMerged()
	{
		var field = new NumericUpDown();

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		Assert.AreEqual(Colors.White, ColorOf(field.Background));
		Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(field.Foreground));
		Assert.AreEqual(Color.FromRgb(0xA0, 0xA0, 0xA0), ColorOf(field.BorderBrush));
	}

	[TestMethod]
	public void TheDarkDictionary_GivesTheDarkValues()
	{
		var dark = new ResourceDictionary { Source = NumericUpDownResourceKeys.DarkThemeUri };

		Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(dark[NumericUpDownResourceKeys.NumericUpDownBackground]));
		Assert.AreEqual(Color.FromRgb(0xD4, 0xD4, 0xD4), ColorOf(dark[NumericUpDownResourceKeys.NumericUpDownForeground]));
	}

	[TestMethod]
	public void AMergedDarkDictionary_RestylesAFieldThatIsAlreadyRealized()
	{
		var field = new NumericUpDown { Resources = new ResourceDictionary() };

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		field.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = NumericUpDownResourceKeys.DarkThemeUri });

		Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(field.Background));
		Assert.AreEqual(Color.FromRgb(0xD4, 0xD4, 0xD4), ColorOf(field.Foreground));
	}

	[TestMethod]
	public void TheClassicDictionary_ReadsEveryColorFromTheSystemColors()
	{
		var classic = new ResourceDictionary { Source = s_classic };

		Assert.AreEqual(SystemColors.WindowColor, ColorOf(classic[NumericUpDownResourceKeys.NumericUpDownBackground]));
		Assert.AreEqual(SystemColors.WindowTextColor, ColorOf(classic[NumericUpDownResourceKeys.NumericUpDownForeground]));
		Assert.AreEqual(SystemColors.HighlightColor, ColorOf(classic[NumericUpDownResourceKeys.NumericUpDownSpinnerBackgroundHover]));
		Assert.AreEqual(SystemColors.HighlightTextColor, ColorOf(classic[NumericUpDownResourceKeys.NumericUpDownSpinnerForegroundHover]));
		Assert.AreEqual(SystemColors.GrayTextColor, ColorOf(classic[NumericUpDownResourceKeys.NumericUpDownForegroundDisabled]));
	}

	[TestMethod]
	public void ADisabledField_ReadsTheDisabledKeys()
	{
		var field = new NumericUpDown { IsEnabled = false };

		using IDisposable scope = WpfToolkitTestHost.Realize(field);

		Assert.AreEqual(Color.FromRgb(0xF3, 0xF3, 0xF3), ColorOf(field.Background));
		Assert.AreEqual(Color.FromRgb(0xC8, 0xC8, 0xC8), ColorOf(field.BorderBrush));
	}

	[TestMethod]
	public void TheKeys_AreOwnedByTheField()
	{
		foreach (ComponentResourceKey key in HolderKeys())
		{
			Assert.AreEqual(typeof(NumericUpDown), key.TypeInTargetAssembly);
			Assert.StartsWith(nameof(NumericUpDown), (string)key.ResourceId);
		}
	}

	private static IEnumerable<(string Name, Uri Source)> Variants() =>
		[
			("Light", NumericUpDownResourceKeys.LightThemeUri),
			("Dark", NumericUpDownResourceKeys.DarkThemeUri),
			("Classic", s_classic),
		];

	private static ComponentResourceKey[] HolderKeys() =>
		[
			.. typeof(NumericUpDownResourceKeys)
				.GetProperties(BindingFlags.Public | BindingFlags.Static)
				.Where(property => property.PropertyType == typeof(ComponentResourceKey))
				.Select(property => (ComponentResourceKey)property.GetValue(null)!),
		];

	private static Color ColorOf(object? brush) => ((SolidColorBrush)brush!).Color;
}
