using Nickelony.CodeKit.LanguageFeatures.Editing;

namespace Nickelony.Samples;

/// <summary>
/// Applies the workspace edit that a code action or a language server produced to the documents it names, open or not.
/// </summary>
internal sealed class SampleEditApplier
{
	private readonly SampleDocuments _documents;
	private readonly SampleStatusBar _statusBar;

	/// <param name="documents">The store that changes the documents.</param>
	/// <param name="statusBar">Receives how many documents changed.</param>
	internal SampleEditApplier(SampleDocuments documents, SampleStatusBar statusBar)
	{
		_documents = documents;
		_statusBar = statusBar;
	}

	/// <summary>
	/// The question that an edit with a change annotation that needs confirmation asks the user,
	/// which accepts until a window sets it.
	/// </summary>
	internal Func<IReadOnlyList<ChangeAnnotationGroup>, CancellationToken, Task<bool>> ConfirmAnnotatedEditAsync
	{
		get => _documents.ConfirmAnnotatedEditAsync;
		set => _documents.ConfirmAnnotatedEditAsync = value;
	}

	/// <summary>Applies the edit, reports how many documents changed, and answers whether the edit was applied.</summary>
	/// <remarks>
	/// The sample refuses an edit whose confirmation the user declined, so it answers <see langword="false"/>, says so in the status
	/// bar, and changes nothing. Any other failure of the store is an exception.
	/// </remarks>
	internal async Task<bool> ApplyAsync(WorkspaceEdit edit)
	{
		int changed;

		try
		{
			changed = await _documents.ApplyEditAsync(edit);
		}
		catch (SampleEditDeclinedException exception)
		{
			_statusBar.Report($"The edit was not applied: {exception.Message}");
			return false;
		}

		_statusBar.Report($"The action changed {changed} document(s)");

		return true;
	}
}
