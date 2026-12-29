# Distribution on Windows

[Code signing policy](../README.md#code-signing-policy) · [Privacy](../PRIVACY.md) · [Install and remove](updates.md)

No workflow publishes a release or changes a user's installation. A successful unsigned build does not mean that SignPath or Microsoft has approved the project.

## GitHub installer

Use the manual **Prepare an unsigned Windows candidate** workflow for release rehearsal. The version comes from the manifest and must match the executable. Large artifact retention is off by default. Check the free storage allowance before enabling uploads. The portable setup downloads the pinned third-party components. Keep the existing unsigned release clearly labelled. Release a new version for signed builds.

### Enable signing after acceptance

1. Follow [SignPath's GitHub integration](https://docs.signpath.io/trusted-build-systems/github) for this public repository only. Require MFA on both services. Limit the origin to the protected main branch, the reviewed signing workflow and GitHub-hosted runners. Review all source and workflow changes, including external pull requests. Enable the SignPath GitHub App on this repository only if required by the approved plan.
2. In the approved SignPath project, configure manual approval for **every** signing request. The submitter must have no approval rights. Assign approval to [Savellia](https://github.com/Savellia). Use [application](../packaging/signpath-application.xml) and [installer](../packaging/signpath-installer.xml) as the exact artifact configuration slugs and XML templates. Confirm the Foundation's certificate subject, timestamping, metadata restrictions and service limits before enabling the workflow.
3. Restrict a GitHub environment named `signpath` to main and require deployment review. Put only a submitter's token in the environment secret `SIGNPATH_API_TOKEN`. Set the environment variables `SIGNPATH_ORGANIZATION_ID`, `SIGNPATH_PROJECT_SLUG` and `SIGNPATH_SIGNING_POLICY_SLUG`. Never commit credentials or personal contact details. Set the repository variable `SIGNPATH_ENABLED` to `true` last. Remove it to disable future requests. Revoke a compromised credential at the provider.
4. Dispatch **Sign Windows installer** on main. This job only reads repository contents and Actions artifacts. Verify the commit, tests, file names and product versions before approving the five first-party application programs. No upstream tools or libraries may be signed with this policy. The job checks the returned files against the unsigned images, validates the publisher, signature and timestamp on Windows, then embeds the signed files with updated sizes and hashes. Approve the outer installer separately. Each approval has a 40-minute wait. Stop on any mismatch.
5. Download only the **verified-installer** artifact. Run `Get-AuthenticodeSignature .\SpokenMark-Setup-x64.exe` and `Get-FileHash .\SpokenMark-Setup-x64.exe` independently. Test fresh installation, upgrade and removal in an isolated Windows profile. Confirm the five installed executables are signed and the third-party hashes match. Keep the source tag, checksum and signed asset together. Link the [Code signing policy](../README.md#code-signing-policy) and privacy policy in each release and identify the actual publisher. Signing is separate from publication.

## Microsoft Store

Use Windows 11 x64, PowerShell 7 and the [build prerequisites](../CONTRIBUTING.md). Use a new build folder and an empty destination. All commands below run from the source checkout. Keep private Partner Center information out of source control.

```powershell
python scripts/build.py --release --tests --build-dir ../store-build
python scripts/check.py --build-dir ../store-build
python scripts/licenses.py --build-dir ../store-build
python scripts/store.py --preview --build-dir ../store-build --destination ../preview
```

The preview has a placeholder publisher. It is unsigned and intended for package inspection only. Do not upload it or install a development root certificate on a user's PC. Verify that only free options are available before registering or reserving the name. After reservation, copy the three exact Product identity strings into a private UTF-8 JSON object outside the checkout. Use the keys `Name`, `Publisher` and `PublisherDisplayName`. Keep the assigned publisher string including the CN prefix. No credentials belong in this file. Ensure the reserved display name is SpokenMark.

```powershell
python scripts/store.py --identity ../identity.json --build-dir ../store-build --destination ../submission
```

The command creates a new package with the assigned identity and checks its contents and checksum. It cannot verify ownership of the supplied values. Match them to Partner Center before submitting. The Store handles distribution signing and updates. This package excludes the portable installer and the external update feed. The VCLibs desktop framework is a Windows package dependency. The manifest declares microphone access, the full-trust desktop process and its startup task. Verify that the runtime is resolved on a clean Windows 11 PC.

Before submission, follow the [Store checklist](https://learn.microsoft.com/windows/apps/publish/store-readiness-checklist). Test an isolated install, consent choices, startup, audio, local models, playback, MCP, profile paths, updates and uninstall. Run Windows App Certification Kit on the packaged app in a disposable test environment. Check the automatic Meet site setting and startup disclosures against current Store policies. Include a privacy URL, support link, an accurate age rating and an explanation of full trust. Choose free pricing and manual publication. Do not publish a test package.
