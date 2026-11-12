using System.Collections.Concurrent;
using Avalonia.Controls.Primitives;
using Avalonia.Logging;

namespace Nickelony.Toolkit.Theming.Avalonia;

/// <summary>Logs a warning for a lookless control that was attached with no template, which is how a missing theme include shows.</summary>
/// <remarks>
/// An Avalonia control gets its template from a theme that the host includes, and a control without one lays out at full size
/// and draws nothing. The warning goes to the Avalonia logger under the control area and names the theme to include.
/// </remarks>
public static class MissingTemplateReporter
{
	private static readonly ConcurrentDictionary<Type, bool> s_reported = new();

	/// <summary>
	/// Logs one warning for the type of the control when it has no template, and nothing for a later control of the same type or a control
	/// that has a template.
	/// </summary>
	/// <param name="control">The control that is being attached to a visual root.</param>
	/// <param name="includeUri">The <c>avares://</c> address of the theme that a host includes to give the control its template.</param>
	/// <exception cref="ArgumentNullException"><paramref name="control"/> or <paramref name="includeUri"/> is <see langword="null"/>.</exception>
	public static void ReportIfMissing(TemplatedControl control, Uri includeUri)
	{
		ArgumentNullException.ThrowIfNull(control);
		ArgumentNullException.ThrowIfNull(includeUri);

		if (control.Template is not null)
			return;

		Type type = control.GetType();

		if (!s_reported.TryAdd(type, true))
			return;

		Logger
			.TryGet(LogEventLevel.Warning, LogArea.Control)
			?.Log(
				source: control,
				messageTemplate: "The control {ControlType} has no template. Add the theme {IncludeUri} to the styles of the application, so the control has a look.",
				propertyValue0: type.Name,
				propertyValue1: includeUri
			);
	}
}
