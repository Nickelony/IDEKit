using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Markdown.Tests;

[TestClass]
public sealed class MarkdownLinkActivatorTests
{
	[TestMethod]
	public void TryOpenLink_AShortTargetThatFailsToOpen_IsLoggedWhole()
	{
		var logger = new RecordingLogger();
		var options = new MarkdownRenderOptions { TryOpenLinkFallback = _ => throw new InvalidOperationException("opener failure"), Logger = logger };

		Assert.IsFalse(MarkdownLinkActivator.TryOpenLink(new Uri("https://example.com/docs"), options));

		RecordingLogger.LogEntry entry = logger.Entries.Single();

		Assert.AreEqual(2001, entry.EventId.Id);
		Assert.AreEqual(LogLevel.Warning, entry.Level);
		Assert.Contains("'https://example.com/docs'", entry.Message);
		Assert.DoesNotContain("[cut:", entry.Message);
	}

	[TestMethod]
	public void TryOpenLink_ATargetPastTheLoggedBound_IsLoggedCutWithANote()
	{
		var logger = new RecordingLogger();
		var options = new MarkdownRenderOptions { TryOpenLink = _ => throw new InvalidOperationException("opener failure"), Logger = logger };

		string target = "https://example.com/" + new string('a', 10 * TextTruncator.MaxLoggedCharacters);

		Assert.IsFalse(MarkdownLinkActivator.TryOpenLink(new Uri(target), options));

		string message = logger.Entries.Single().Message;

		Assert.StartsWith("Opening link 'https://example.com/aaaa", message);
		Assert.Contains($"[cut: {target.Length} characters]", message);
		Assert.IsLessThan(TextTruncator.MaxLoggedCharacters + 200, message.Length);
	}
}
