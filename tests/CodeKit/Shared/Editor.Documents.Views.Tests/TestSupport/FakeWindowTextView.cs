using Nickelony.CodeKit.Documents.Views;
using Nickelony.Toolkit.AsyncCoordination.Threading;
#if AVALONIA

namespace Nickelony.CodeKit.Documents.Views.Avalonia.Tests;

#else

namespace Nickelony.CodeKit.Documents.Views.Wpf.Tests;

#endif // AVALONIA

/// <summary>A text view with no editor that belongs to a dispatcher of its own, as a view in another window does.</summary>
internal sealed class FakeWindowTextView(string viewId, IUiDispatcher dispatcher) : DocumentTextViewBase(viewId, dispatcher, publishDebounceDelay: null)
{
	private string _text = string.Empty;

	protected override bool IsReadOnly { get; set; }

	/// <summary>Changes the text as a user does, on the thread of the view.</summary>
	internal void Type(string text)
	{
		_text = text;
		HandleTextChanged();
	}

	protected override string ReadText() => _text;

	protected override void ReplaceText(string text) => _text = text;
}
