using System.ComponentModel;
using Microsoft.Win32;

namespace Nickelony.Toolkit.Dialogs.Wpf;

public sealed partial class DialogService
{
	/// <inheritdoc/>
	/// <remarks>
	/// The Windows dialog runs its own loop on the thread of the caller, as <see cref="OpenFileDialog"/> does, and the
	/// returned task is complete when the call returns.
	/// </remarks>
	public Task<PickerResult> PickOpenFilesAsync(INotifyPropertyChanged? owner, OpenFilePickerOptions? options = null)
	{
		OpenFileDialog dialog = CreateOpenDialog(options ?? OpenFilePickerOptions.Default);

		bool? accepted = FindOwner(owner) is { } window ? dialog.ShowDialog(window) : dialog.ShowDialog();

		return Task.FromResult(accepted == true ? new PickerResult(dialog.FileNames) : PickerResult.Canceled);
	}

	/// <inheritdoc/>
	/// <remarks>The Windows dialog runs its own loop, as <see cref="PickOpenFilesAsync"/> says.</remarks>
	public Task<PickerResult> PickSaveFileAsync(INotifyPropertyChanged? owner, SaveFilePickerOptions? options = null)
	{
		SaveFileDialog dialog = CreateSaveDialog(options ?? SaveFilePickerOptions.Default);

		bool? accepted = FindOwner(owner) is { } window ? dialog.ShowDialog(window) : dialog.ShowDialog();

		return Task.FromResult(accepted == true ? new PickerResult([dialog.FileName]) : PickerResult.Canceled);
	}

	/// <inheritdoc/>
	/// <remarks>The Windows dialog runs its own loop, as <see cref="PickOpenFilesAsync"/> says.</remarks>
	public Task<PickerResult> PickFolderAsync(INotifyPropertyChanged? owner, FolderPickerOptions? options = null)
	{
		OpenFolderDialog dialog = CreateFolderDialog(options ?? FolderPickerOptions.Default);

		bool? accepted = FindOwner(owner) is { } window ? dialog.ShowDialog(window) : dialog.ShowDialog();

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
