using Microsoft.Extensions.Logging;

namespace Nickelony.CodeKit.Markdown;

/// <summary>
/// Reports a caught Markdown render failure through the rendering options' logger, so a plain-text fallback
/// stays observable.
/// </summary>
internal static partial class MarkdownRenderFailureReporter
{
	[LoggerMessage(
		EventId = 2000,
		EventName = "MarkdownRenderFailed",
		Level = LogLevel.Warning,
		Message = "Markdown rendering failed; showing plain text instead."
	)]
	private static partial void LogRenderFailed(ILogger logger, Exception? exception);

	[LoggerMessage(
		EventId = 2003,
		EventName = "MarkdownBlockRenderFailed",
		Level = LogLevel.Warning,
		Message = "Rendering the Markdown block {Block} failed; showing its source as plain text instead."
	)]
	private static partial void LogBlockRenderFailed(ILogger logger, Exception? exception, string block);

	/// <summary>Reports a caught render failure when a logger is configured.</summary>
	/// <param name="exception">The failure to report.</param>
	/// <param name="options">The rendering options that carry the logger.</param>
	internal static void ReportFailure(Exception exception, MarkdownRenderOptions options)
	{
		if (options.Logger is { } logger)
			LogRenderFailed(logger, exception);
	}

	/// <summary>Reports a caught failure of one block when a logger is configured.</summary>
	/// <param name="exception">The failure to report.</param>
	/// <param name="block">The name of the kind of block that failed.</param>
	/// <param name="options">The rendering options that carry the logger.</param>
	internal static void ReportBlockFailure(Exception exception, string block, MarkdownRenderOptions options)
	{
		if (options.Logger is { } logger)
			LogBlockRenderFailed(logger, exception, block);
	}
}
