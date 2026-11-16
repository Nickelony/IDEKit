using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;

namespace Nickelony.CodeKit.Editor.Wpf.Themes;

/// <summary>
/// Gives the text of an editor the line height of its ratio, through a composite font family on its text area.
/// </summary>
/// <remarks>
/// The text formatter takes the height of a line from the line spacing of the font family,
/// and only a family without a name of its own accepts a line spacing. The text area therefore gets a composite
/// family whose single map targets the family of the editor, and the descendants of the text area, the text view
/// and the margins, inherit it, while <see cref="Control.FontFamily"/> of the editor stays what the host set.
/// </remarks>
internal static class LineHeightSeam
{
	// A binding observes the family of the editor without a handler on the editor, so the editor and this class hold no reference to each other.
	private static readonly DependencyProperty s_observedFontFamilyProperty = DependencyProperty.RegisterAttached(
		name: "ObservedFontFamily",
		propertyType: typeof(FontFamily),
		ownerType: typeof(LineHeightSeam),

		defaultMetadata: new PropertyMetadata(
			defaultValue: null,

			(element, _) =>
			{
				if (element is TextEditor editor)
					Refresh(editor, EditorSurface.GetLineHeightRatio(editor));
			}
		)
	);

	/// <summary>
	/// Applies the ratio to the editor, or gives the height back to the engine when the ratio is <c>0</c>.
	/// </summary>
	internal static void Apply(TextEditor editor, double ratio)
	{
		if (ratio > 0.0)
			editor.SetBinding(s_observedFontFamilyProperty, new Binding { Source = editor, Path = new PropertyPath(Control.FontFamilyProperty) });
		else
			BindingOperations.ClearBinding(editor, s_observedFontFamilyProperty);

		Refresh(editor, ratio);
	}

	private static void Refresh(TextEditor editor, double ratio)
	{
		FontFamily family = editor.FontFamily;

		// A family without a name is a composite that the host built with a line spacing of its own, and a family with a base address cannot be
		// named again from a composite, so both keep the height they give.
		if (ratio <= 0.0 || string.IsNullOrEmpty(family.Source) || family.BaseUri is not null || family.LineSpacing >= ratio)
		{
			editor.TextArea.ClearValue(TextElement.FontFamilyProperty);
			return;
		}

		var composite = new FontFamily { LineSpacing = ratio };

		composite.FamilyMaps.Add(new FontFamilyMap { Target = family.Source });

		// A composite family keeps the baseline of its font, which leaves the added height below the text; half of it moves above.
		composite.Baseline = family.Baseline + ((ratio - family.LineSpacing) / 2.0);

		editor.TextArea.SetValue(TextElement.FontFamilyProperty, composite);
	}
}
