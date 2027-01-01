//! Cœur natif de validation des manifestes CENTRUM.
//! Ce module ne charge et n'exécute aucun code de mod.

use serde::Deserialize;
use std::collections::HashSet;
use std::panic::{catch_unwind, AssertUnwindSafe};

pub const MANIFEST_SCHEMA_VERSION: u32 = 1;

/// Calcule l'origine d'un contenu centré dans un axe de zone de travail.
/// Le calcul intermédiaire en i64 évite les débordements sur les coordonnées négatives/multi-écrans.
#[no_mangle]
pub extern "C" fn centrum_mod_center_axis(start: i32, end: i32, content_size: i32) -> i32 {
    if end <= start || content_size <= 0 {
        return start;
    }
    let available = i64::from(end) - i64::from(start);
    let centered = i64::from(start) + (available - i64::from(content_size)).max(0) / 2;
    centered.clamp(i64::from(i32::MIN), i64::from(i32::MAX)) as i32
}

/// Version de l'ABI C exposée à l'application .NET.
#[no_mangle]
pub extern "C" fn centrum_mod_core_abi_version() -> u32 {
    1
}

mod package;
pub use package::{install_package, InstallReceipt, PackageInstallError};

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
pub struct ModManifest {
    pub schema_version: u32,
    pub id: String,
    pub name: String,
    pub publisher: String,
    pub version: String,
    pub description: String,
    pub execution_model: ExecutionModel,
    pub entry_point: String,
    pub architectures: Vec<String>,
    #[serde(default)]
    pub permissions: Vec<String>,
    #[serde(default)]
    pub process_targets: Vec<String>,
    pub files: Vec<PackageFile>,
}

#[derive(Debug, Deserialize, PartialEq, Eq)]
#[serde(rename_all = "snake_case")]
pub enum ExecutionModel {
    Tool,
    StartupTask,
    ResidentProcess,
    WindowExtension,
    NativeProcessMod,
}

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
pub struct PackageFile {
    pub path: String,
    pub sha256: String,
}

#[derive(Debug, PartialEq, Eq)]
pub enum ValidationError {
    InvalidJson, UnsupportedSchema, InvalidId, InvalidName, InvalidPublisher,
    InvalidVersion, InvalidDescription, InvalidEntryPoint, InvalidArchitecture,
    InvalidPermission, InvalidProcessTarget, InvalidFilePath, InvalidHash,
    DuplicateFile, MissingEntryPoint, MissingNativeTargets,
}

fn is_windows_reserved_segment(segment: &str) -> bool {
    if segment.ends_with('.') || segment.ends_with(' ')
        || segment.chars().any(|character| {
            character.is_control() || matches!(character, '<' | '>' | ':' | '"' | '|' | '?' | '*')
        })
    {
        return true;
    }

    let stem = segment.split('.').next().unwrap_or("").to_ascii_uppercase();
    matches!(stem.as_str(), "CON" | "PRN" | "AUX" | "NUL" | "CONIN$" | "CONOUT$")
        || ["COM", "LPT"].iter().any(|prefix| {
            let suffix = stem.strip_prefix(prefix).unwrap_or("");
            matches!(suffix, "1" | "2" | "3" | "4" | "5" | "6" | "7" | "8" | "9" | "¹" | "²" | "³")
        })
}

fn is_safe_relative_path(value: &str) -> bool {
    if value.is_empty() || value.contains('\0') || value.starts_with('/') || value.starts_with('\\') {
        return false;
    }
    if value.contains(':') || value.contains('\\') {
        return false;
    }
    value.split('/').all(|part| {
        !part.is_empty()
            && part != "."
            && part != ".."
            && !is_windows_reserved_segment(part)
    })
}

fn is_semver(value: &str) -> bool {
    let core = value.split_once('-').map_or(value, |(head, _)| head);
    let mut parts = core.split('.');
    let numeric = (0..3).all(|_| parts.next().is_some_and(|part| {
        !part.is_empty()
            && part.bytes().all(|b| b.is_ascii_digit())
            && (part == "0" || !part.starts_with('0'))
    }));
    numeric && parts.next().is_none() && !value.ends_with('-') && !value.contains('+')
}

fn is_valid_id(value: &str) -> bool {
    (3..=96).contains(&value.len())
        && value.split('.').count() >= 2
        && value.split('.').all(|segment| {
            !segment.is_empty()
                && segment.bytes().all(|b| b.is_ascii_lowercase() || b.is_ascii_digit() || b == b'-')
                && segment.as_bytes()[0].is_ascii_alphanumeric()
                && segment.as_bytes()[segment.len() - 1].is_ascii_alphanumeric()
        })
}

fn is_sha256(value: &str) -> bool {
    value.len() == 64 && value.bytes().all(|b| b.is_ascii_hexdigit())
}

pub fn validate_manifest(manifest: &ModManifest) -> Result<(), ValidationError> {
    if manifest.schema_version != MANIFEST_SCHEMA_VERSION { return Err(ValidationError::UnsupportedSchema); }
    if !is_valid_id(&manifest.id) { return Err(ValidationError::InvalidId); }
    if manifest.name.trim().is_empty() || manifest.name.len() > 128 { return Err(ValidationError::InvalidName); }
    if manifest.publisher.trim().is_empty() || manifest.publisher.len() > 128 { return Err(ValidationError::InvalidPublisher); }
    if !is_semver(&manifest.version) { return Err(ValidationError::InvalidVersion); }
    if manifest.description.trim().is_empty() || manifest.description.len() > 4096 { return Err(ValidationError::InvalidDescription); }
    if !is_safe_relative_path(&manifest.entry_point) { return Err(ValidationError::InvalidEntryPoint); }
    if manifest.architectures.is_empty()
        || manifest.architectures.iter().any(|arch| !matches!(arch.as_str(), "x64" | "x86" | "arm64"))
    { return Err(ValidationError::InvalidArchitecture); }

    const ALLOWED_PERMISSIONS: &[&str] = &[
        "filesystem.read", "filesystem.write", "network.client",
        "process.observe", "window.manage", "startup.register",
    ];
    if manifest.permissions.iter().any(|permission| !ALLOWED_PERMISSIONS.contains(&permission.as_str())) {
        return Err(ValidationError::InvalidPermission);
    }
    if manifest.process_targets.iter().any(|target| {
        target.trim().is_empty() || target.len() > 260
            || target.contains('/') || target.contains('\\') || target.contains("..")
    }) { return Err(ValidationError::InvalidProcessTarget); }
    if manifest.execution_model == ExecutionModel::NativeProcessMod && manifest.process_targets.is_empty() {
        return Err(ValidationError::MissingNativeTargets);
    }
    if manifest.files.is_empty() || manifest.files.len() > 2048 { return Err(ValidationError::InvalidFilePath); }

    let mut seen = HashSet::with_capacity(manifest.files.len());
    let mut entry_point_found = false;
    for file in &manifest.files {
        if !is_safe_relative_path(&file.path) { return Err(ValidationError::InvalidFilePath); }
        if !seen.insert(file.path.to_ascii_lowercase()) { return Err(ValidationError::DuplicateFile); }
        if !is_sha256(&file.sha256) { return Err(ValidationError::InvalidHash); }
        if file.path.eq_ignore_ascii_case(&manifest.entry_point) { entry_point_found = true; }
    }
    if !entry_point_found { return Err(ValidationError::MissingEntryPoint); }
    Ok(())
}

pub fn validate_manifest_json(json: &str) -> Result<(), ValidationError> {
    let manifest: ModManifest = serde_json::from_str(json).map_err(|_| ValidationError::InvalidJson)?;
    validate_manifest(&manifest)
}

/// ABI C stable : 0 = valide, codes négatifs = rejet. Le pointeur n'est jamais conservé.
#[no_mangle]
pub unsafe extern "C" fn centrum_mod_validate_manifest_json(data: *const u8, length: usize) -> i32 {
    if data.is_null() || length == 0 || length > 1_048_576 { return -1; }
    let result = catch_unwind(AssertUnwindSafe(|| {
        // SAFETY: l'appelant garantit un buffer lisible de longueur donnée pendant cet appel.
        let bytes = unsafe { std::slice::from_raw_parts(data, length) };
        let json = std::str::from_utf8(bytes).map_err(|_| ValidationError::InvalidJson)?;
        validate_manifest_json(json)
    }));
    match result {
        Ok(Ok(())) => 0,
        Ok(Err(error)) => match error {
            ValidationError::InvalidJson => -2,
            ValidationError::UnsupportedSchema => -3,
            ValidationError::InvalidId => -4,
            ValidationError::InvalidName => -5,
            ValidationError::InvalidPublisher => -6,
            ValidationError::InvalidVersion => -7,
            ValidationError::InvalidDescription => -8,
            ValidationError::InvalidEntryPoint => -9,
            ValidationError::InvalidArchitecture => -10,
            ValidationError::InvalidPermission => -11,
            ValidationError::InvalidProcessTarget => -12,
            ValidationError::InvalidFilePath => -13,
            ValidationError::InvalidHash => -14,
            ValidationError::DuplicateFile => -15,
            ValidationError::MissingEntryPoint => -16,
            ValidationError::MissingNativeTargets => -17,
        },
        Err(_) => -127,
    }
}


/// Installe un package ZIP vérifié depuis l'application utilisateur.
/// Les chemins sont des chaînes UTF-8 fournies par l'appelant et ne sont pas conservés.
#[no_mangle]
pub unsafe extern "C" fn centrum_mod_install_package(
    archive_path: *const u8,
    archive_path_length: usize,
    install_root: *const u8,
    install_root_length: usize,
) -> i32 {
    if archive_path.is_null()
        || install_root.is_null()
        || archive_path_length == 0
        || install_root_length == 0
        || archive_path_length > 32_768
        || install_root_length > 32_768
    {
        return -30;
    }

    let result = catch_unwind(AssertUnwindSafe(|| {
        // SAFETY: l'appelant garantit deux buffers lisibles pendant la durée de cet appel.
        let archive_bytes = unsafe { std::slice::from_raw_parts(archive_path, archive_path_length) };
        // SAFETY: même contrat de durée de vie que pour archive_path.
        let root_bytes = unsafe { std::slice::from_raw_parts(install_root, install_root_length) };
        let archive_text = std::str::from_utf8(archive_bytes).map_err(|_| -31)?;
        let root_text = std::str::from_utf8(root_bytes).map_err(|_| -31)?;
        if archive_text.trim().is_empty() || root_text.trim().is_empty() {
            return Err(-30);
        }

        let receipt = install_package(
            std::path::Path::new(archive_text),
            std::path::Path::new(root_text),
        ).map_err(|error| match error {
            package::PackageInstallError::HashMismatch(_) => -32,
            package::PackageInstallError::InvalidManifest(_) => -33,
            package::PackageInstallError::UnsafeArchiveEntry
            | package::PackageInstallError::DuplicateArchiveEntry
            | package::PackageInstallError::UnexpectedArchiveFile
            | package::PackageInstallError::MissingArchiveFile
            | package::PackageInstallError::InvalidArchive => -34,
            package::PackageInstallError::SizeLimitExceeded => -35,
            package::PackageInstallError::InvalidInstallTarget => -36,
            package::PackageInstallError::TransactionFailed(_) => -37,
            package::PackageInstallError::Io(_) => -38,
        })?;
        let _ = receipt;
        Ok::<(), i32>(())
    }));

    match result {
        Ok(Ok(())) => 0,
        Ok(Err(code)) => code,
        Err(_) => -127,
    }
}

/// Inspecte un binaire PE x64 et écrit son empreinte SHA-256 hexadécimale dans le buffer fourni.
#[no_mangle]
pub unsafe extern "C" fn centrum_mod_inspect_pe_x64(
    file_path: *const u8,
    file_path_length: usize,
    out_sha256_hex: *mut u8,
    out_sha256_capacity: usize,
) -> i32 {
    use sha2::{Digest, Sha256};

    let result = catch_unwind(AssertUnwindSafe(|| {
        if file_path.is_null() || file_path_length == 0 || file_path_length > 4096
            || out_sha256_hex.is_null() || out_sha256_capacity < 64
        {
            return Err(-40);
        }

        let path_bytes = unsafe { std::slice::from_raw_parts(file_path, file_path_length) };
        let path = std::str::from_utf8(path_bytes).map_err(|_| -41)?;
        let bytes = std::fs::read(path).map_err(|_| -42)?;
        if !is_pe_x64_bytes(&bytes) {
            return Err(-43);
        }

        let digest = Sha256::digest(&bytes);
        let hex = format!("{digest:x}");
        let out_slice = unsafe { std::slice::from_raw_parts_mut(out_sha256_hex, out_sha256_capacity) };
        out_slice[..64].copy_from_slice(hex.as_bytes());
        Ok::<(), i32>(())
    }));

    match result {
        Ok(Ok(())) => 0,
        Ok(Err(code)) => code,
        Err(_) => -127,
    }
}

pub fn is_pe_x64_bytes(bytes: &[u8]) -> bool {
    if bytes.len() < 64 || bytes[0] != b'M' || bytes[1] != b'Z' {
        return false;
    }
    let pe_offset = u32::from_le_bytes([bytes[0x3C], bytes[0x3D], bytes[0x3E], bytes[0x3F]]) as usize;
    if pe_offset == 0 || pe_offset.saturating_add(6) > bytes.len() {
        return false;
    }
    if &bytes[pe_offset..pe_offset + 4] != b"PE\0\0" {
        return false;
    }
    u16::from_le_bytes([bytes[pe_offset + 4], bytes[pe_offset + 5]]) == 0x8664
}

/// Énumère les processus Windows via Toolhelp32. Les noms UTF-16 ne vivent que pendant le callback.
/// Retourne le nombre d'entrées transmises, ou une valeur négative en cas d'échec.
#[cfg(windows)]
#[no_mangle]
pub unsafe extern "C" fn centrum_mod_enumerate_processes(
    callback: Option<unsafe extern "C" fn(u32, *const u16, usize, *mut std::ffi::c_void)>,
    context: *mut std::ffi::c_void,
) -> i32 {
    use std::ffi::c_void;
    use std::mem::size_of;

    #[repr(C)]
    struct ProcessEntry32W {
        size: u32,
        usage: u32,
        process_id: u32,
        default_heap_id: usize,
        module_id: u32,
        threads: u32,
        parent_process_id: u32,
        priority_class_base: i32,
        flags: u32,
        executable_name: [u16; 260],
    }

    #[link(name = "kernel32")]
    unsafe extern "system" {
        fn CreateToolhelp32Snapshot(flags: u32, process_id: u32) -> *mut c_void;
        fn Process32FirstW(snapshot: *mut c_void, entry: *mut ProcessEntry32W) -> i32;
        fn Process32NextW(snapshot: *mut c_void, entry: *mut ProcessEntry32W) -> i32;
        fn CloseHandle(handle: *mut c_void) -> i32;
    }

    let Some(callback) = callback else { return -1; };
    // SAFETY: Win32 API returns a handle that is closed on every successful acquisition path.
    let snapshot = unsafe { CreateToolhelp32Snapshot(0x00000002, 0) };
    if snapshot as isize == -1 || snapshot.is_null() { return -2; }

    let mut entry = ProcessEntry32W {
        size: size_of::<ProcessEntry32W>() as u32,
        usage: 0,
        process_id: 0,
        default_heap_id: 0,
        module_id: 0,
        threads: 0,
        parent_process_id: 0,
        priority_class_base: 0,
        flags: 0,
        executable_name: [0; 260],
    };
    let mut count = 0_i32;
    // SAFETY: entry has the exact PROCESSENTRY32W layout and size required by Toolhelp32.
    let mut has_entry = unsafe { Process32FirstW(snapshot, &mut entry) } != 0;
    while has_entry {
        let length = entry.executable_name.iter().position(|value| *value == 0).unwrap_or(260);
        // SAFETY: the callback receives a read-only pointer valid for this synchronous call only.
        unsafe { callback(entry.process_id, entry.executable_name.as_ptr(), length, context) };
        count = count.saturating_add(1);
        entry.size = size_of::<ProcessEntry32W>() as u32;
        // SAFETY: same initialized entry buffer is reused for the next Toolhelp32 record.
        has_entry = unsafe { Process32NextW(snapshot, &mut entry) } != 0;
    }
    // SAFETY: snapshot is the valid handle acquired above.
    unsafe { CloseHandle(snapshot); }
    count
}

#[cfg(not(windows))]
#[no_mangle]
pub unsafe extern "C" fn centrum_mod_enumerate_processes(
    _callback: Option<unsafe extern "C" fn(u32, *const u16, usize, *mut std::ffi::c_void)>,
    _context: *mut std::ffi::c_void,
) -> i32 { -3 }

#[cfg(test)]
mod tests {
    use super::*;
    const VALID: &str = r#"{
      "schemaVersion":1,"id":"centrum.example","name":"Example mod",
      "publisher":"CENTRUM tests","version":"1.2.3",
      "description":"A harmless validation fixture.","executionModel":"tool",
      "entryPoint":"bin/example.exe","architectures":["x64"],
      "permissions":["window.manage"],"processTargets":[],
      "files":[{"path":"bin/example.exe","sha256":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"}]
    }"#;

    #[test] fn exposes_expected_abi_version() { assert_eq!(centrum_mod_core_abi_version(), 1); }
    #[test] fn centers_axis_inside_work_area() {
        assert_eq!(centrum_mod_center_axis(0, 1000, 400), 300);
        assert_eq!(centrum_mod_center_axis(-1920, 0, 800), -1360);
        assert_eq!(centrum_mod_center_axis(100, 500, 600), 100);
    }
    #[test] fn invalid_axis_keeps_start_coordinate() {
        assert_eq!(centrum_mod_center_axis(25, 25, 100), 25);
        assert_eq!(centrum_mod_center_axis(25, 10, 100), 25);
        assert_eq!(centrum_mod_center_axis(25, 500, 0), 25);
    }
    #[test] fn accepts_valid_manifest() { assert_eq!(validate_manifest_json(VALID), Ok(())); }
    #[test] fn rejects_unknown_schema() {
        let json = VALID.replace("\"schemaVersion\":1", "\"schemaVersion\":99");
        assert_eq!(validate_manifest_json(&json), Err(ValidationError::UnsupportedSchema));
    }
    #[test] fn rejects_path_traversal() {
        let json = VALID.replace("bin/example.exe", "../example.exe");
        assert_eq!(validate_manifest_json(&json), Err(ValidationError::InvalidEntryPoint));
    }
    #[test] fn rejects_drive_and_unc_paths() {
        assert!(!is_safe_relative_path("C:/Windows/file.exe"));
        assert!(!is_safe_relative_path("//server/share/file.exe"));
        assert!(!is_safe_relative_path("folder\\file.exe"));
    }
    #[test] fn rejects_windows_reserved_and_ambiguous_segments() {
        for path in [
            "CON", "con.txt", "folder/NUL.json", "AUX.log", "COM1/device.bin",
            "LPT9.txt", "COM¹.txt", "folder/trailing.", "folder/trailing ",
            "folder/name?.json", "folder/control\u{0007}.txt",
        ] {
            assert!(!is_safe_relative_path(path), "accepted unsafe path: {path}");
        }
        assert!(is_safe_relative_path("payload/diagnostic.json"));
        assert!(is_safe_relative_path("資料/診断.json"));
    }
    #[test] fn rejects_duplicate_paths_case_insensitively() {
        let json = VALID.replace(
            "\"files\":[{\"path\":\"bin/example.exe\",\"sha256\":\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\"}]",
            "\"files\":[{\"path\":\"bin/example.exe\",\"sha256\":\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\"},{\"path\":\"BIN/EXAMPLE.EXE\",\"sha256\":\"bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb\"}]"
        );
        assert_eq!(validate_manifest_json(&json), Err(ValidationError::DuplicateFile));
    }
    #[test] fn rejects_invalid_hash() {
        let json = VALID.replace("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "not-a-hash");
        assert_eq!(validate_manifest_json(&json), Err(ValidationError::InvalidHash));
    }
    #[test] fn rejects_unknown_permissions() {
        let json = VALID.replace("window.manage", "system.admin");
        assert_eq!(validate_manifest_json(&json), Err(ValidationError::InvalidPermission));
    }
    #[test] fn native_mod_requires_explicit_targets() {
        let json = VALID.replace("\"tool\"", "\"native_process_mod\"");
        assert_eq!(validate_manifest_json(&json), Err(ValidationError::MissingNativeTargets));
    }
    #[test] fn rejects_non_semver_versions() {
        assert!(!is_semver("1.0")); assert!(!is_semver("01.2.3"));
        assert!(!is_semver("1.2.3.4")); assert!(is_semver("1.2.3"));
        assert!(is_semver("1.2.3-beta.1"));
    }
    #[test] fn inspects_pe_x64_header() {
        let mut pe = vec![0u8; 128];
        pe[0] = b'M'; pe[1] = b'Z';
        pe[0x3C] = 0x40;
        pe[0x40..0x44].copy_from_slice(b"PE\0\0");
        pe[0x44..0x46].copy_from_slice(&0x8664u16.to_le_bytes());
        assert!(is_pe_x64_bytes(&pe));
        pe[0x44..0x46].copy_from_slice(&0x014Cu16.to_le_bytes()); // x86
        assert!(!is_pe_x64_bytes(&pe));
    }
}
