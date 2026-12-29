$ErrorActionPreference = "Stop"

function Assert-Contains([string]$Path, [string]$Text, [string]$Description) {
    $content = Get-Content -LiteralPath $Path -Raw
    if (-not $content.Contains($Text, [StringComparison]::Ordinal)) {
        throw "Invariant Mods absent : $Description ($Path)"
    }
}

function Assert-NotContains([string]$Path, [string]$Text, [string]$Description) {
    $content = Get-Content -LiteralPath $Path -Raw
    if ($content.Contains($Text, [StringComparison]::Ordinal)) {
        throw "Invariant Mods viole : $Description ($Path)"
    }
}

$checks = @(
    @{ Kind = "Contains"; Path = "ModService/Program.cs"; Text = "using Centrum.Mods.Contracts;"; Description = "contrat partage du service" },
    @{ Kind = "Contains"; Path = "ModService/Program.cs"; Text = "JsonSerializer.Deserialize<ModServiceRequest>"; Description = "DTO partage du service" },
    @{ Kind = "Contains"; Path = "ModService/Program.cs"; Text = "new ModServiceResponse("; Description = "reponse partagee du service" },
    @{ Kind = "Contains"; Path = "ModService/Program.cs"; Text = "SupportsProtocolVersion("; Description = "version IPC verifiee cote service" },
    @{ Kind = "NotContains"; Path = "ModService/Program.cs"; Text = "private sealed record ServiceRequest("; Description = "absence de DTO de requete duplique" },
    @{ Kind = "NotContains"; Path = "ModService/Program.cs"; Text = "private sealed record ServiceResponse("; Description = "absence de DTO de reponse duplique" },
    @{ Kind = "Contains"; Path = "ModService/Program.cs"; Text = "CreateNamedPipe("; Description = "canal natif securise" },
    @{ Kind = "Contains"; Path = "ModService/Program.cs"; Text = "fileFlagFirstPipeInstance"; Description = "premiere instance protegee" },
    @{ Kind = "Contains"; Path = "ModService/Program.cs"; Text = "pipeRejectRemoteClients"; Description = "clients distants refuses" },
    @{ Kind = "Contains"; Path = "ModService/Program.cs"; Text = "IsTrustedAgentProcess("; Description = "identite de agent controlee" },
    @{ Kind = "Contains"; Path = "ModService/Program.cs"; Text = "private static readonly ConcurrentDictionary<int, Task> ClientTasks"; Description = "handlers IPC suivis pendant leur cycle de vie" },
    @{ Kind = "Contains"; Path = "ModService/Program.cs"; Text = "TrackClient(pipe, cancellationToken)"; Description = "chaque client IPC est enregistré" },
    @{ Kind = "Contains"; Path = "ModService/Program.cs"; Text = "DrainClientTasks(TimeSpan.FromSeconds(5))"; Description = "arrêt attend la fermeture des clients IPC" },
    @{ Kind = "Contains"; Path = "ModService/Program.cs"; Text = "MaximumConcurrentClients"; Description = "quota de clients applique" },
    @{ Kind = "Contains"; Path = "ModService/Program.cs"; Text = "MaximumMessageCharacters"; Description = "taille maximale des messages" },
    @{ Kind = "Contains"; Path = "ModService/Program.cs"; Text = "MaximumRequestsPerConnection"; Description = "quota de requetes par connexion" },
    @{ Kind = "Contains"; Path = "ModService/Program.cs"; Text = "TaskCompletionSource<bool> ready"; Description = "demarrage SCM apres disponibilite IPC" },
    @{ Kind = "Contains"; Path = "ModService/Program.cs"; Text = "private static void Log("; Description = "journalisation du service" },
    @{ Kind = "Contains"; Path = "ModService/Program.cs"; Text = "1_048_576"; Description = "rotation des journaux bornee" },
    @{ Kind = "Contains"; Path = "Mods/ModServiceClient.cs"; Text = "IsTrustedServiceServer(pipe)"; Description = "identite du service controlee par application" },
    @{ Kind = "Contains"; Path = "Mods/ModServiceClient.cs"; Text = "SupportsProtocolVersion("; Description = "version IPC verifiee par application" },
    @{ Kind = "Contains"; Path = "ModAgent/Program.cs"; Text = "IsTrustedServiceServer(pipe)"; Description = "identite du service controlee par agent" },
    @{ Kind = "Contains"; Path = "ModAgent/Program.cs"; Text = "SupportsProtocolVersion("; Description = "version IPC verifiee par agent" },
    @{ Kind = "Contains"; Path = "Centrum.csproj"; Text = "PublishModsComponents"; Description = "publication des composants Mods" },
    @{ Kind = "Contains"; Path = "Centrum.csproj"; Text = "'Mods', 'Service'"; Description = "chemin de publication du service" },
    @{ Kind = "Contains"; Path = "Centrum.csproj"; Text = "'Mods', 'Agent'"; Description = "chemin de publication de agent" },
    @{ Kind = "Contains"; Path = "native/Centrum.ModCore/Cargo.toml"; Text = 'name = "centrum-mod-core"'; Description = "crate Rust du moteur Mods" },
    @{ Kind = "Contains"; Path = "native/Centrum.ModCore/src/lib.rs"; Text = "validate_manifest_json"; Description = "validation native des manifestes" },
    @{ Kind = "Contains"; Path = "native/Centrum.ModCore/src/lib.rs"; Text = "MissingNativeTargets"; Description = "mods natifs avec cibles explicites" },
    @{ Kind = "Contains"; Path = "native/Centrum.ModCore/src/lib.rs"; Text = "catch_unwind"; Description = "frontiere FFI protegee contre les paniques" },
    @{ Kind = "Contains"; Path = "native/Centrum.ModCore/src/lib.rs"; Text = "centrum_mod_core_abi_version"; Description = "version ABI Rust exposée" },
    @{ Kind = "Contains"; Path = "native/Centrum.ModCore/src/lib.rs"; Text = "centrum_mod_install_package"; Description = "API FFI d'installation ZIP" },
    @{ Kind = "Contains"; Path = "native/Centrum.ModCore/src/package.rs"; Text = "ffi_installs_verified_package_from_utf8_paths"; Description = "test du contrat FFI d'installation" },
    @{ Kind = "Contains"; Path = "Mods/ModCoreBridge.cs"; Text = "centrum_mod_install_package"; Description = "pont C# raccordé à l'installation Rust" },
    @{ Kind = "Contains"; Path = "Mods/ModCoreBridge.cs"; Text = "LocalApplicationData"; Description = "installation dans le profil utilisateur" },
    @{ Kind = "Contains"; Path = "Mods/ModCoreBridge.cs"; Text = "Marshal.FreeCoTaskMem(archiveBuffer)"; Description = "buffer chemin archive libéré" },
    @{ Kind = "Contains"; Path = "Mods/ModCoreBridge.cs"; Text = "DescribeInstallError"; Description = "erreurs installation traduites" },
    @{ Kind = "Contains"; Path = "native/Centrum.ModCore/Cargo.toml"; Text = 'sha2 = "0.10"'; Description = "calcul SHA-256 réel" },
    @{ Kind = "Contains"; Path = "native/Centrum.ModCore/Cargo.toml"; Text = 'zip = { version = "2.4"'; Description = "lecture des archives ZIP" },
    @{ Kind = "Contains"; Path = "native/Centrum.ModCore/src/lib.rs"; Text = "pub use package::{install_package"; Description = "API d'installation exposée au cœur Rust" },
    @{ Kind = "Contains"; Path = "native/Centrum.ModCore/src/package.rs"; Text = "ZipArchive::new"; Description = "inspection des archives ZIP" },
    @{ Kind = "Contains"; Path = "native/Centrum.ModCore/src/package.rs"; Text = "Sha256::new()"; Description = "empreintes calculées sur les fichiers extraits" },
    @{ Kind = "Contains"; Path = "native/Centrum.ModCore/src/package.rs"; Text = "entry.is_symlink()"; Description = "liens symboliques refusés" },
    @{ Kind = "Contains"; Path = "native/Centrum.ModCore/src/package.rs"; Text = "MAX_TOTAL_BYTES"; Description = "limite globale anti-archive décompressée excessive" },
    @{ Kind = "Contains"; Path = "native/Centrum.ModCore/src/package.rs"; Text = "fs::rename(&staging, &target)"; Description = "publication atomique du package préparé" },
    @{ Kind = "Contains"; Path = "native/Centrum.ModCore/src/package.rs"; Text = "rejects_payload_with_mismatched_sha256"; Description = "test d'intégrité du package" },
    @{ Kind = "Contains"; Path = "native/Centrum.ModCore/src/package.rs"; Text = "replaces_previous_install_only_after_new_package_is_verified"; Description = "test de remplacement transactionnel" },
    @{ Kind = "Contains"; Path = "Mods/ModCoreBridge.cs"; Text = "NativeLibrary.Load(libraryPath)"; Description = "chargement explicite de la DLL Rust" },
    @{ Kind = "Contains"; Path = "Mods/ModCoreBridge.cs"; Text = "AppContext.BaseDirectory"; Description = "DLL recherchée dans le package applicatif" },
    @{ Kind = "Contains"; Path = "Mods/ModCoreBridge.cs"; Text = "ExpectedAbiVersion"; Description = "compatibilité ABI vérifiée" },
    @{ Kind = "Contains"; Path = "Mods/ModCoreBridge.cs"; Text = "Marshal.FreeHGlobal(buffer)"; Description = "mémoire du buffer libérée" },
    @{ Kind = "NotContains"; Path = "ModService/Program.cs"; Text = "ModCoreBridge"; Description = "aucun chargement de ModCore dans le service privilégié" },
    @{ Kind = "Contains"; Path = ".github/workflows/build.yml"; Text = "cargo test --manifest-path native/Centrum.ModCore/Cargo.toml"; Description = "tests Rust dans la CI" },
    @{ Kind = "Contains"; Path = ".github/workflows/build.yml"; Text = "centrum_mod_core.dll"; Description = "bibliotheque Rust embarquee dans le package de validation" },
    @{ Kind = "Contains"; Path = "Mods/ModCatalog.cs"; Text = "IReadOnlyList<ModManifest> All"; Description = "catalogue central unique" },
    @{ Kind = "Contains"; Path = "MainWindow.xaml.cs"; Text = "ModManifest manifest = items[index]"; Description = "interface generee depuis le catalogue trie et filtre" },
    @{ Kind = "Contains"; Path = "MainWindow.xaml"; Text = 'x:Name="ModsCatalogList"'; Description = "conteneur du catalogue dynamique" },
    @{ Kind = "Contains"; Path = "MainWindow.xaml"; Text = "<NavigationViewItem.InfoBadge>"; Description = "badge natif de navigation adapte au mode compact" },
    @{ Kind = "Contains"; Path = "MainWindow.xaml"; Text = 'x:Name="CenteredCountInfoBadge"'; Description = "badge numerique natif sur Parametres" },
    @{ Kind = "Contains"; Path = "MainWindow.xaml.cs"; Text = "CenteredCountInfoBadge.Value = centered;"; Description = "compteur de session relie au badge natif" },
    @{ Kind = "Contains"; Path = "MainWindow.xaml.cs"; Text = "int columnCount = availableWidth >= 860 ? 2 : 1;"; Description = "grille du catalogue adaptee a la largeur" },
    @{ Kind = "Contains"; Path = "MainWindow.xaml.cs"; Text = "await ShowThemedDialogAsync(dialog)"; Description = "boites de dialogue natives harmonisees avec le theme" },
    @{ Kind = "Contains"; Path = "MainWindow.xaml.cs"; Text = "await ShowThemedDialogAsync(updateDialog)"; Description = "centre de mise a jour harmonise avec le theme" },
    @{ Kind = "Contains"; Path = "Mods/ModServiceInstaller.cs"; Text = "FromBase64String("; Description = "decodage des chemins sans injection PowerShell" },
    @{ Kind = "Contains"; Path = "Mods/ModServiceInstaller.cs"; Text = "Get-SafeRelativePath"; Description = "copie du service compatible Windows PowerShell 5.1" },
    @{ Kind = "Contains"; Path = "Mods/ModServiceInstaller.cs"; Text = "initialServiceStartType"; Description = "capture du mode de démarrage SCM avant transaction" },
    @{ Kind = "Contains"; Path = "Mods/ModServiceInstaller.cs"; Text = "initialServicePath"; Description = "capture du chemin binaire SCM avant transaction" },
    @{ Kind = "Contains"; Path = "Mods/ModServiceInstaller.cs"; Text = "New-ItemProperty"; Description = "restauration du type DWORD DelayedAutoStart dans le registre" },
    @{ Kind = "Contains"; Path = "Mods/ModServiceInstaller.cs"; Text = "Rollback restored original SCM binary path"; Description = "restauration des paramètres SCM au rollback" },
    @{ Kind = "Contains"; Path = "Mods/ModServiceInstaller.cs"; Text = "ROLLBACK INCOMPLETE"; Description = "code distinct si le rollback ne peut pas tout restaurer" },
    @{ Kind = "Contains"; Path = "Mods/ModServiceInstaller.cs"; Text = "Rollback could not restore Paused state"; Description = "vérification du retour à l'état SCM en pause" },
    @{ Kind = "Contains"; Path = "Mods/ModServiceInstaller.cs"; Text = "Rollback could not confirm deletion of newly-created service"; Description = "confirmation de suppression du service créé pendant transaction" },
    @{ Kind = "Contains"; Path = "Mods/ModServiceInstaller.cs"; Text = "StopCurrentInstallAgent(TimeSpan.FromSeconds(5))"; Description = "arrêt agent borné avant callback Velopack" },
    @{ Kind = "Contains"; Path = "Mods/ModServiceInstaller.cs"; Text = "RequestUninstallAsync()"; Description = "auto-suppression du service via IPC dans le callback Velopack" },
    @{ Kind = "Contains"; Path = "Mods/ModServiceInstaller.cs"; Text = "IsOwnedServicePayload(serviceDirectory"; Description = "propriété vérifiée avant tout démarrage de récupération" },
    @{ Kind = "Contains"; Path = "Mods/ModServiceInstaller.cs"; Text = "TryEnsureServiceRunning(TimeSpan.FromSeconds(4)"; Description = "démarrage conditionnel avec délai strict" },
    @{ Kind = "Contains"; Path = "Mods/ModServiceInstaller.cs"; Text = "ServiceQueryStatus | ServiceStart"; Description = "droits SCM limités à lecture d'état et démarrage" },
    @{ Kind = "Contains"; Path = "Mods/ModServiceInstaller.cs"; Text = 'ownerStartAce = "(A;;RP;;;$installOwnerSid)"'; Description = "droit SCM START limité au SID propriétaire" },
    @{ Kind = "Contains"; Path = "Mods/ModServiceInstaller.cs"; Text = "UNINSTALL_INCOMPLETE"; Description = "échec de nettoyage explicitement journalisé" },
    @{ Kind = "Contains"; Path = "Mods/ModServiceInstaller.cs"; Text = "ContainsReparsePoint(serviceDirectory)"; Description = "refus de suppression récursive si un reparse point est présent" },
    @{ Kind = "Contains"; Path = "Mods/ModServiceInstaller.cs"; Text = "DeleteSubdirectoriesAndFiles"; Description = "ACL de suppression sans droit d’écriture du propriétaire" },
    @{ Kind = "Contains"; Path = "ModService/Program.cs"; Text = "IsAuthorizedUninstallClient(pipe"; Description = "SID du propriétaire vérifié par impersonation du canal" },
    @{ Kind = "Contains"; Path = "ModService/Program.cs"; Text = "TryMarkServiceForDeletion"; Description = "auto-suppression de l’entrée SCM par le service" },
    @{ Kind = "Contains"; Path = "ModService/Program.cs"; Text = "OpenService(manager, ServiceName, 0x00010000)"; Description = "droit SCM DELETE uniquement" },
    @{ Kind = "Contains"; Path = "Mods/ModServiceClient.cs"; Text = "service.uninstall"; Description = "commande IPC d’auto-suppression" },
    @{ Kind = "Contains"; Path = "Mods/ModServiceClient.cs"; Text = "ConnectToServicePipeAsync(timeout.Token)"; Description = "reconnexion IPC bornée après démarrage du service" },
    @{ Kind = "Contains"; Path = "Mods/ModServiceClient.cs"; Text = "totalTimeoutMilliseconds = 5500"; Description = "budget de reconnexion IPC inférieur au timeout global" },
    @{ Kind = "NotContains"; Path = "Mods/ModServiceInstaller.cs"; Text = "[IO.Path]::GetRelativePath("; Description = "aucune API .NET moderne indisponible dans Windows PowerShell 5.1" },
    @{ Kind = "Contains"; Path = "Mods/ModServiceInstaller.cs"; Text = "StringComparison]::OrdinalIgnoreCase"; Description = "vérification canonique du chemin source avant copie" },
    @{ Kind = "Contains"; Path = "Mods/ModServiceInstaller.cs"; Text = "S-1-5-19:(OI)(CI)M"; Description = "droits du compte de service sur les journaux" },
    @{ Kind = "Contains"; Path = "Program.cs"; Text = 'SetCurrentProcessExplicitAppUserModelID("Ulai12.CENTRUM")'; Description = "identite Windows stable" },
    @{ Kind = "Contains"; Path = "MainWindow.xaml.cs"; Text = 'RunRegistryValueName = "CENTRUM"'; Description = "nom canonique des applications de demarrage" },
    @{ Kind = "Contains"; Path = "MainWindow.xaml.cs"; Text = "NormalizeStartupRegistrationName(key)"; Description = "migration de ancienne valeur de demarrage" },
    @{ Kind = "Contains"; Path = "MainWindow.xaml.cs"; Text = 'GetTrayTooltip(bool autoEnabled) => "CENTRUM"'; Description = "libelle stable de la zone de notification" },
    @{ Kind = "Contains"; Path = "MainWindow.xaml.cs"; Text = "if (_trayIconAdded) return;"; Description = "inscription unique de icone" },

    @{ Kind = "Contains"; Path = "MainWindow.xaml"; Text = 'x:Name="ModCoreStatusText"'; Description = "état ModCore visible dans la page Mods" },
    @{ Kind = "Contains"; Path = "MainWindow.xaml"; Text = 'x:Name="ModPackageInstallButton"'; Description = "commande import package ZIP visible" },
    @{ Kind = "Contains"; Path = "MainWindow.xaml"; Text = 'x:Name="InstalledModsList"'; Description = "liste des packages installés" },
    @{ Kind = "Contains"; Path = "MainWindow.xaml.cs"; Text = "InstallModPackage_Click"; Description = "import ZIP relié au gestionnaire" },
    @{ Kind = "Contains"; Path = "MainWindow.xaml.cs"; Text = "ModCoreBridge.InstallPackage(file.Path)"; Description = "appel réel du pont Rust depuis l'interface" },
    @{ Kind = "Contains"; Path = "MainWindow.xaml.cs"; Text = "RefreshInstalledMods()"; Description = "rafraîchissement des packages installés" },
    @{ Kind = "Contains"; Path = "MainWindow.xaml.cs"; Text = "FileAttributes.ReparsePoint"; Description = "dossiers installés reparse ignorés à l'affichage" },
    @{ Kind = "Contains"; Path = "MainWindow.xaml.cs"; Text = "ModCoreBridge.IsAvailable"; Description = "interface connectée au pont Rust" },
    @{ Kind = "Contains"; Path = "Mods/ModLifecycleStore.cs"; Text = "public static void SetEnabled"; Description = "état activé/désactivé persistant" },
    @{ Kind = "Contains"; Path = "Mods/ModToolRunner.cs"; Text = "public static IReadOnlyList<ModToolAction> LoadActions"; Description = "runner declaratif des packages Tool" },
    @{ Kind = "Contains"; Path = "Mods/ModToolRunner.cs"; Text = "SHA256.HashData(actionBytes)"; Description = "point d'entrée recontrole avant interprétation" },
    @{ Kind = "Contains"; Path = "Mods/ModToolRunner.cs"; Text = '"show_message"'; Description = "liste blanche des actions Tool" },
    @{ Kind = "Contains"; Path = "ModToolRunner.Tests/Centrum.ModToolRunner.Tests.csproj"; Text = "net11.0"; Description = "projet de tests du runner Tool" },
    @{ Kind = "Contains"; Path = "Centrum.csproj"; Text = 'Compile Remove="ModToolRunner.Tests/**/*.cs"'; Description = "sources de test exclues de l'application WinUI" },
    @{ Kind = "Contains"; Path = "ModToolRunner.Tests/Program.cs"; Text = "TestTamperedActionRejected"; Description = "test de l'intégrité du point d'entrée Tool" },
    @{ Kind = "Contains"; Path = "ModToolRunner.Tests/Program.cs"; Text = "TestUnknownActionRejected"; Description = "test de refus des actions non autorisées" },
    @{ Kind = "Contains"; Path = ".github/workflows/build.yml"; Text = "dotnet run --project ModToolRunner.Tests/Centrum.ModToolRunner.Tests.csproj -c Release"; Description = "tests du runner Tool dans la CI" },
    @{ Kind = "Contains"; Path = "Mods/ModToolRunner.cs"; Text = "EnsureEntryPointPathHasNoReparsePoints"; Description = "chemin Tool sans reparse points" },
    @{ Kind = "Contains"; Path = "MainWindow.xaml.cs"; Text = "ModToolRunner.LoadActions(installRoot, id)"; Description = "execution declarative reliee a la page Mods" },
    @{ Kind = "Contains"; Path = "MainWindow.xaml.cs"; Text = 'Content = "Exécuter"'; Description = "commande d'execution visible pour les Tools autorises" },
    @{ Kind = "Contains"; Path = "samples/Mods/CENTRUM.DiagnosticSample/payload/diagnostic.json"; Text = '"show_message"'; Description = "mod de diagnostic avec action declarative" },
    @{ Kind = "Contains"; Path = "Mods/ModLifecycleStore.cs"; Text = "File.Move(temporaryPath, path, true)"; Description = "écriture atomique de l'état local" },
    @{ Kind = "Contains"; Path = "Mods/ModLifecycleStore.cs"; Text = "EnsurePackageTreeHasNoReparsePoints"; Description = "contrôle des reparse points avant retrait" },
    @{ Kind = "Contains"; Path = "Mods/ModLifecycleStore.cs"; Text = "Directory.Move(packagePath, destination)"; Description = "retrait non destructif vers la quarantaine" },
    @{ Kind = "Contains"; Path = "MainWindow.xaml.cs"; Text = "RemoveInstalledModAsync"; Description = "commande de retrait reliée à l'interface" },
    @{ Kind = "Contains"; Path = "MainWindow.xaml.cs"; Text = "ModLifecycleStore.SetEnabled(id, !isEnabled)"; Description = "commande d'état reliée à la persistance" },
    @{ Kind = "Contains"; Path = "MainWindow.xaml"; Text = "Les mods Tool sont interprétés par un moteur déclaratif limité à l’affichage de messages."; Description = "modèle Tool limité et expliqué dans l’interface" },
    @{ Kind = "Contains"; Path = "App.xaml.cs"; Text = "CheckForUpdatesAfterStartupAsync()"; Description = "verification reseau differee" }
)

foreach ($check in $checks) {
    if ($check.Kind -eq "NotContains") {
        Assert-NotContains -Path $check.Path -Text $check.Text -Description $check.Description
    }
    else {
        Assert-Contains -Path $check.Path -Text $check.Text -Description $check.Description
    }
}

Write-Host "Mods architecture invariants: all checks passed."


$uninstallSource = Get-Content "Mods/ModServiceInstaller.cs" -Raw
$uninstallMethod = [regex]::Match($uninstallSource, 'public static void UninstallBeforeApplicationRemoval\(\).*?\n    }', [System.Text.RegularExpressions.RegexOptions]::Singleline)
if (-not $uninstallMethod.Success) { throw "Le callback Velopack de désinstallation est introuvable." }
if ($uninstallMethod.Value -match 'Verb\s*=\s*"runas"|RunElevatedScript|RunUninstallCleanupScript') {
    throw "Le callback Velopack ne doit ni demander UAC ni lancer un script externe."
}
if ($uninstallMethod.Value -notmatch 'RequestUninstallAsync\(\)' -or $uninstallMethod.Value -notmatch 'WaitForServiceRemoval') {
    throw "Le callback doit utiliser le protocole d'auto-suppression et attendre l'arrêt du service."
}
Write-Host "Velopack uninstall callback: self-cleanup IPC non interactif vérifié."
