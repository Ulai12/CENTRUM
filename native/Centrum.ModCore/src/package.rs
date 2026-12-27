//! Vérification et installation transactionnelle des packages Mods.
//! Aucun code du package n'est exécuté par ce module.

use super::{is_safe_relative_path, validate_manifest, ModManifest, ValidationError};
use sha2::{Digest, Sha256};
use std::collections::{HashMap, HashSet};
use std::fs::{self, File, OpenOptions};
use std::io::{Read, Write};
use std::path::{Path, PathBuf};
use std::sync::atomic::{AtomicU64, Ordering};
use zip::ZipArchive;

const MAX_MANIFEST_BYTES: u64 = 1_048_576;
const MAX_ARCHIVE_ENTRIES: usize = 4096;
const MAX_FILE_BYTES: u64 = 128 * 1024 * 1024;
const MAX_TOTAL_BYTES: u64 = 256 * 1024 * 1024;
static INSTALL_SEQUENCE: AtomicU64 = AtomicU64::new(1);

#[derive(Debug)]
pub enum PackageInstallError {
    Io(std::io::Error),
    InvalidArchive,
    InvalidManifest(ValidationError),
    UnsafeArchiveEntry,
    DuplicateArchiveEntry,
    UnexpectedArchiveFile,
    MissingArchiveFile,
    HashMismatch(String),
    SizeLimitExceeded,
    InvalidInstallTarget,
    TransactionFailed(String),
}

impl std::fmt::Display for PackageInstallError {
    fn fmt(&self, formatter: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        write!(formatter, "{self:?}")
    }
}

impl std::error::Error for PackageInstallError {}

impl From<std::io::Error> for PackageInstallError {
    fn from(error: std::io::Error) -> Self {
        Self::Io(error)
    }
}

fn map_zip_error(error: zip::result::ZipError) -> PackageInstallError {
    match error {
        zip::result::ZipError::Io(error) => PackageInstallError::Io(error),
        _ => PackageInstallError::InvalidArchive,
    }
}

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct InstallReceipt {
    pub id: String,
    pub name: String,
    pub version: String,
    pub install_path: PathBuf,
}

/// Lit le manifeste racine et vérifie sa structure avant toute écriture disque.
fn read_package_manifest(
    archive: &mut ZipArchive<File>,
) -> Result<(ModManifest, Vec<u8>), PackageInstallError> {
    if archive.len() == 0 || archive.len() > MAX_ARCHIVE_ENTRIES {
        return Err(PackageInstallError::SizeLimitExceeded);
    }

    let mut manifest_index = None;
    for index in 0..archive.len() {
        let entry = archive.by_index(index).map_err(map_zip_error)?;
        if entry.name() == "manifest.json" {
            if manifest_index.is_some() || entry.is_dir() || entry.is_symlink() {
                return Err(PackageInstallError::InvalidArchive);
            }
            manifest_index = Some(index);
        }
    }

    let index = manifest_index.ok_or(PackageInstallError::InvalidArchive)?;
    let entry = archive.by_index(index).map_err(map_zip_error)?;
    if entry.size() > MAX_MANIFEST_BYTES {
        return Err(PackageInstallError::SizeLimitExceeded);
    }

    let mut bytes = Vec::with_capacity(entry.size() as usize);
    entry
        .take(MAX_MANIFEST_BYTES + 1)
        .read_to_end(&mut bytes)?;
    if bytes.is_empty() || bytes.len() as u64 > MAX_MANIFEST_BYTES {
        return Err(PackageInstallError::SizeLimitExceeded);
    }

    let json = std::str::from_utf8(&bytes).map_err(|_| PackageInstallError::InvalidArchive)?;
    let manifest: ModManifest =
        serde_json::from_str(json).map_err(|_| PackageInstallError::InvalidArchive)?;
    validate_manifest(&manifest).map_err(PackageInstallError::InvalidManifest)?;

    if manifest.files.iter().any(|file| file.path.eq_ignore_ascii_case("manifest.json")) {
        return Err(PackageInstallError::UnsafeArchiveEntry);
    }

    Ok((manifest, bytes))
}

/// Extrait uniquement les fichiers déclarés et compare les SHA-256 calculés sur les octets écrits.
fn extract_and_verify(
    archive: &mut ZipArchive<File>,
    manifest: &ModManifest,
    manifest_bytes: &[u8],
    staging: &Path,
) -> Result<(), PackageInstallError> {
    let expected: HashMap<String, &str> = manifest
        .files
        .iter()
        .map(|file| (file.path.to_ascii_lowercase(), file.sha256.as_str()))
        .collect();
    let mut seen = HashSet::with_capacity(expected.len());
    let mut total_written = 0_u64;
    let mut buffer = [0_u8; 64 * 1024];

    for index in 0..archive.len() {
        let mut entry = archive.by_index(index).map_err(map_zip_error)?;
        let entry_name = entry.name().to_owned();

        if entry_name == "manifest.json" {
            continue;
        }

        if entry.is_symlink() {
            return Err(PackageInstallError::UnsafeArchiveEntry);
        }

        let is_directory = entry.is_dir();
        let relative_name = if is_directory {
            entry_name.strip_suffix('/').unwrap_or(&entry_name)
        } else {
            entry_name.as_str()
        };

        if !is_safe_relative_path(relative_name) {
            return Err(PackageInstallError::UnsafeArchiveEntry);
        }

        if is_directory {
            continue;
        }

        let key = relative_name.to_ascii_lowercase();
        let expected_hash = expected
            .get(&key)
            .ok_or(PackageInstallError::UnexpectedArchiveFile)?;
        if !seen.insert(key) {
            return Err(PackageInstallError::DuplicateArchiveEntry);
        }

        let declared_size = entry.size();
        if declared_size > MAX_FILE_BYTES
            || total_written.saturating_add(declared_size) > MAX_TOTAL_BYTES
        {
            return Err(PackageInstallError::SizeLimitExceeded);
        }

        let mut destination = staging.to_path_buf();
        for segment in relative_name.split('/') {
            destination.push(segment);
        }
        let parent = destination
            .parent()
            .ok_or(PackageInstallError::UnsafeArchiveEntry)?;
        fs::create_dir_all(parent)?;

        let mut output = OpenOptions::new()
            .write(true)
            .create_new(true)
            .open(&destination)?;
        let mut hasher = Sha256::new();
        let mut file_written = 0_u64;

        loop {
            let read = entry.read(&mut buffer)?;
            if read == 0 {
                break;
            }
            let read = read as u64;
            file_written = file_written.saturating_add(read);
            total_written = total_written.saturating_add(read);
            if file_written > MAX_FILE_BYTES || total_written > MAX_TOTAL_BYTES {
                return Err(PackageInstallError::SizeLimitExceeded);
            }

            let chunk = &buffer[..read as usize];
            hasher.update(chunk);
            output.write_all(chunk)?;
        }

        if file_written != declared_size {
            return Err(PackageInstallError::InvalidArchive);
        }

        let actual_hash = format!("{:x}", hasher.finalize());
        if !actual_hash.eq_ignore_ascii_case(expected_hash) {
            return Err(PackageInstallError::HashMismatch(relative_name.to_owned()));
        }
        output.sync_all()?;
    }

    if seen.len() != expected.len() {
        return Err(PackageInstallError::MissingArchiveFile);
    }

    let manifest_path = staging.join("manifest.json");
    let mut manifest_file = OpenOptions::new()
        .write(true)
        .create_new(true)
        .open(manifest_path)?;
    manifest_file.write_all(manifest_bytes)?;
    manifest_file.sync_all()?;
    Ok(())
}

fn ensure_managed_directory(path: &Path) -> Result<(), PackageInstallError> {
    fs::create_dir_all(path)?;
    let metadata = fs::symlink_metadata(path)?;
    if metadata.file_type().is_symlink() || !metadata.is_dir() {
        return Err(PackageInstallError::InvalidInstallTarget);
    }
    Ok(())
}

/// Installe un ZIP validé dans un dossier géré par CENTRUM.
/// Le remplacement se fait par renommage sur le même volume avec restauration de la version précédente.
pub fn install_package(
    archive_path: &Path,
    install_root: &Path,
) -> Result<InstallReceipt, PackageInstallError> {
    let archive_file = File::open(archive_path)?;
    let mut archive = ZipArchive::new(archive_file).map_err(map_zip_error)?;
    let (manifest, manifest_bytes) = read_package_manifest(&mut archive)?;

    fs::create_dir_all(install_root)?;
    let root = fs::canonicalize(install_root)?;
    let staging_root = root.join(".staging");
    let backup_root = root.join(".backup");
    ensure_managed_directory(&staging_root)?;
    ensure_managed_directory(&backup_root)?;

    let sequence = INSTALL_SEQUENCE.fetch_add(1, Ordering::Relaxed);
    let suffix = format!("{}-{sequence}", std::process::id());
    let staging = staging_root.join(format!("{}-{suffix}", manifest.id));
    let backup = backup_root.join(format!("{}-{suffix}", manifest.id));
    let target = root.join(&manifest.id);
    fs::create_dir(&staging)?;

    let result = (|| {
        extract_and_verify(&mut archive, &manifest, &manifest_bytes, &staging)?;

        let mut had_previous_install = false;
        match fs::symlink_metadata(&target) {
            Ok(metadata) => {
                if metadata.file_type().is_symlink() || !metadata.is_dir() {
                    return Err(PackageInstallError::InvalidInstallTarget);
                }
                fs::rename(&target, &backup)?;
                had_previous_install = true;
            }
            Err(error) if error.kind() == std::io::ErrorKind::NotFound => {}
            Err(error) => return Err(PackageInstallError::Io(error)),
        }

        if let Err(error) = fs::rename(&staging, &target) {
            if had_previous_install {
                if let Err(restore_error) = fs::rename(&backup, &target) {
                    return Err(PackageInstallError::TransactionFailed(format!(
                        "Installation échouée ({error}); restauration impossible ({restore_error}); sauvegarde conservée : {}",
                        backup.display()
                    )));
                }
            }
            return Err(PackageInstallError::Io(error));
        }

        if had_previous_install {
            // Le nouvel état est déjà publié ; un échec de nettoyage ne doit pas annoncer un rollback.
            let _ = fs::remove_dir_all(&backup);
        }

        Ok(InstallReceipt {
            id: manifest.id.clone(),
            name: manifest.name.clone(),
            version: manifest.version.clone(),
            install_path: target.clone(),
        })
    })();

    if result.is_err() {
        let _ = fs::remove_dir_all(&staging);
    }
    result
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::time::{SystemTime, UNIX_EPOCH};
    use zip::write::SimpleFileOptions;
    use zip::ZipWriter;

    fn unique_directory(label: &str) -> PathBuf {
        let stamp = SystemTime::now()
            .duration_since(UNIX_EPOCH)
            .expect("clock")
            .as_nanos();
        let path = std::env::temp_dir().join(format!(
            "centrum-modcore-{label}-{}-{stamp}",
            std::process::id()
        ));
        fs::create_dir_all(&path).expect("temporary directory");
        path
    }

    fn package_manifest(payload: &[u8], version: &str) -> String {
        let hash = format!("{:x}", Sha256::digest(payload));
        format!(
            r#"{{"schemaVersion":1,"id":"centrum.example","name":"Example mod","publisher":"CENTRUM tests","version":"{version}","description":"A harmless package fixture.","executionModel":"tool","entryPoint":"bin/example.txt","architectures":["x64"],"permissions":[],"processTargets":[],"files":[{{"path":"bin/example.txt","sha256":"{hash}"}}]}}"#
        )
    }

    fn write_archive(path: &Path, manifest: &str, payload_path: &str, payload: &[u8]) {
        let file = File::create(path).expect("archive file");
        let mut writer = ZipWriter::new(file);
        let options = SimpleFileOptions::default();
        writer.start_file("manifest.json", options).expect("manifest entry");
        writer.write_all(manifest.as_bytes()).expect("manifest data");
        writer.start_file(payload_path, options).expect("payload entry");
        writer.write_all(payload).expect("payload data");
        writer.finish().expect("finish archive");
    }

    #[test]
    fn installs_verified_package_and_manifest() {
        let root = unique_directory("install");
        let archive = root.join("valid.zip");
        let payload = b"trusted package payload";
        write_archive(&archive, &package_manifest(payload, "1.0.0"), "bin/example.txt", payload);

        let receipt = install_package(&archive, &root.join("mods")).expect("package installs");
        assert_eq!(receipt.version, "1.0.0");
        assert_eq!(
            fs::read(receipt.install_path.join("bin/example.txt")).expect("installed payload"),
            payload
        );
        assert!(receipt.install_path.join("manifest.json").is_file());
        fs::remove_dir_all(root).expect("cleanup");
    }

    #[test]
    fn rejects_payload_with_mismatched_sha256() {
        let root = unique_directory("hash-mismatch");
        let archive = root.join("tampered.zip");
        let declared = package_manifest(b"expected", "1.0.0");
        write_archive(&archive, &declared, "bin/example.txt", b"tampered");

        let result = install_package(&archive, &root.join("mods"));
        assert!(matches!(result, Err(PackageInstallError::HashMismatch(_))));
        assert!(!root.join("mods/centrum.example").exists());
        fs::remove_dir_all(root).expect("cleanup");
    }

    #[test]
    fn rejects_path_traversal_before_writing_outside_staging() {
        let root = unique_directory("traversal");
        let archive = root.join("traversal.zip");
        let payload = b"payload";
        let manifest = package_manifest(payload, "1.0.0");
        write_archive(&archive, &manifest, "../outside.txt", payload);

        let result = install_package(&archive, &root.join("mods"));
        assert!(matches!(result, Err(PackageInstallError::UnsafeArchiveEntry)));
        assert!(!root.join("outside.txt").exists());
        fs::remove_dir_all(root).expect("cleanup");
    }

    #[test]
    fn replaces_previous_install_only_after_new_package_is_verified() {
        let root = unique_directory("replace");
        let mods = root.join("mods");
        let first_archive = root.join("first.zip");
        let second_archive = root.join("second.zip");
        write_archive(&first_archive, &package_manifest(b"v1", "1.0.0"), "bin/example.txt", b"v1");
        write_archive(&second_archive, &package_manifest(b"v2", "2.0.0"), "bin/example.txt", b"v2");

        let first = install_package(&first_archive, &mods).expect("first install");
        assert_eq!(first.id, "centrum.example");
        let second = install_package(&second_archive, &mods).expect("second install");
        assert_eq!(second.version, "2.0.0");
        assert_eq!(fs::read(second.install_path.join("bin/example.txt")).expect("payload"), b"v2");
        assert!(fs::read_dir(mods.join(".staging")).expect("staging root").next().is_none());
        assert!(fs::read_dir(mods.join(".backup")).expect("backup root").next().is_none());
        fs::remove_dir_all(root).expect("cleanup");
    }

    #[test]
    fn ffi_installs_verified_package_from_utf8_paths() {
        let root = unique_directory("ffi-install");
        let archive = root.join("ffi-package.zip");
        let mods = root.join("mods");
        let payload = b"ffi payload";
        write_archive(&archive, &package_manifest(payload, "1.0.0"), "bin/example.txt", payload);

        let archive_path = archive.to_string_lossy().as_bytes().to_vec();
        let install_root = mods.to_string_lossy().as_bytes().to_vec();
        // SAFETY: les deux vecteurs restent vivants et immobiles pendant l'appel FFI.
        let result = unsafe {
            crate::centrum_mod_install_package(
                archive_path.as_ptr(),
                archive_path.len(),
                install_root.as_ptr(),
                install_root.len(),
            )
        };

        assert_eq!(result, 0);
        assert_eq!(
            fs::read(mods.join("centrum.example/bin/example.txt")).expect("installed payload"),
            payload
        );
        fs::remove_dir_all(root).expect("cleanup");
    }

    #[test]
    fn rejects_unlisted_archive_files() {
        let root = unique_directory("unexpected");
        let archive = root.join("unexpected.zip");
        let payload = b"payload";
        let manifest = package_manifest(payload, "1.0.0");
        let file = File::create(&archive).expect("archive");
        let mut writer = ZipWriter::new(file);
        let options = SimpleFileOptions::default();
        writer.start_file("manifest.json", options).expect("manifest");
        writer.write_all(manifest.as_bytes()).expect("manifest bytes");
        writer.start_file("bin/example.txt", options).expect("expected file");
        writer.write_all(payload).expect("payload");
        writer.start_file("extra.dll", options).expect("unexpected file");
        writer.write_all(b"unexpected").expect("extra");
        writer.finish().expect("finish");

        let result = install_package(&archive, &root.join("mods"));
        assert!(matches!(result, Err(PackageInstallError::UnexpectedArchiveFile)));
        assert!(!root.join("mods/centrum.example").exists());
        fs::remove_dir_all(root).expect("cleanup");
    }
}
