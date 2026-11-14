#if AVALONIAQUICKPICK
using Avalonia.Controls;
using Nickelony.Toolkit.Theming.Avalonia;
#else
using System.Windows.Controls;
using Nickelony.Toolkit.Theming.Wpf;
#endif // AVALONIAQUICKPICK

#if AVALONIAQUICKPICK

namespace Nickelony.Toolkit.QuickPick.Avalonia;

#else

namespace Nickelony.Toolkit.QuickPick.Wpf;

#endif // AVALONIAQUICKPICK

/// <summary>
/// The frame, the input, the placeholder, the busy bar and the list of a quick pick, as a lookless control that a presenter shows in a popup.
/// </summary>
/// <remarks>
/// <para>
/// The default template names these parts: <c>PART_Input</c> (a text box), <c>PART_Placeholder</c> (a text block),
/// <c>PART_BusyBar</c> (a progress bar) and <c>PART_List</c> (a list box). A template that lacks a part leaves its behavior off, and one that lacks
/// <c>PART_Input</c> or <c>PART_List</c> also logs one warning for the type and the part, because the box cannot work without them.
/// </para>
/// <para>
/// The states are properties: WPF templates trigger on <see cref="IsBusy"/>, <see cref="HasRows"/> and <see cref="HasText"/>, and Avalonia themes
/// select the pseudo-classes <c>:busy</c>, <c>:has-rows</c> and <c>:has-text</c>.
/// </para>
/// <para>
/// A look is a key of <see cref="QuickPickResourceKeys"/> or a property of this control. The template of a row is <see cref="ItemTemplate"/>,
/// which receives a <see cref="QuickPickRowModel"/>, and the highlighted text of a row is drawn by the <c>HighlightRuns</c> attached property.
/// </para>
/// </remarks>
public sealed partial class QuickPickBox
{
	internal const string InputPartName = "PART_Input";
	internal const string PlaceholderPartName = "PART_Placeholder";
	internal const string BusyBarPartName = "PART_BusyBar";
	internal const string ListPartName = "PART_List";

	private TextBox? _input;
	private TextBlock? _placeholder;
	private ProgressBar? _busyBar;
	private ListBox? _list;

	/// <summary>The input the user types into, or <see langword="null"/> while the template lacks it.</summary>
	internal TextBox? Input => _input;

	/// <summary>The text that hints at the mode while the input is empty, or <see langword="null"/> while the template lacks it.</summary>
	internal TextBlock? PlaceholderPart => _placeholder;

	/// <summary>The bar that shows a slow query, or <see langword="null"/> while the template lacks it.</summary>
	internal ProgressBar? BusyBar => _busyBar;

	/// <summary>The list of rows, or <see langword="null"/> while the template lacks it.</summary>
	internal ListBox? List => _list;

	/// <summary>Makes a row the active one and scrolls it into view; a negative index clears the selection.</summary>
	/// <param name="index">The index of the row in <see cref="Rows"/>.</param>
	internal void SetActiveRow(int index)
	{
		if (_list is null)
			return;

		_list.SelectedIndex = index;

		if (index >= 0)
			QuickPickSeam.ScrollIntoView(_list, index);
	}

	private static bool IsPositive(int value) => value > 0;

	private static bool IsFinitePositive(double value) => double.IsFinite(value) && value > 0.0;

	private static bool IsFiniteNonNegative(double value) => double.IsFinite(value) && value >= 0.0;

	private void AttachParts(TextBox? input, TextBlock? placeholder, ProgressBar? busyBar, ListBox? list)
	{
		if (_input is not null)
			UnsubscribeInputText(_input);

		_input = input;
		_placeholder = placeholder;
		_busyBar = busyBar;
		_list = list;

		if (input is null)
			MissingTemplateReporter.ReportMissingPart(this, InputPartName);

		if (list is null)
			MissingTemplateReporter.ReportMissingPart(this, ListPartName);

		if (_input is not null)
			SubscribeInputText(_input);

		UpdateListHeight();
		UpdateHasText();
	}

	// The list holds the rows that fit, and the box scrolls the rest, so its height follows the number of visible rows and the height of one.
	private void UpdateListHeight()
	{
		if (_list is not null)
			_list.MaxHeight = MaxVisibleRows * RowHeight;
	}

	private void UpdateHasText() => SetHasText(!string.IsNullOrEmpty(_input?.Text));

	private void UpdateHasRows() => SetHasRows(Rows is { Count: > 0 });
}
