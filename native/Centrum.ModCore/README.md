# CENTRUM ModCore (Rust)

This crate is the first native foundation of the CENTRUM extension system.

## Current scope

- Strict JSON manifest parsing (schema version 1).
- Stable extension identity and SemVer checks.
- Explicit execution-model and architecture allowlists.
- Permission allowlist and process-target validation.
- Relative package paths only; traversal, absolute paths and duplicate paths are rejected.
- SHA-256 field shape validation.
- C ABI entry point: centrum_mod_validate_manifest_json.

The crate deliberately does **not** download, install, load or execute extensions. The SHA-256 values are structurally validated here; the package manager must calculate and compare actual file digests before installation. A digest supplied by the same untrusted package is not proof of publisher identity.

## Build and test

    cargo fmt --check --manifest-path native/Centrum.ModCore/Cargo.toml
    cargo test --manifest-path native/Centrum.ModCore/Cargo.toml
    cargo build --release --manifest-path native/Centrum.ModCore/Cargo.toml

The release build produces centrum_mod_core.dll on Windows. The C ABI returns zero for a valid manifest and a negative error code for rejected input. It never retains the supplied buffer.

## Security boundary

Validation is not sandboxing. Native extensions execute with the permissions of their host process. The future runtime must keep third-party modules out of the privileged Windows service and require explicit process targets and user consent.
