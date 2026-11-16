using System.Globalization;
using System.Windows.Data;

namespace Nickelony.Samples.Wpf;

/// <summary>
/// Reads the name or the children of a <see cref="SampleGroup"/> for a binding, because a WPF binding reads public
/// properties only and the members of the group are internal.
/// </summary>
/// <param name="read">Reads the value that the binding shows from a group.</param>
internal sealed class SampleGroupConverter(Func<SampleGroup, object> read) : IValueConverter
{
	/// <summary>Reads the name of the group.</summary>
	internal static SampleGroupConverter Name { get; } = new(static group => group.Name);

	/// <summary>Reads the models and groups of the group.</summary>
	internal static SampleGroupConverter Children { get; } = new(static group => group.Children);

	public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is SampleGroup group ? read(group) : null;

	public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
