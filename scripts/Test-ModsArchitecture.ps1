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

Assert-Contains -Path 'ModService/Program.cs' -Text 'using Centrum.Mods.Contracts;' -Description 'contrat partagé référencé par le service'
Assert-Contains -Path 'ModService/Program.cs' -Text 'JsonSerializer.Deserialize<ModServiceRequest>' -Description 'DTO partagé utilisé par le service'
Assert-Contains -Path 'ModService/Program.cs' -Text 'new ModServiceResponse(' -Description 'réponse partagée utilisée par le service'
Assert-Contains -Path 'ModService/Program.cs' -Text 'SupportsProtocolVersion(' -Description 'version IPC vérifiée côté service'
Assert-NotContains -Path 'ModService/Program.cs' -Text 'private sealed record ServiceRequest(' -Description 'aucun DTO de requête dupliqué'
Assert-NotContains -Path 'ModService/Program.cs' -Text 'private sealed record ServiceResponse(' -Description 'aucun DTO de réponse dupliqué'

Assert-Contains -Path 'ModService/Program.cs' -Text 'CreateNamedPipe(' -Description 'canal natif créé avec sa sécurité'
Assert-Contains -Path 'ModService/Program.cs' -Text 'fileFlagFirstPipeInstance' -Description 'première instance protégée'
Assert-Contains -Path 'ModService/Program.cs' -Text 'pipeRejectRemoteClients' -Description 'clients distants refusés'
Assert-Contains -Path 'ModService/Program.cs' -Text 'IsTrustedAgentProcess(' -Description 'identité de l’agent contrôlée'
Assert-Contains -Path 'ModService/Program.cs' -Text 'MaximumConcurrentClients' -Description 'quota de clients appliqué'
Assert-Contains -Path 'ModService/Program.cs' -Text 'MaximumMessageCharacters' -Description 'taille maximale des messages appliquée'
Assert-Contains -Path 'ModService/Program.cs' -Text 'MaximumRequestsPerConnection' -Description 'quota de messages par connexion'
Assert-Contains -Path 'ModService/Program.cs' -Text 'TaskCompletionSource<bool> ready' -Description 'démarrage SCM conditionné à la disponibilité IPC'
Assert-Contains -Path 'ModService/Program.cs' -Text 'private static void Log(' -Description 'journalisation du service disponible'
Assert-Contains -Path 'ModService/Program.cs' -Text '1_048_576' -Description 'rotation des journaux bornée'

Assert-Contains -Path 'Mods/ModServiceClient.cs' -Text 'IsTrustedServiceServer(pipe)' -Description 'identité du service contrôlée par l’application'
Assert-Contains -Path 'Mods/ModServiceClient.cs' -Text 'SupportsProtocolVersion(' -Description 'version IPC vérifiée par l’application'
Assert-Contains -Path 'ModAgent/Program.cs' -Text 'IsTrustedServiceServer(pipe)' -Description 'identité du service contrôlée par l’agent'
Assert-Contains -Path 'ModAgent/Program.cs' -Text 'SupportsProtocolVersion(' -Description 'version IPC vérifiée par l’agent'
Assert-Contains -Path 'Centrum.csproj' -Text 'PublishModsComponents' -Description 'publication des composants Mods dans le package principal'
Assert-Contains -Path 'Centrum.csproj' -Text '''Mods'', ''Service''' -Description 'chemin de publication du service'
Assert-Contains -Path 'Centrum.csproj' -Text '''Mods'', ''Agent''' -Description 'chemin de publication de l’agent'
Assert-Contains -Path 'Mods/ModCatalog.cs' -Text 'IReadOnlyList<ModManifest> All' -Description 'catalogue central unique'
Assert-Contains -Path 'MainWindow.xaml.cs' -Text 'foreach (ModManifest manifest in manifests)' -Description 'interface générée depuis le catalogue central'
Assert-Contains -Path 'MainWindow.xaml' -Text 'x:Name="ModsCatalogList"' -Description 'conteneur du catalogue dynamique'
Assert-Contains -Path 'Mods/ModServiceInstaller.cs' -Text 'FromBase64String(' -Description 'chemins décodés sans injection de littéraux PowerShell'
Assert-Contains -Path 'Mods/ModServiceInstaller.cs' -Text 'S-1-5-19:(OI)(CI)M' -Description 'journal accessible en écriture au compte du service'

Assert-Contains -Path 'Program.cs' -Text 'SetCurrentProcessExplicitAppUserModelID("Ulai12.CENTRUM")' -Description 'identité Windows stable de l’application'
Assert-Contains -Path 'MainWindow.xaml.cs' -Text 'RunRegistryValueName = "CENTRUM"' -Description 'nom canonique en majuscules dans les applications de démarrage'
Assert-Contains -Path 'MainWindow.xaml.cs' -Text 'NormalizeStartupRegistrationName(key)' -Description 'migration de l’ancienne valeur de démarrage'
Assert-Contains -Path 'MainWindow.xaml.cs' -Text 'GetTrayTooltip(bool autoEnabled) => "CENTRUM"' -Description 'libellé stable de la zone de notification'
Assert-Contains -Path 'MainWindow.xaml.cs' -Text 'if (_trayIconAdded) return;' -Description 'une seule inscription de l’icône par instance'
Assert-Contains -Path 'App.xaml.cs' -Text 'CheckForUpdatesAfterStartupAsync()' -Description 'vérification réseau différée après le démarrage'

Write-Host 'Mods architecture invariants: all checks passed.'
