using System.Collections.ObjectModel;
using System.Collections.Specialized;
#if AVALONIA
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using AvaloniaEdit;
using AvaloniaEdit.Editing;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;
using EngineElement = Avalonia.Controls.Control;

namespace Nickelony.CodeKit.Editor.Avalonia.Gutter;

#else
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.Toolkit.AsyncCoordination.Wpf;
using EngineElement = System.Windows.UIElement;

namespace Nickelony.CodeKit.Editor.Wpf.Gutter;

#endif // AVALONIA

/// <summary>
/// Holds the gutter of one editor in the shape of its <see cref="EditorGutterOptions"/>,
/// and keeps it there while the engine and the host change the list.
/// </summary>
/// <remarks>
/// The list of margins is an <c>ObservableCollection</c>
/// that refuses a change made inside its own change event once two handlers are subscribed, which the text area
/// of the editor and this controller are. The controller therefore reshapes the list on the dispatcher after the event,
/// and ignores the events its own changes raise.
/// </remarks>
internal sealed class GutterController : IDisposable
{
	private readonly TextEditor _editor;
	private readonly TextArea _textArea;
	private readonly EditorGutterOptions _options;
	private readonly UiDispatcher _dispatcher;
	private readonly Border? _spacer;

	private bool _isReshaping;
	private bool _isReshapePending;
	private bool _isDisposed;
	private bool _hasRemovedSeparator;

	/// <param name="editor">The editor whose gutter is held.</param>
	/// <param name="options">The spacing of the gutter.</param>
	internal GutterController(TextEditor editor, EditorGutterOptions options)
	{
		_editor = editor;
		_textArea = editor.TextArea;
		_options = options;
		_dispatcher = UiDispatcher.From(editor.Dispatcher);

		if (options.TextPadding > 0.0)
			_spacer = new Border { Width = options.TextPadding };

		Reshape();

		_textArea.LeftMargins.CollectionChanged += HandleMarginsChanged;
	}

	/// <summary>
	/// Puts the margins of the engine back: the plain line number margin, the dotted line that was removed,
	/// and no spacer.
	/// </summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;
		_textArea.LeftMargins.CollectionChanged -= HandleMarginsChanged;

		var margins = _textArea.LeftMargins;

		if (_spacer is not null)
			margins.Remove(_spacer);

		int numbersIndex = margins.ToList().FindIndex(margin => margin is ActiveLineNumberMargin);

		if (numbersIndex < 0)
			return;

		margins[numbersIndex] = GutterSeam.CreatePlainLineNumbers(_editor);

		if (_hasRemovedSeparator && !margins.Any(DottedLineMargin.IsDottedLineMargin))
			margins.Insert(numbersIndex + 1, GutterSeam.CreateSeparator(_editor));
	}

	private void HandleMarginsChanged(object? sender, NotifyCollectionChangedEventArgs e)
	{
		if (_isReshaping || _isReshapePending || _isDisposed)
			return;

		_isReshapePending = true;
		_dispatcher.Post(ReshapeAfterEvent);
	}

	private void ReshapeAfterEvent()
	{
		_isReshapePending = false;

		if (!_isDisposed)
			Reshape();
	}

	// One pass that makes the list right whatever the engine or the host did to it, so the same code serves the first call and every later change.
	private void Reshape()
	{
		var margins = _textArea.LeftMargins;

		_isReshaping = true;

		try
		{
			for (int index = 0; index < margins.Count; index++)
			{
				if (margins[index] is LineNumberMargin and not ActiveLineNumberMargin)
					margins[index] = CreateLineNumbers();
			}

			if (!_options.KeepSeparator)
				RemoveSeparators(margins);

			KeepSpacerLast(margins);
		}
		finally
		{
			_isReshaping = false;
		}
	}

	private void RemoveSeparators(ObservableCollection<EngineElement> margins)
	{
		for (int index = margins.Count - 1; index >= 0; index--)
		{
			if (!DottedLineMargin.IsDottedLineMargin(margins[index]))
				continue;

			margins.RemoveAt(index);
			_hasRemovedSeparator = true;
		}
	}

	private void KeepSpacerLast(ObservableCollection<EngineElement> margins)
	{
		if (_spacer is null)
			return;

		int index = margins.IndexOf(_spacer);

		if (index >= 0 && index == margins.Count - 1)
			return;

		if (index >= 0)
			margins.RemoveAt(index);

		margins.Add(_spacer);
	}

	private ActiveLineNumberMargin CreateLineNumbers()
	{
		var numbers = new ActiveLineNumberMargin(_textArea)
		{
			Margin = new Thickness(left: _options.LineNumberLeftPadding, top: 0.0, right: _options.LineNumberRightPadding, bottom: 0.0),
		};

		AutomationProperties.SetName(numbers, _options.LineNumbersAutomationName);

		GutterSeam.BindLineNumbersForeground(numbers, _editor);

		return numbers;
	}
}
