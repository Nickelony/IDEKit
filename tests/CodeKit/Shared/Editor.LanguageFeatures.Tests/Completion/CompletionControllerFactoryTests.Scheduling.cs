#if AVALONIAEDIT
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIAEDIT

public sealed partial class CompletionControllerFactoryTests
{
	[TestMethod]
	public void Dismiss_CancelsScheduledRequest()
	{
		var provider = new ScriptedCompletionProvider();

		CompletionSession session = CreateController(CreateEditor(), provider: provider);
		CompletionController controller = session.Controller;

		try
		{
			controller.ScheduleRequest();
			Assert.IsTrue(controller.CurrentPresentation.IsRequestScheduled);

			// A window close cancels pending completion work, including a request that has not fired yet.
			session.Completion.Dismiss();

			Assert.IsFalse(controller.CurrentPresentation.IsRequestScheduled);

			DispatcherTestHelpers.PumpFrames(TimeSpan.FromMilliseconds(50.0));

			Assert.IsEmpty(provider.Requests);
		}
		finally
		{
			session.Dispose();
		}
	}
}
