using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace Nickelony.Toolkit.SpacedPanels.Wpf;

/// <summary>Turns the shorthand string of a <see cref="SpacedGrid"/> attribute into definitions.</summary>
/// <remarks>
/// WPF cannot create a definition collection of its own, so the result is the collection
/// of a throwaway <see cref="Grid"/>, and the property setter copies the definitions out of it.
/// </remarks>
internal abstract class GridDefinitionsConverter<TCollection> : TypeConverter
	where TCollection : class
{
	public sealed override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) =>
		sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

	public sealed override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value) =>
		value is string text ? Create(GridLengthList.Parse(text)) : base.ConvertFrom(context, culture, value);

	protected abstract TCollection Create(IReadOnlyList<GridLength> lengths);
}

/// <summary>Converts the <c>ColumnDefinitions</c> attribute of a <see cref="SpacedGrid"/>.</summary>
internal sealed class ColumnDefinitionsConverter : GridDefinitionsConverter<ColumnDefinitionCollection>
{
	protected override ColumnDefinitionCollection Create(IReadOnlyList<GridLength> lengths)
	{
		ColumnDefinitionCollection collection = new Grid().ColumnDefinitions;

		foreach (GridLength length in lengths)
			collection.Add(new ColumnDefinition { Width = length });

		return collection;
	}
}

/// <summary>Converts the <c>RowDefinitions</c> attribute of a <see cref="SpacedGrid"/>.</summary>
internal sealed class RowDefinitionsConverter : GridDefinitionsConverter<RowDefinitionCollection>
{
	protected override RowDefinitionCollection Create(IReadOnlyList<GridLength> lengths)
	{
		RowDefinitionCollection collection = new Grid().RowDefinitions;

		foreach (GridLength length in lengths)
			collection.Add(new RowDefinition { Height = length });

		return collection;
	}
}
