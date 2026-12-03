using System.ComponentModel;
using System.Windows;
using Microsoft.Win32;
using Nickelony.Toolkit.Modal.Wpf;

namespace Nickelony.Toolkit.Dialogs.Wpf;

public sealed partial class DialogService
{
	/// <summary>
	/// Shows a view model as a modal dialog in a window over its owner and blocks the caller until the dialog ends, for a call
	/// site that cannot await.
	/// </summary>
	/// <typeparam name="TResult">The type of the result of the dialog.</typeparam>
	/// <param name="owner">The view model that opens the dialog, or <see langword="null"/> for the active window.</param>
	/// <param name="dialog">The view model of the dialog, which the located view shows.</param>
	/// <param name="options">
	/// How the dialog shows, or <see langword="null"/> for the options of the service, which are
	/// <see cref="DialogOptions.Default"/> unless the host chose others.
	/// </param>
	/// <returns>
	/// The result that <paramref name="dialog"/> asked to close with, or its
	/// <see cref="IDialogViewModel{TResult}.DismissedResult"/> when the dialog ended another way.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="dialog"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// The options select the overlay presentation, the view model has a dialog open already, or no view is registered for it.
	/// </exception>
	/// <remarks>
	/// The window opens as a modal dialog, so the call runs a nested message loop on the thread of the caller, as
	/// <see cref="Window.ShowDialog"/> does, and the view model is told through <see cref="IDialogViewModel.OnClosed"/> before the
	/// call returns. An overlay returns at once and cannot block, so only a window shows here. Prefer
	/// <see cref="ShowDialogAsync{TResult}"/>, which blocks nothing and shows in either presentation.
	/// </remarks>
	public TResult ShowDialog<TResult>(INotifyPropertyChanged? owner, IDialogViewModel<TResult> dialog, DialogOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(dialog);

		ShowContext<TResult> prepared = Prepare(owner, dialog, options, isModal: true);
		TResult result;

		try
		{
			result = ModalPresenter.Show(ResolveOwner(owner), prepared.Content, prepared.Session, dialog.Title, prepared.Modal);
		}
		catch
		{
			prepared.Release(notify: false);
			throw;
		}

		prepared.Release(notify: true);

		return result;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The Windows dialog runs its own loop on the thread of the caller, as <see cref="OpenFileDialog"/> does, and the
	/// returned task is complete when the call returns.
	/// </remarks>
	public Task<PickerResult> PickOpenFilesAsync(INotifyPropertyChanged? owner, OpenFilePickerOptions? options = null)
	{
		OpenFileDialog dialog = CreateOpenDialog(options ?? OpenFilePickerOptions.Default);

		bool? accepted = ResolveOwner(owner) is { } window ? dialog.ShowDialog(window) : dialog.ShowDialog();

		return Task.FromResult(accepted == true ? new PickerResult(dialog.FileNames) : PickerResult.Canceled);
	}

	/// <inheritdoc/>
	/// <remarks>The Windows dialog runs its own loop, as <see cref="PickOpenFilesAsync"/> says.</remarks>
	public Task<PickerResult> PickSaveFileAsync(INotifyPropertyChanged? owner, SaveFilePickerOptions? options = null)
	{
		SaveFileDialog dialog = CreateSaveDialog(options ?? SaveFilePickerOptions.Default);

		bool? accepted = ResolveOwner(owner) is { } window ? dialog.ShowDialog(window) : dialog.ShowDialog();

		return Task.FromResult(accepted == true ? new PickerResult([dialog.FileName]) : PickerResult.Canceled);
	}

	/// <inheritdoc/>
	/// <remarks>The Windows dialog runs its own loop, as <see cref="PickOpenFilesAsync"/> says.</remarks>
	public Task<PickerResult> PickFolderAsync(INotifyPropertyChanged? owner, FolderPickerOptions? options = null)
	{
		OpenFolderDialog dialog = CreateFolderDialog(options ?? FolderPickerOptions.Default);

		bool? accepted = ResolveOwner(owner) is { } window ? dialog.ShowDialog(window) : dialog.ShowDialog();

		return Task.FromResult(accepted == true ? new PickerResult(dialog.FolderNames) : PickerResult.Canceled);
	}

	/// <summary>Builds the Windows dialog that opens files from the options, which the call then shows.</summary>
	internal static OpenFileDialog CreateOpenDialog(OpenFilePickerOptions options)
	{
		var dialog = new OpenFileDialog
		{
			Title = options.Title ?? string.Empty,
			InitialDirectory = options.InitialFolderPath ?? string.Empty,
			FileName = options.InitialFileName ?? string.Empty,
			Multiselect = options.AllowMultiple,
			CheckFileExists = options.CheckFileExists,
		};

		if (options.Filters.Count > 0)
			dialog.Filter = ToNativeFilter(options.Filters);

		return dialog;
	}

	/// <summary>Builds the Windows dialog that names a file to write from the options, which the call then shows.</summary>
	internal static SaveFileDialog CreateSaveDialog(SaveFilePickerOptions options)
	{
		var dialog = new SaveFileDialog
		{
			Title = options.Title ?? string.Empty,
			InitialDirectory = options.InitialFolderPath ?? string.Empty,
			FileName = options.InitialFileName ?? string.Empty,
			OverwritePrompt = options.OverwritePrompt,
		};

		if (options.Filters.Count > 0)
			dialog.Filter = ToNativeFilter(options.Filters);

		if (!string.IsNullOrEmpty(options.DefaultExtension))
		{
			dialog.DefaultExt = options.DefaultExtension.TrimStart('.');
			dialog.AddExtension = true;
		}

		return dialog;
	}

	/// <summary>Builds the Windows dialog that selects folders from the options, which the call then shows.</summary>
	internal static OpenFolderDialog CreateFolderDialog(FolderPickerOptions options) =>
		new()
		{
			Title = options.Title ?? string.Empty,
			InitialDirectory = options.InitialFolderPath ?? string.Empty,
			Multiselect = options.AllowMultiple,
		};

	private static string ToNativeFilter(IReadOnlyList<FilePickerFilter> filters) =>
		string.Join('|', filters.Select(filter => filter.ToNativeFilter()));
}
