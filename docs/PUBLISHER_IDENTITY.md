# JULAI LABS — Publisher identity and signing policy

> Official publisher identity standard for CENTRUM and future JULAI LABS software.

## 1. Official identity

| Field | Canonical value |
| --- | --- |
| Publisher / software studio | **JULAI LABS** |
| Product | **CENTRUM** |
| Product attribution | **A JULAI LABS product** |
| Copyright | **© 2026 JULAI LABS. All rights reserved.** |
| Repository | [github.com/Ulai12/CENTRUM](https://github.com/Ulai12/CENTRUM) |

Use the exact spelling **JULAI LABS** in Windows file metadata, installer copy, documentation, release notes, and product attribution. Do not substitute the GitHub account name `Ulai12` as the publisher.

## 2. Windows binary metadata

The main application and its distributed helper components declare JULAI LABS as their company/author and CENTRUM as their product. Assembly, file, and informational versions must remain consistent with the release workflow.

This metadata is descriptive. It is not proof of publisher identity and must never be presented as a verified digital signature.

## 3. Authenticode signing — required before public signed releases

The official release pipeline is intended to sign all distributable Windows PE binaries and installers with an Authenticode certificate whose subject identifies **JULAI LABS**.

Signing must not be enabled until all of the following are true:

1. JULAI LABS has obtained a valid code-signing certificate from a trusted certificate authority, with an identity appropriate to the publisher.
2. The certificate subject and issuer have been reviewed and approved.
3. The private key is protected by the certificate provider or a managed signing service; it is never committed to Git.
4. CI signing credentials are stored only in protected GitHub Actions secrets or a dedicated signing service.
5. Signing uses a trusted RFC 3161 timestamp authority.
6. The release pipeline verifies every signature and fails closed if signing or verification fails.
7. A release audit records the artifact hashes, certificate identity, timestamp, source commit, and build run.

Never place a PFX, private key, password, access token, or signing secret in source control, build artifacts, logs, or public documentation.

## 4. Current signing status

**Status: publisher metadata standardized; Authenticode signing not yet configured.**

The repository currently does not contain a code-signing certificate or a configured protected signing workflow. Therefore, unsigned builds must not claim to be digitally signed by JULAI LABS. SmartScreen reputation and certificate trust are separate matters and cannot be guaranteed solely by signing.

## 5. Release provenance

Every official release should be traceable to:

- canonical product version and release channel;
- monotonically increasing CI build number;
- source branch and full commit SHA;
- workflow run URL and successful validation result;
- target architecture and runtime;
- SHA-256 hashes of published assets;
- Authenticode signer and timestamp details once signing is enabled.

## 6. Scope

This policy applies to CENTRUM, its Windows service and session agent, native components, installers, update packages, and future software published under JULAI LABS. Product-specific names remain distinct from the publisher identity.
