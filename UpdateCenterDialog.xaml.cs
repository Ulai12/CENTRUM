using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Velopack;

namespace Centrum;

/// <summary>
/// Fenêtre dédiée au téléchargement et au suivi visuel des mises à jour.
/// </summary>
public sealed partial class UpdateCenterDialog : ContentDialog
{
    private readonly UpdateManager _manager;
    private readonly UpdateInfo _update;
    private bool _downloadInProgress;
    private bool _downloaded;

    public bool IsDownloaded => _downloaded;

    public UpdateCenterDialog(
        UpdateManager manager,
        UpdateInfo update,
        string currentVersion,
        string targetVersion)
    {
        InitializeComponent();
        Title = LocalizationService.Get(Title?.ToString() ?? string.Empty);
        PrimaryButtonText = LocalizationService.Get(PrimaryButtonText ?? string.Empty);
        CloseButtonText = LocalizationService.Get(CloseButtonText ?? string.Empty);
        LocalizationService.Apply(this);

        _manager = manager;
        _update = update;

        CurrentVersionText.Text = currentVersion;
        TargetVersionText.Text = targetVersion;

        Closing += (_, args) =>
        {
            // Évite de fermer la fenêtre pendant une écriture de package en cours.
            if (_downloadInProgress)
                args.Cancel = true;
        };

        PrimaryButtonClick += OnPrimaryButtonClick;
    }

    private async void OnPrimaryButtonClick(
        ContentDialog sender,
        ContentDialogButtonClickEventArgs args)
    {
        // Le deuxième clic confirme le redémarrage : le téléchargement est déjà terminé.
        if (_downloaded)
            return;

        args.Cancel = true;
        ContentDialogButtonClickDeferral deferral = args.GetDeferral();

        _downloadInProgress = true;
        IsPrimaryButtonEnabled = false;
        CloseButtonText = null;
        PrimaryButtonText = LocalizationService.Get("Téléchargement…");
        DownloadProgressBar.Visibility = Visibility.Visible;
        DownloadProgressBar.IsIndeterminate = true;
        ProgressStatusText.Text = LocalizationService.Get("Téléchargement de la mise à jour");
        ProgressDetailText.Text = LocalizationService.Get("Récupération et vérification des fichiers de CENTRUM.");

        try
        {
            await _manager.DownloadUpdatesAsync(_update, progress =>
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    int percentage = Math.Clamp(progress, 0, 100);
                    DownloadProgressBar.IsIndeterminate = false;
                    DownloadProgressBar.Value = percentage;
                    ProgressPercentText.Text = $"{percentage} %";
                    ProgressDetailText.Text = percentage >= 100
                        ? LocalizationService.Get("Vérification et préparation des fichiers…")
                        : LocalizationService.Get("Téléchargement sécurisé des fichiers de mise à jour…");
                });
            });

            _downloaded = true;
            DownloadProgressBar.IsIndeterminate = false;
            DownloadProgressBar.Value = 100;
            ProgressPercentText.Text = "100 %";
            ProgressStatusText.Text = LocalizationService.Get("Téléchargement terminé");
            ProgressDetailText.Text = LocalizationService.Get("La mise à jour est prête. Confirme pour redémarrer CENTRUM et l’installer.");
            PrimaryButtonText = LocalizationService.Get("Redémarrer et installer");
            CloseButtonText = LocalizationService.Get("Plus tard");
        }
        catch (Exception exception)
        {
            ProgressStatusText.Text = LocalizationService.Get("Le téléchargement a échoué");
            ProgressDetailText.Text = string.Format(LocalizationService.Get("Vérifie ta connexion puis réessaie. Détail : {0}"), exception.Message);
            PrimaryButtonText = LocalizationService.Get("Réessayer");
            CloseButtonText = LocalizationService.Get("Fermer");
            DownloadProgressBar.IsIndeterminate = false;
        }
        finally
        {
            _downloadInProgress = false;
            IsPrimaryButtonEnabled = true;
            deferral.Complete();
        }
    }
}
