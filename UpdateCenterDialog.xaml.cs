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
        string targetVersion,
        string packageVersion,
        ElementTheme requestedTheme = ElementTheme.Default)
    {
        InitializeComponent();
        RequestedTheme = requestedTheme;
        ApplyDialogTheme(requestedTheme == ElementTheme.Default ? ActualTheme : requestedTheme);
        ActualThemeChanged += (_, _) => ApplyDialogTheme(ActualTheme);

        _manager = manager;
        _update = update;

        CurrentVersionText.Text = currentVersion;
        TargetVersionText.Text = targetVersion;
        PackageVersionText.Text = $"Package GitHub / Velopack : {packageVersion}";

        Closing += (_, args) =>
        {
            // Évite de fermer la fenêtre pendant une écriture de package en cours.
            if (_downloadInProgress)
                args.Cancel = true;
        };

        PrimaryButtonClick += OnPrimaryButtonClick;
    }

    private void ApplyDialogTheme(ElementTheme theme)
    {
        bool dark = theme == ElementTheme.Dark;
        Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(
            dark ? Windows.UI.Color.FromArgb(255, 27, 32, 42) : Windows.UI.Color.FromArgb(255, 250, 252, 255));
        Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(
            dark ? Windows.UI.Color.FromArgb(255, 243, 245, 248) : Windows.UI.Color.FromArgb(255, 27, 36, 48));
        BorderBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(
            dark ? Windows.UI.Color.FromArgb(255, 72, 84, 102) : Windows.UI.Color.FromArgb(255, 214, 223, 234));
        BorderThickness = new Thickness(1);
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
        PrimaryButtonText = "Téléchargement…";
        DownloadProgressBar.Visibility = Visibility.Visible;
        DownloadProgressBar.IsIndeterminate = true;
        ProgressStatusText.Text = "Téléchargement de la mise à jour";
        ProgressDetailText.Text = "Récupération et vérification des fichiers de CENTRUM.";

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
                        ? "Vérification et préparation des fichiers…"
                        : "Téléchargement sécurisé des fichiers de mise à jour…";
                });
            });

            _downloaded = true;
            DownloadProgressBar.IsIndeterminate = false;
            DownloadProgressBar.Value = 100;
            ProgressPercentText.Text = "100 %";
            ProgressStatusText.Text = "Téléchargement terminé";
            ProgressDetailText.Text = "La mise à jour est prête. Confirme pour redémarrer CENTRUM et l’installer.";
            PrimaryButtonText = "Redémarrer et installer";
            CloseButtonText = "Plus tard";
        }
        catch (Exception exception)
        {
            ProgressStatusText.Text = "Le téléchargement a échoué";
            ProgressDetailText.Text = $"Vérifie ta connexion puis réessaie. Détail : {exception.Message}";
            PrimaryButtonText = "Réessayer";
            CloseButtonText = "Fermer";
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
