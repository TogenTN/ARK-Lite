# Windows signing runbook

**Disabled.** No SignPath account, approval or certificate is implied by this configuration. The [current download](https://github.com/TogenTN/ARK-Lite/releases/tag/v2.6.0-beta.1) has a [GitHub attestation](../SIGNING.md) and no Windows publisher signature.

## Before applying

1. Review the [Foundation requirements](https://signpath.org/terms). Confirm rights to the code, artwork, fonts and dependencies. Check the [project license](../LICENSE), [third-party sources](../LICENSING.md), notices and the source archive against the material being submitted. A file presence check cannot determine legal eligibility.
2. Confirm maintainers, independent review of outside changes, release approval responsibilities and MFA. Review the privacy notice, the startup update request and the user's ability to opt out. Document public evidence of use and maintenance. Apply only with the maintainer's consent at [SignPath Foundation](https://signpath.org/apply).
3. Keep public registration and certificate claims accurate. After acceptance, publish the Foundation's required credit on the [policy](../SIGNING.md), homepage, download and release pages before distributing any signed version.

## After approval

Use the [SignPath GitHub connector](https://docs.signpath.io/trusted-build-systems/github) for this repository only. Use GitHub-hosted runners, the reviewed `main` workflow, repository-origin checks and a policy that requires manual approval. Configure the ZIP wrapper in [ArkLite.xml](ArkLite.xml). The signing input contains only `ArkLite.exe`. Product version includes the source commit. The .NET assembly metadata names the original file `ArkLite.dll`.

Create a GitHub environment named `signpath` restricted to `main` with release review. Store only the dedicated, submit-only `SIGNPATH_API_TOKEN` as an **environment secret**. Do not use an approver token. The job using it has no checkout. The build and verification jobs have no access to this secret.

| Repository Actions variable | Value from the approved configuration |
| --- | --- |
| `SIGNPATH_ORGANIZATION_ID` | Organization ID |
| `SIGNPATH_PROJECT_SLUG` | ARK Lite project slug |
| `SIGNPATH_POLICY_SLUG` | Signing policy with manual review |
| `SIGNPATH_CONFIGURATION_SLUG` | Artifact configuration slug corresponding to the XML |
| `SIGNPATH_SIGNER_SHA256` | SHA-256 of the approved public leaf certificate in DER format, 64 hex characters, obtained independently from SignPath. Review changes on rotation. |
| `SIGNPATH_ENABLED` | Set to `true` last. Leave unset to keep requests disabled. |

## Build a candidate

1. Use **Actions → Build ARK Lite for Windows → Run workflow** on `main`. Select **Request SignPath approval** only for a reviewed new version. Start a fresh run. Regular pushes, pull requests and reruns cannot request Windows signing.
2. Check the commit, package, exact version and request in SignPath before approval. The request waits up to 45 minutes. A failed request cannot fall back to an unsigned candidate. Leave a timed-out request unapproved and cancel it in SignPath.
3. A separate runner checks the returned file with Windows Authenticode and [SignTool](https://learn.microsoft.com/en-us/windows/win32/seccrypto/signtool), including the trusted chain, timestamp and pinned certificate. It compares Windows catalog hashes of the original and returned image and checks the product metadata. It then regenerates the guides and six checksums in a fresh directory.
4. The provenance job verifies the exact seven-entry ZIP and attests that archive and its EXE. Check its summary and the `ARK-Lite-verification-<commit>` artifact for the detached evidence and external SHA-256 list. Only the **signed candidate** artifact can be considered for a signed release. Retrieve the exact archive, rename it to the asset name in the checksum list and verify its digest. Repacking it invalidates the ZIP attestation.
5. Before distributing, run the updater package check described in [BUILD.md](../BUILD.md) using the exact candidate file, digest and version. Inspect the Windows publisher, launch in a clean test environment, verify update and rollback and review both guides. Release under a new version and tag only after approval. The workflow has no release write permission.

If validation fails, stop. Do not change Windows trust settings or adopt an unexpected fingerprint from the returned binary. Disable new requests by removing the enable flag, revoke a compromised token in SignPath and review the workflow and signing logs.
