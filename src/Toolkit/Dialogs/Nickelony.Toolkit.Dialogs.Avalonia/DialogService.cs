using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;

namespace Nickelony.Toolkit.Dialogs.Avalonia;

public sealed partial class DialogService
{
	/// <inheritdoc/>
	/// <exception cref="InvalidOperationException">The application has no window or top level to show the picker over.</exception>
	public async Task<PickerResult> PickOpenFilesAsync(INotifyPropertyChanged? owner, OpenFilePickerOptions? options = null)
	{
		options ??= OpenFilePickerOptions.Default;

		IStorageProvider storage = FindStorage(owner);

		IReadOnlyList<IStorageFile> files = await storage
			.OpenFilePickerAsync(CreateOpenOptions(options, await FindFolderAsync(storage, options.InitialFolderPath).ConfigureAwait(true)))
			.ConfigureAwait(true);

		return ToResult(files);
	}

	/// <inheritdoc/>
	/// <exception cref="InvalidOperationException">The application has no window or top level to show the picker over.</exception>
	public async Task<PickerResult> PickSaveFileAsync(INotifyPropertyChanged? owner, SaveFilePickerOptions? options = null)
	{
		options ??= SaveFilePickerOptions.Default;

		IStorageProvider storage = FindStorage(owner);

		IStorageFile? file = await storage
			.SaveFilePickerAsync(CreateSaveOptions(options, await FindFolderAsync(storage, options.InitialFolderPath).ConfigureAwait(true)))
			.ConfigureAwait(true);

		return ToResult(file is null ? [] : [file]);
	}

	/// <inheritdoc/>
	/// <exception cref="InvalidOperationException">The application has no window or top level to show the picker over.</exception>
	public async Task<PickerResult> PickFolderAsync(INotifyPropertyChanged? owner, FolderPickerOptions? options = null)
	{
		options ??= FolderPickerOptions.Default;

		IStorageProvider storage = FindStorage(owner);

		IReadOnlyList<IStorageFolder> folders = await storage
			.OpenFolderPickerAsync(CreateFolderOptions(options, await FindFolderAsync(storage, options.InitialFolderPath).ConfigureAwait(true)))
			.ConfigureAwait(true);

		return ToResult(folders);
	}

	/// <summary>Builds the options of the Avalonia picker that opens files, over the folder it starts in.</summary>
	internal static FilePickerOpenOptions CreateOpenOptions(OpenFilePickerOptions options, IStorageFolder? startFolder) =>
		new()
		{
			Title = options.Title,
			AllowMultiple = options.AllowMultiple,
			SuggestedStartLocation = startFolder,
			SuggestedFileName = options.InitialFileName,
			FileTypeFilter = ToFileTypes(options.Filters),
		};

	/// <summary>Builds the options of the Avalonia picker that names a file to write, over the folder it starts in.</summary>
	internal static FilePickerSaveOptions CreateSaveOptions(SaveFilePickerOptions options, IStorageFolder? startFolder) =>
		new()
		{
			Title = options.Title,
			SuggestedStartLocation = startFolder,
			SuggestedFileName = options.InitialFileName,
			DefaultExtension = options.DefaultExtension?.TrimStart('.'),
			ShowOverwritePrompt = options.OverwritePrompt,
			FileTypeChoices = ToFileTypes(options.Filters),
		};

	/// <summary>Builds the options of the Avalonia picker that selects folders, over the folder it starts in.</summary>
	internal static FolderPickerOpenOptions CreateFolderOptions(FolderPickerOptions options, IStorageFolder? startFolder) =>
		new()
		{
			Title = options.Title,
			AllowMultiple = options.AllowMultiple,
			SuggestedStartLocation = startFolder,
		};

	/// <summary>
	/// Maps the file types to those of Avalonia, which writes the pattern that selects every file as <c>*</c>, and returns
	/// <see langword="null"/> for none, which lets the picker list every file.
	/// </summary>
	internal static IReadOnlyList<FilePickerFileType>? ToFileTypes(IReadOnlyList<FilePickerFilter> filters)
	{
		if (filters.Count == 0)
			return null;

		return
		[
			.. filters.Select(filter => new FilePickerFileType(filter.Name)
			{
				Patterns = [.. filter.Patterns.Select(pattern => pattern == "*.*" ? "*" : pattern)],
			}),
		];
	}

	private static PickerResult ToResult(IEnumerable<IStorageItem> items)
	{
		string[] paths = [.. items.Select(item => item.TryGetLocalPath()).OfType<string>()];

		return paths.Length == 0 ? PickerResult.Canceled : new PickerResult(paths);
	}

	private static async Task<IStorageFolder?> FindFolderAsync(IStorageProvider storage, string? folderPath) =>
		string.IsNullOrEmpty(folderPath) ? null : await storage.TryGetFolderFromPathAsync(folderPath).ConfigureAwait(true);

	private IStorageProvider FindStorage(INotifyPropertyChanged? owner)
	{
		TopLevel? topLevel = ResolveOwner(owner) ?? FindActiveTopLevel();

		return topLevel?.StorageProvider ?? throw new InvalidOperationException("The application has no window to show the picker over.");
	}

	private static TopLevel? FindActiveTopLevel()
	{
		switch (Application.Current?.ApplicationLifetime)
		{
			case IClassicDesktopStyleApplicationLifetime desktop:
				return desktop.Windows.FirstOrDefault(window => window.IsActive) ?? desktop.MainWindow;

			case ISingleViewApplicationLifetime { MainView: { } view }:
				return TopLevel.GetTopLevel(view);

			default:
				return null;
		}
	}
}
