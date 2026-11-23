using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Controls;
using Avalonia.Media;
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.Themes;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.Themes;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>Covers the write of an imported color map into the resources that the editor surfaces read.</summary>
[STATestClass]
public sealed class EditorThemeColorApplierTests
{
	private static Color ColorOf(object? brush) =>
#if AVALONIA
		((ISolidColorBrush)brush!).Color;
#else
		((SolidColorBrush)brush!).Color;
#endif

	private static IReadOnlyDictionary<string, ArgbColor> Colors(params (string Name, ArgbColor Color)[] entries) =>
		entries.ToDictionary(entry => entry.Name, entry => entry.Color);

#if AVALONIA
	private static IResourceDictionary CreateResources() => new ResourceDictionary();
#else
	private static ResourceDictionary CreateResources() => [];
#endif

	private static ResourceDictionary CreateHostPalette(Color background)
	{
		ResourceDictionary palette = new();
		palette[EditorResourceKeys.EditorSurfaceBackground] = new SolidColorBrush(background);
		return palette;
	}

#if AVALONIA
	private static object? Lookup(IResourceDictionary resources, object key)
	{
		resources.TryGetResource(key, null, out object? value);
		return value;
	}
#else
	private static object? Lookup(ResourceDictionary resources, object key) => resources[key];
#endif

	[TestMethod]
	public void Apply_AColorKeyedByTheNameOfAKey_WritesASolidBrushUnderTheKey()
	{
		var resources = CreateResources();

		using IDisposable _ = EditorThemeColorApplier.Apply(
			resources,
			Colors((nameof(EditorResourceKeys.EditorSurfaceSelectionBrush), new ArgbColor(A: 0x80, R: 0x26, G: 0x4F, B: 0x78)))
		);

		Assert.AreEqual(Color.FromArgb(a: 0x80, r: 0x26, g: 0x4F, b: 0x78), ColorOf(resources[EditorResourceKeys.EditorSurfaceSelectionBrush]));
	}

	[TestMethod]
	public void Apply_ANameThatIsNoKeyOfTheHolder_IsSkipped()
	{
		var resources = CreateResources();

		using IDisposable _ = EditorThemeColorApplier.Apply(
			resources,
			Colors(("TreeListRowBackgroundSelected", ArgbColor.White), (nameof(EditorResourceKeys.EditorSurfaceBackground), ArgbColor.Black))
		);

		Assert.HasCount(1, resources);
	}

	[TestMethod]
	public void Dispose_PutsBackWhatTheWriteReplacedAndRemovesWhatItAdded()
	{
		var resources = CreateResources();
		Brush original = new SolidColorBrush(Color.FromRgb(1, 2, 3));
		resources[EditorResourceKeys.EditorSurfaceBackground] = original;

		IDisposable lease = EditorThemeColorApplier.Apply(
			resources,

			Colors(
				(nameof(EditorResourceKeys.EditorSurfaceBackground), ArgbColor.Black),
				(nameof(EditorResourceKeys.EditorSurfaceForeground), ArgbColor.White)
			)
		);

		Assert.HasCount(2, resources);
		Assert.AreEqual(Color.FromRgb(0, 0, 0), ColorOf(resources[EditorResourceKeys.EditorSurfaceBackground]));

		lease.Dispose();
		lease.Dispose();

		Assert.HasCount(1, resources);
		Assert.AreSame(original, resources[EditorResourceKeys.EditorSurfaceBackground]);
	}

#if AVALONIA
	private static IDisposable ApplyBackground(IResourceDictionary resources, ArgbColor color) =>
#else
	private static IDisposable ApplyBackground(ResourceDictionary resources, ArgbColor color) =>
#endif
		EditorThemeColorApplier.Apply(resources, Colors((nameof(EditorResourceKeys.EditorSurfaceBackground), color)));

	[TestMethod]
	public void Dispose_HandlesDisposedInTheOrderTheyWereApplied_LeaveNoBrushOfEitherInTheDictionary()
	{
		var resources = CreateResources();

		IDisposable first = ApplyBackground(resources, ArgbColor.Black);
		IDisposable second = ApplyBackground(resources, ArgbColor.White);

		first.Dispose();

		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(resources[EditorResourceKeys.EditorSurfaceBackground]));

		second.Dispose();

		Assert.HasCount(0, resources);
	}

	[TestMethod]
	public void Dispose_HandlesDisposedInTheOrderTheyWereApplied_PutBackTheValueThatThereWasBeforeBoth()
	{
		var resources = CreateResources();
		Brush original = new SolidColorBrush(Color.FromRgb(1, 2, 3));
		resources[EditorResourceKeys.EditorSurfaceBackground] = original;

		IDisposable first = ApplyBackground(resources, ArgbColor.Black);
		IDisposable second = ApplyBackground(resources, ArgbColor.White);

		first.Dispose();
		second.Dispose();

		Assert.AreSame(original, resources[EditorResourceKeys.EditorSurfaceBackground]);
	}

	[TestMethod]
	public void Dispose_HandlesDisposedInReverseOrder_PutBackEachValueInTurn()
	{
		var resources = CreateResources();

		IDisposable first = ApplyBackground(resources, ArgbColor.Black);
		IDisposable second = ApplyBackground(resources, ArgbColor.White);

		second.Dispose();

		Assert.AreEqual(Color.FromRgb(0, 0, 0), ColorOf(resources[EditorResourceKeys.EditorSurfaceBackground]));

		first.Dispose();

		Assert.HasCount(0, resources);
	}

	[TestMethod]
	public void Dispose_AValueThatTheHostWroteWhileTheHandleLives_StaysInTheDictionary()
	{
		var resources = CreateResources();
		Brush hostBrush = new SolidColorBrush(Color.FromRgb(9, 8, 7));

		IDisposable lease = ApplyBackground(resources, ArgbColor.Black);
		resources[EditorResourceKeys.EditorSurfaceBackground] = hostBrush;

		lease.Dispose();

		Assert.AreSame(hostBrush, resources[EditorResourceKeys.EditorSurfaceBackground]);
	}

	[TestMethod]
	public void Dispose_AValueThatTheHostWroteBetweenTwoApplies_SurvivesTheDisposalOfBoth()
	{
		var resources = CreateResources();
		Brush original = new SolidColorBrush(Color.FromRgb(1, 2, 3));
		Brush hostBrush = new SolidColorBrush(Color.FromRgb(9, 8, 7));
		resources[EditorResourceKeys.EditorSurfaceBackground] = original;

		IDisposable first = ApplyBackground(resources, ArgbColor.Black);
		resources[EditorResourceKeys.EditorSurfaceBackground] = hostBrush;
		IDisposable second = ApplyBackground(resources, ArgbColor.White);

		first.Dispose();
		second.Dispose();

		Assert.AreSame(hostBrush, resources[EditorResourceKeys.EditorSurfaceBackground]);
	}

	[TestMethod]
	public void Dispose_AKeyThatTheHostRemovedBetweenTwoApplies_StaysRemovedAfterTheDisposalOfBoth()
	{
		var resources = CreateResources();
		Brush original = new SolidColorBrush(Color.FromRgb(1, 2, 3));
		resources[EditorResourceKeys.EditorSurfaceBackground] = original;

		IDisposable first = ApplyBackground(resources, ArgbColor.Black);
		resources.Remove(EditorResourceKeys.EditorSurfaceBackground);
		IDisposable second = ApplyBackground(resources, ArgbColor.White);

		first.Dispose();
		second.Dispose();

		Assert.HasCount(0, resources);
	}

	[TestMethod]
	public void Dispose_AValueThatTheHostWroteOverAKeyThatExisted_IsNotReplacedByTheValueFromBefore()
	{
		var resources = CreateResources();
		Brush original = new SolidColorBrush(Color.FromRgb(1, 2, 3));
		Brush hostBrush = new SolidColorBrush(Color.FromRgb(9, 8, 7));
		resources[EditorResourceKeys.EditorSurfaceBackground] = original;

		IDisposable lease = ApplyBackground(resources, ArgbColor.Black);
		resources[EditorResourceKeys.EditorSurfaceBackground] = hostBrush;

		lease.Dispose();

		Assert.AreSame(hostBrush, resources[EditorResourceKeys.EditorSurfaceBackground]);
	}

	[TestMethod]
	public void Dispose_AKeyThatAMergedDictionarySupplies_IsRemovedSoALaterSwapOfThatDictionaryShows()
	{
		var resources = CreateResources();
		resources.MergedDictionaries.Add(CreateHostPalette(Color.FromRgb(0xFF, 0, 0)));

		IDisposable lease = EditorThemeColorApplier.Apply(
			resources,
			Colors((nameof(EditorResourceKeys.EditorSurfaceBackground), ArgbColor.Black))
		);

		Assert.AreEqual(Color.FromRgb(0, 0, 0), ColorOf(Lookup(resources, EditorResourceKeys.EditorSurfaceBackground)));

		lease.Dispose();

		Assert.HasCount(0, resources);
		Assert.AreEqual(Color.FromRgb(0xFF, 0, 0), ColorOf(Lookup(resources, EditorResourceKeys.EditorSurfaceBackground)));

		resources.MergedDictionaries[0] = CreateHostPalette(Color.FromRgb(0, 0xFF, 0));

		Assert.AreEqual(Color.FromRgb(0, 0xFF, 0), ColorOf(Lookup(resources, EditorResourceKeys.EditorSurfaceBackground)));
	}

	[TestMethod]
	public void Dispose_AKeyThatTheDictionaryHoldsAndAMergedDictionarySupplies_PutsBackTheValueOfTheDictionaryItself()
	{
		var resources = CreateResources();
		Brush own = new SolidColorBrush(Color.FromRgb(1, 2, 3));
		resources.MergedDictionaries.Add(CreateHostPalette(Color.FromRgb(0xFF, 0, 0)));
		resources[EditorResourceKeys.EditorSurfaceBackground] = own;

		IDisposable lease = EditorThemeColorApplier.Apply(
			resources,
			Colors((nameof(EditorResourceKeys.EditorSurfaceBackground), ArgbColor.Black))
		);

		lease.Dispose();

		Assert.HasCount(1, resources);
		Assert.AreSame(own, resources[EditorResourceKeys.EditorSurfaceBackground]);
	}

	[TestMethod]
	public void AliasKeys_TheValueOfTheSourceKey_ComesToTheElementUnderTheNameOfTheKey()
	{
		Border scope = new();
		Brush source = new SolidColorBrush(Color.FromRgb(1, 2, 3));
		scope.Resources[EditorResourceKeys.EditorSurfaceBackground] = source;

		EditorThemeColorApplier.AliasKeys(
			scope,
			new Dictionary<string, string>
			{
				[nameof(EditorResourceKeys.EditorSurfaceForeground)] = nameof(EditorResourceKeys.EditorSurfaceBackground),
			}
		);

		Assert.AreSame(source, scope.Resources[EditorResourceKeys.EditorSurfaceForeground]);
	}

	[TestMethod]
	public void AliasKeys_ASourceThatChangedBetweenTwoCalls_ReplacesTheCopy()
	{
		Border scope = new();
		Brush first = new SolidColorBrush(Color.FromRgb(1, 2, 3));
		Brush second = new SolidColorBrush(Color.FromRgb(4, 5, 6));
		Dictionary<string, string> aliases = new()
		{
			[nameof(EditorResourceKeys.EditorSurfaceForeground)] = nameof(EditorResourceKeys.EditorSurfaceBackground),
		};

		scope.Resources[EditorResourceKeys.EditorSurfaceBackground] = first;
		EditorThemeColorApplier.AliasKeys(scope, aliases);

		scope.Resources[EditorResourceKeys.EditorSurfaceBackground] = second;
		EditorThemeColorApplier.AliasKeys(scope, aliases);

		Assert.AreSame(second, scope.Resources[EditorResourceKeys.EditorSurfaceForeground]);
	}

	[TestMethod]
	public void AliasKeys_ANameThatNoHolderCarries_IsSkipped()
	{
		Border scope = new();
		scope.Resources[EditorResourceKeys.EditorSurfaceBackground] = new SolidColorBrush(Color.FromRgb(1, 2, 3));

		EditorThemeColorApplier.AliasKeys(
			scope,
			new Dictionary<string, string>
			{
				["NoSuchKey"] = nameof(EditorResourceKeys.EditorSurfaceBackground),
				[nameof(EditorResourceKeys.EditorSurfaceForeground)] = "NoSuchSource",
			}
		);

		Assert.HasCount(1, scope.Resources);
	}

	[TestMethod]
	public void AliasKeys_NullArguments_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => EditorThemeColorApplier.AliasKeys(null!, new Dictionary<string, string>()));
		Assert.ThrowsExactly<ArgumentNullException>(() => EditorThemeColorApplier.AliasKeys(new Border(), null!));
	}

	[DataRow(typeof(FileLoadException))]
	[DataRow(typeof(BadImageFormatException))]
	[TestMethod]
	public void FindHolders_AnAssemblyThatIsPresentButCannotLoad_LeavesItsHolderOutInsteadOfThrowing(Type exceptionType)
	{
		List<Type> holders = EditorThemeColorApplier.FindHolders(_ => throw (Exception)Activator.CreateInstance(exceptionType)!);

		Assert.AreSequenceEqual<Type>([typeof(EditorResourceKeys)], holders);
	}

	[TestMethod]
	public void FindHolders_AHolderThatTheResolverFinds_IsListedAfterTheEditorHolder()
	{
		List<Type> holders = EditorThemeColorApplier.FindHolders(name =>
			name.StartsWith("Nickelony.CodeKit.Markdown.", StringComparison.Ordinal) ? typeof(string) : null
		);

		Assert.AreSequenceEqual<Type>([typeof(EditorResourceKeys), typeof(string)], holders);
	}

	[TestMethod]
	public void Apply_NullArguments_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => EditorThemeColorApplier.Apply(null!, Colors()));
		Assert.ThrowsExactly<ArgumentNullException>(() => EditorThemeColorApplier.Apply(CreateResources(), null!));
	}

#if !AVALONIA
	[TestCategory(TestCategories.InteractiveWindow)]
#endif
	[TestMethod]
	public void Apply_OnTheResourcesOfAWindow_ColorsAnEditorThatTheStyleCovers()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("a");
		using HostWindow _ = hostWindow;

		EditorSurface.ApplyStyle(editor);

		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(editor.Background));

		using IDisposable lease = EditorThemeColorApplier.Apply(
			hostWindow.Resources,

			Colors(
				(nameof(EditorResourceKeys.EditorSurfaceBackground), ArgbColor.FromRgb(0x10, 0x18, 0x20)),
				(nameof(EditorResourceKeys.EditorSurfaceSelectionBrush), ArgbColor.FromRgb(0x20, 0x40, 0x60))
			)
		);

		Assert.AreEqual(Color.FromRgb(0x10, 0x18, 0x20), ColorOf(editor.Background));
		Assert.AreEqual(Color.FromRgb(0x20, 0x40, 0x60), ColorOf(editor.TextArea.SelectionBrush));
	}
}
