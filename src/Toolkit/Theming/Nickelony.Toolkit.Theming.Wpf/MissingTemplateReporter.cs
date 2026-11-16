using System.Collections.Concurrent;
using System.Diagnostics;
using System.Windows.Controls;

namespace Nickelony.Toolkit.Theming.Wpf;

/// <summary>
/// Writes a trace warning for a template that lacks a part that a lookless control cannot work without.
/// </summary>
/// <remarks>
/// A WPF control gets its template from the <c>Generic.xaml</c> of its assembly, so a missing
/// part shows only after a host retemplates the control. The warning goes to the listeners of <see cref="Trace"/>,
/// which the debugger shows in its output window.
/// </remarks>
public static class MissingTemplateReporter
{
	private static readonly ConcurrentDictionary<(Type Type, string Part), bool> s_reportedParts = new();

	/// <summary>
	/// Writes one warning per type of control and part, when its template lacks a part the control cannot work without.
	/// </summary>
	/// <param name="control">The control whose template was applied.</param>
	/// <param name="partName">The <c>PART_</c> name that the template lacks.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="control"/> or <paramref name="partName"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A later control of the same type that lacks the same part writes nothing.
	/// </remarks>
	public static void ReportMissingPart(Control control, string partName)
	{
		ArgumentNullException.ThrowIfNull(control);
		ArgumentNullException.ThrowIfNull(partName);

		Type type = control.GetType();

		if (!s_reportedParts.TryAdd((type, partName), true))
			return;

		Trace.TraceWarning($"The template of the control {type.Name} has no part {partName}, which the control needs to work.");
	}
}
