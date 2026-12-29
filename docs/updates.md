# Updating and removing SpokenMark

## GitHub installer for Windows x64

Download **SpokenMark-Setup-x64.exe** from [GitHub Releases](https://github.com/Savellia/SpokenMark/releases/latest). This installer is unsigned and has no automatic update feed. You can compare the result of `Get-FileHash .\SpokenMark-Setup-x64.exe -Algorithm SHA256` with the checksum on the same release. A matching checksum checks file integrity. It does not authenticate the publisher.

Setup embeds the compiled app and retrieves the remaining components over HTTPS from the locations in **dependencies.lock.json**, including Hugging Face, GitHub, Node.js and Xiph mirrors. These hosts see your download requests. Setup checks the download sizes and SHA-256 hashes, extracts only listed files and verifies the entire installation before registering shortcuts. It installs under `%LOCALAPPDATA%\Programs\SpokenMark\<version>`. Keep the separate private data directory.

To update, wait for the meeting and transcription to finish, quit SpokenMark and close any MCP clients. Run the new installer. It registers the new version and keeps the previous version available for rollback. Refresh any hard-coded MCP paths. To remove an installation, follow the portable removal steps below. Delete only the version folders you no longer need.

Maintainers can run `python scripts/setup.py` after a reviewed standard release build and component inventory. Pass the same cache and build paths as the build script. The installer and its checksum are written to **dist**. The manual packaging workflow also produces these files. Publish the exact asset name used by the README on each release. Keep a matching Git tag, review the embedded components, and verify installation separately before publication.

## Portable installation

Quit via the tray after the meeting and any transcription have ended. Keep a private backup of the application folder. Extract a complete trusted build to a new permanent folder. Run **SpokenMark-Install.exe** there to refresh both shortcuts and the local MCP example. Update external clients that store an absolute path. Preserve the user profile. To roll back, quit and repeat with the previous folder. Back up the private profile separately before a format change.

To remove the portable version, stop sharing, revoke existing pairings, quit and remove the two SpokenMark shortcuts in the Start menu and Startup folders. Remove the installation folder when no longer needed. Recordings, notes and settings remain in the user profile. Remove a configured Worker separately if it is no longer needed.

## MSIX preview for maintainers

The package workflow creates an **unsigned candidate** and SHA-256 checksum. It cannot install updates on users' computers. The optional Microsoft [App Installer update channel](https://learn.microsoft.com/en-us/windows/msix/app-installer/update-settings) uses Windows scheduling with no new resident app process. This channel is separate from portable builds.

1. Use a clean Windows machine and run `python scripts/build.py --release --tests` with the reviewed sources. Run the tests and audit, inspect the inventory and keep a matching source archive, FLAC source and all notices. Keep **src/Version.cs**, client metadata and **packaging/AppxManifest.xml** in sync. Increase the major, minor or build number for every update and keep the fourth field at zero. Packaging checks the compiled versions and derives the filename from the manifest.
2. Run `./scripts/package.ps1` from PowerShell 7 to validate packaging in an empty **dist** directory. The script maps only files from the build inventory. The portable installer is omitted. No account or signing key is needed for this step.
3. For an actual feed, use a trusted code-signing certificate with a stable publisher. In a separate output directory pass `-CertificateThumbprint` with its reference in CurrentUser/My with -TimestampUrl for a trusted HTTPS RFC 3161 service and -BaseUrl for a dedicated HTTPS directory. The script signs, verifies and writes a local .appinstaller file. It does not publish. Test certificate rotation before a public rollout.
4. Test initial install, startup, removal, an interrupted download and a version upgrade on a separate machine. Check profile access, legacy data, OAuth and that no recording is interrupted. Keep portable and packaged installations separate. Windows package storage and path handling can differ.
5. Only after a release decision, host the signed MSIX, matching .appinstaller and SpokenMark.release together on HTTPS. Users opt into this channel by installing from that feed. On-launch checks use a 24-hour interval and background checks depend on Windows settings and policy.

No certificate, trusted publisher, public feed, telemetry or periodic network task is provisioned by this source checkout.

## In-app checks

A build without SpokenMark.channel performs no update requests. An operator can generate a channel with the signing parameters above. Install the two-line channel file only as part of a trusted deployment. It binds a canonical HTTPS directory to the SHA-256 fingerprint of the code-signing certificate. The signed MSIX embeds this file. Keep the signing key outside the repository. Never accept a channel from an unverified download.

At launch, the optional check runs once per 24 hours while idle. Settings also supports a manual check. It fetches only SpokenMark.release, a signed CMS envelope containing the product and architecture, exact channel directory, four-part version, byte count and package SHA-256. The client checks the pinned signer, Windows trust chain, revocation and signature before accepting a newer version. Downloads require confirmation, are bounded, disallow redirects and are verified before opening the MSIX with Windows. A portable build is not replaced in place. Disable its startup shortcut if switching to the packaged build.

Publish the package first and the matching signed metadata last. Preserve the previous release for recovery. A new signing certificate needs a separately trusted channel update. If trust, revocation checks or networking fail, keep the current version. Windows App Installer scheduling is separate from the desktop check. This repository does not provision a public endpoint, issue a certificate or enable an update server.

See [Microsoft’s signing procedure](https://learn.microsoft.com/en-us/windows/msix/package/sign-app-package-using-signtool) and [App Installer scheduling](https://learn.microsoft.com/en-us/windows/msix/app-installer/update-settings).
