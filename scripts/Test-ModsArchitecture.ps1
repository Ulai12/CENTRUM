$ErrorActionPreference = 'Stop'

function Assert-Contains([string]$Path, [string]$Text, [string]$Description) {
    $content = Get-Content -LiteralPath $Path -Raw
    if (-not $content.Contains($Text, [StringComparison]::Ordinal)) {
        throw "Invariant Mods absent : $Description ($Path)"
    }
}

function Assert-NotContains([string]$Path, [string]$Text, [string]$Description) {
    $content = Get-Content -LiteralPath $Path -Raw
    if ($content.Contains($Text, [StringComparison]::Ordinal)) {
        throw "Invariant Mods violé : $Description ($Path)"
    }
}

Assert-Contains 'ModService/Program.cs' 'using Centrum.Mods.Contracts;' 'contrat partagé référencé par le service'
Assert-Contains 'ModService/Program.cs' 'JsonSerializer.Deserialize<ModServiceRequest>' 'DTO partagé utilisé par le service'
Assert-Contains 'ModService/Program.cs' 'new ModServiceResponse(' 'réponse partagée utilisée par le service'
Assert-Contains 'ModService/Program.cs' 'SupportsProtocolVersion(' 'version IPC vérifiée côté service'
Assert-NotContains 'ModService/Program.cs' 'private sealed record ServiceRequest(' 'aucun DTO de requête dupliqué'
Assert-NotContains 'ModService/Program.cs' 'private sealed record ServiceResponse(' 'aucun DTO de réponse dupliqué'

Assert-Contains 'ModService/Program.cs' 'CreateNamedPipe(' 'canal natif créé avec sa sécurité'
Assert-Contains 'ModService/Program.cs' 'fileFlagFirstPipeInstance' 'première instance protégée'
Assert-Contains 'ModService/Program.cs' 'pipeRejectRemoteClients' 'clients distants refusés'
Assert-Contains 'ModService/Program.cs' 'IsTrustedAgentProcess(' 'identité de l’agent contrôlée'
Assert-Contains 'ModService/Program.cs' 'MaximumConcurrentClients' 'quota de clients appliqué'
Assert-Contains 'ModService/Program.cs' 'MaximumMessageCharacters' 'taille maximale des messages appliquée'
Assert-Contains 'ModService/Program.cs' 'MaximumRequestsPerConnection' 'quota de messages par connexion'
Assert-Contains 'ModService/Program.cs' 'TaskCompletionSource<bool> ready' 'démarrage SCM conditionné à la disponibilité IPC'
Assert-Contains 'ModService/Program.cs' 'private static void Log(' 'journalisation du service disponible'
Assert-Contains 'ModService/Program.cs' '1_048_576' 'rotation des journaux bornée'

Assert-Contains 'Mods/ModServiceClient.cs' 'IsTrustedServiceServer(pipe)' 'identité du service contrôlée par l’application'
Assert-Contains 'Mods/ModServiceClient.cs' 'SupportsProtocolVersion(' 'version IPC vérifiée par l’application'
Assert-Contains 'ModAgent/Program.cs' 'IsTrustedServiceServer(pipe)' 'identité du service contrôlée par l’agent'
Assert-Contains 'ModAgent/Program.cs' 'SupportsProtocolVersion(' 'version IPC vérifiée par l’agent'
Assert-Contains 'Centrum.csproj' 'PublishModsComponents' 'publication des composants Mods dans le package principal'
Assert-Contains 'Centrum.csproj' "'Mods', 'Service'" 'chemin de publication du service'
Assert-Contains 'Centrum.csproj' "'Mods', 'Agent'" 'chemin de publication de l’agent'
Assert-Contains 'Mods/ModCatalog.cs' 'IReadOnlyList<ModManifest> All' 'catalogue central unique'
Assert-Contains 'MainWindow.xaml.cs' 'foreach (ModManifest manifest in manifests)' 'interface générée depuis le catalogue central'
Assert-Contains 'MainWindow.xaml' 'x:Name="ModsCatalogList"' 'conteneur du catalogue dynamique'
Assert-Contains 'Mods/ModServiceInstaller.cs' 'FromBase64String(' 'chemins décodés sans injection de littéraux PowerShell'
Assert-Contains 'Mods/ModServiceInstaller.cs' 'S-1-5-19:(OI)(CI)M' 'journal accessible en écriture au compte du service'

Assert-Contains 'Program.cs' 'SetCurrentProcessExplicitAppUserModelID("Ulai12.CENTRUM")' 'identité Windows stable de l’application'
Assert-Contains 'MainWindow.xaml.cs' 'RunRegistryValueName = "CENTRUM"' 'nom canonique en majuscules dans les applications de démarrage'
Assert-Contains 'MainWindow.xaml.cs' 'NormalizeStartupRegistrationName(key)' 'migration de l’ancienne valeur de démarrage'
Assert-Contains 'MainWindow.xaml.cs' 'GetTrayTooltip(bool autoEnabled) => "CENTRUM"' 'libellé stable de la zone de notification'
Assert-Contains 'MainWindow.xaml.cs' 'if (_trayIconAdded) return;' 'une seule inscription de l’icône par instance'
Assert-Contains 'App.xaml.cs' 'CheckForUpdatesAfterStartupAsync()' 'vérification réseau différée après le démarrage'

Write-Host 'Mods architecture invariants: all checks passed.'
