# CENTRUM — Versioning policy

## 1. Public product version

CENTRUM uses Semantic Versioning for the public product identity:

`MAJOR.MINOR.PATCH`

- **MAJOR**: incompatible behavior or configuration changes.
- **MINOR**: compatible user-facing capabilities.
- **PATCH**: compatible fixes, stability, security, and maintenance updates.

During the 0.x phase, the public major remains zero. The current project baseline is **0.20.0**. A release is not created merely because a CI build succeeds.

## 2. Velopack compatibility mapping

The existing updater consumes Velopack package versions from the GitHub Releases feed. Historical releases used `0.NNN -> 1.0.NNN` (for example, public `0.016` was package `1.0.16`).

New releases use this monotonic bridge:

`package major = public major + 1`

The public minor and patch are preserved. Examples:

| Public version | Package version | Tag |
| --- | --- | --- |
| `0.17.0` | `1.17.0` | `v1.17.0` |
| `0.17.1` | `1.17.1` | `v1.17.1` |
| `0.18.0` | `1.18.0` | `v1.18.0` |
| `0.20.0` | `1.20.0` | `v1.20.0` |
| `1.0.0` | `2.0.0` | `v2.0.0` |

This bridge is deliberately chosen so that `1.17.0` sorts above the last legacy package `1.0.17`. The updater continues to compare package versions; no feed URL, package ID, or installation identity is changed. The display layer understands both legacy `1.0.N` packages and the new mapping.

**Do not publish a new package version using the old `1.0.N` scheme.** Do not reuse an existing tag or release version.

## 3. Build identity

The product version and CI build identity are separate. `Directory.Build.props` is the single source for the package version shared by the app, Mods service, agent and contracts; CI validates that project files do not override it.

Windows binaries receive informational version metadata:

`<package-version>+build.<run-number>.<run-attempt>.sha.<full-commit-sha>`

Example:

`1.17.0+build.642.1.sha.0123456789abcdef...`

SemVer build metadata does not affect package precedence. It is for traceability only. Assembly and file versions follow the package version; the informational version carries the CI run and source revision. Local builds use `build.local.sha.working-tree`.

Each release also includes `CENTRUM-release-manifest.json`. The manifest records the public/package versions, stable channel, workflow run and attempt, source commit/ref, target platform, and SHA-256 plus byte size for each packaged asset. The manifest hashes the installer/archive assets before the manifest itself is written, avoiding a recursive self-hash.

A release record must identify:
- public version and Velopack package version;
- Git tag, source branch, and full commit SHA;
- GitHub Actions workflow run and attempt;
- Windows x64 target and .NET 11 / WinUI 3 toolchain;
- SHA-256 hashes of the release assets;
- signing identity and timestamp only when Authenticode signing is actually configured.

## 4. Release channels

The production updater currently uses Velopack's stable GitHub release feed (`prerelease: false`). Therefore, the release workflow publishes **stable releases only**.

The following labels are reserved for future distribution work:
- `alpha`
- `beta`
- `rc`

Do not publish prerelease packages until the updater, release feed selection, downgrade/upgrade behavior, and rollback path have been tested end to end. CI build metadata is not a prerelease channel.

## 5. Release workflow rules

1. Validate the public SemVer input.
2. Derive the package version using the compatibility mapping.
3. Build the app, Mods service, Mods agent, and Rust ModCore library with identical package/build metadata; copy the native DLL into the application package and verify all required files.
4. Run version mapping, Rust, IPC, Tool runner, and architecture validation in the release workflow before packaging.
5. Package with Velopack using the derived package version.
6. Publish the matching Git tag and GitHub Release.
7. Record artifact hashes and release provenance.
8. Verify that an existing installed package can discover and apply the new release before announcing updater compatibility.

MSI packaging remains disabled until its service cleanup is implemented and tested. Authenticode remains disabled until JULAI LABS has a trusted code-signing certificate and protected signing workflow.

## 6. Migration notes

- Legacy tags such as `v1.0.16` remain valid and are not rewritten.
- The current package `1.20.0` is greater than legacy package `1.0.17`, so the intended upgrade path is monotonic.
- The display version for legacy package `1.0.17` and new package `1.17.0` is `0.17.0`. The package identity remains distinct even though the public display version converges.
- Never change the package mapping without checking actual Velopack feed ordering and testing an upgrade from the latest public installer.
