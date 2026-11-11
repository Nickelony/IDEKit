#if AVALONIALOCALIZATION
using Avalonia.Data;
using Avalonia.Markup.Xaml;
#else
using System.Windows.Data;
using System.Windows.Markup;
using System.Xaml;
#endif

#if AVALONIALOCALIZATION

namespace Nickelony.Toolkit.Localization.Avalonia;

#else

namespace Nickelony.Toolkit.Localization.Wpf;

#endif

/// <summary>A markup extension that binds a property to a localized string, which refreshes when the language of the localizer changes.</summary>
/// <remarks>
/// <para>
/// A key without <c>~</c> is scoped
/// by the root object of the XAML file: <c>{Localize Title}</c> in <c>TombEditor.Views.MainWindow</c> reads <c>TombEditor.MainWindow.Title</c>,
/// as <see cref="LocalizationScope"/> builds it. A key that starts with <c>~</c> is absolute. The extension reads <see cref="Localizer.Default"/>
/// unless <see cref="Source"/> names another localizer.
/// </para>
/// <para>
/// The extension binds to the indexer of the localizer one way and adds no converter, so the string fills in the layout the property already has.
/// </para>
/// </remarks>
public sealed class LocalizeExtension : MarkupExtension
{
	/// <param name="key">The key, relative to the root object of the file or absolute with a leading <c>~</c>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
	public LocalizeExtension(string key)
	{
		ArgumentNullException.ThrowIfNull(key);
		Key = key;
	}

	/// <summary>The key, relative to the root object of the file or absolute with a leading <c>~</c>.</summary>
	public string Key { get; set; }

	/// <summary>The localizer to read, or <see langword="null"/> for <see cref="Localizer.Default"/>.</summary>
	public Localizer? Source { get; set; }

	/// <summary>Creates the binding of the property to the string.</summary>
	/// <param name="serviceProvider">The service provider of the markup context, which names the root object.</param>
	/// <returns>The binding.</returns>
	/// <exception cref="InvalidOperationException">
	/// No localizer is set: <see cref="Source"/> is <see langword="null"/> and so is <see cref="Localizer.Default"/>.
	/// </exception>
	public override object ProvideValue(IServiceProvider serviceProvider)
	{
		Localizer localizer = Source ?? Localizer.Default ?? throw new InvalidOperationException("Set Localizer.Default before the XAML that uses Localize loads.");

		var binding = new Binding($"[{ResolveKey(localizer, serviceProvider)}]") { Mode = BindingMode.OneWay, Source = localizer };

#if AVALONIALOCALIZATION
		return binding;
#else
		return binding.ProvideValue(serviceProvider);
#endif
	}

	private string ResolveKey(Localizer localizer, IServiceProvider serviceProvider)
	{
		if (Key.StartsWith(LocalizationScope.AbsoluteKeyMarker))
			return Key.TrimStart(LocalizationScope.AbsoluteKeyMarker);

		object? root = (serviceProvider.GetService(typeof(IRootObjectProvider)) as IRootObjectProvider)?.RootObject;

		return root is null ? Key : localizer.KeyOf(root.GetType(), Key);
	}
}
