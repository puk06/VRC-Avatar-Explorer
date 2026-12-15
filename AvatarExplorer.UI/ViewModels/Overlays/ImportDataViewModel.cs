using System.Reactive.Linq;
using Avalonia.Controls.Notifications;
using AvatarExplorer.Core.Extensions;
using AvatarExplorer.Core.Localization;
using AvatarExplorer.Core.Models.External;
using AvatarExplorer.Core.Services.IO;
using AvatarExplorer.UI.Interfaces;
using AvatarExplorer.UI.Localization;
using AvatarExplorer.UI.Services;
using AvatarExplorer.UI.Services.System;
using AvatarExplorer.UI.Services.Utilities;
using ErrorOr;
using ReactiveUI;
using ReactiveUI.SourceGenerators;

namespace AvatarExplorer.UI.ViewModels.Overlays;

public partial class ImportDataViewModel : ViewModelBase, IInitializable, IClosableViewModel
{
    [Reactive] public partial bool IsVisible { get; set; }
    [Reactive] public partial int SelectedImportSourceIndex { get; set; }
    [Reactive] public partial string FolderPath { get; set; } = string.Empty;

    [Reactive] public partial bool ImportItems { get; set; } = true;
    [Reactive] public partial bool ImportThumbnails { get; set; } = true;
    [Reactive] public partial bool CanImportThumbnails { get; set; } = true;

    private List<(string LocKey, DataImportTypes Type)> ImportSourceOptions { get; } =
    [
        (Loc.ImportData.ImportSourceOptions.V1, DataImportTypes.V1),
        (Loc.ImportData.ImportSourceOptions.KonoAsset, DataImportTypes.KonoAsset),
        (Loc.ImportData.ImportSourceOptions.Folder, DataImportTypes.Folder)
    ];

    public List<string> ImportSourceNames => ImportSourceOptions.ConvertAll(o => Localizer.Instance[o.LocKey]);

    private DataImportTypes SelectedImportSource => ImportSourceNames.IsValidIndex(SelectedImportSourceIndex)
        ? ImportSourceOptions[SelectedImportSourceIndex].Type
        : DataImportTypes.None;

    public IReactiveCommand BrowseFolderCommand { get; }
    public IReactiveCommand ImportCommand { get; }
    public IReactiveCommand CloseCommand { get; }

    public ImportDataViewModel()
    {
        BrowseFolderCommand = ReactiveCommand.CreateFromTask(BrowseFolder);
        ImportCommand = ReactiveCommand.CreateFromTask(Import);
        CloseCommand = ReactiveCommand.Create(Close);

        InitializableRegistry.Register(0, this);
    }

    public async Task Initialize()
    {
        this.WhenAnyValue(x => x.SelectedImportSourceIndex)
            .Subscribe(_ =>
            {
                CanImportThumbnails = SelectedImportSource != DataImportTypes.Folder;
                if (SelectedImportSource == DataImportTypes.KonoAsset && TryGetKonoAssetFolderPath(out var path))
                {
                    FolderPath = path;
                }
                else
                {
                    FolderPath = string.Empty;
                }
            });

        Localizer.Instance.LanguageChanged += OnLanguageChanged;
        OnLanguageChanged();
    }

    private void OnLanguageChanged()
    {
        this.RaisePropertyChanged(nameof(ImportSourceNames));
    }

    public void Open()
    {
        SelectedImportSourceIndex = 0;
        FolderPath = string.Empty;
        IsVisible = true;
    }

    private async Task BrowseFolder()
    {
        var folders = await StorageService.OpenFolderDialog(
            Localizer.Instance[Loc.Dialog.SelectFolderPath],
            allowMultiple: false
        );
        if (folders == null || folders.Length == 0) return;

        FolderPath = folders[0];
    }

    private async Task Import()
    {
        if (string.IsNullOrEmpty(FolderPath)) return;

        var type = SelectedImportSource;
        if (ImportItems) type |= DataImportTypes.Items;
        if (ImportThumbnails) type |= DataImportTypes.Thumbnails;

        var copyAssetData = await InstanceRepository.MainWindow.ShowYesNoDialog(
            Localizer.Instance[Loc.Dialog.Confirmation.Default],
            Localizer.Instance[Loc.Dialog.Confirmation.CopyAssetData]
        );

        var request = new ImportRequest
        {
            ImportType = type,
            DataFolderPath = FolderPath,
            CopyAssetData = copyAssetData,
            ReportProgress = null
        };

        ErrorOr<Success>? result = null;
        await NotificationManager.ShowWithProgress(
            Localizer.Instance[Loc.Processing.Import.Title],
            async progress =>
            {
                request.ReportProgress = p =>
                {
                    progress.Report(Localizer.Instance.Get(p.Message, p.Percent.ToString()), p.Percent);
                    return Task.CompletedTask;
                };
                result = await InstanceRepository.ItemGroupService.Import(request);
            }
        );

        if (result?.IsError is false)
        {
            NotificationManager.Show(
                Localizer.Instance[Loc.Success.Default],
                Localizer.Instance[Loc.Success.Import],
                NotificationType.Success
            );
        }
        else
        {
            NotificationManager.Show(
                Localizer.Instance[Loc.Error.Default],
                Localizer.Instance[Loc.Error.ImportFailed],
                NotificationType.Error
            );
        }
    }

    private static bool TryGetKonoAssetFolderPath(out string path)
    {
        path = string.Empty;

        try
        {
            var appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var konoAssetFolderPath = Path.Combine(appDataPath, "dev.konoasset.app");
            var preferenceFilePath = Path.Combine(konoAssetFolderPath, "preference.json");

            if (!File.Exists(preferenceFilePath)) return false;

            var reader = new JsonPathReader(preferenceFilePath);
            var value = reader.Read();

            if (value?.TryGetPathValue<string>("data.dataDirPath", out var dataDirPath) == true && !string.IsNullOrEmpty(dataDirPath))
            {
                path = dataDirPath;
                return true;
            }

            return false;
        }
        catch
        {
            return false;
        }
    }

    private void Close() => IsVisible = false;
    public void OnCloseRequested() => Close();
}
