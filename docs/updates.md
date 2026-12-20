# Updating and removing SpokenMark

## Portable installation

Quit via the tray after the meeting and any transcription have ended. Keep a private backup of the application folder. Extract a complete trusted build to a new permanent folder. Run **SpokenMark-Install.exe** there to refresh both shortcuts and the local MCP example. Update external clients that store an absolute path. Preserve the user profile. To roll back, quit and repeat with the previous folder. Back up the private profile separately before a format change.

To remove the portable version, stop sharing, revoke existing pairings, quit and remove the two SpokenMark shortcuts in the Start menu and Startup folders. Remove the installation folder when no longer needed. Recordings, notes and settings remain in the user profile. Remove a configured Worker separately if it is no longer needed.

## MSIX preview for maintainers

The package workflow creates an **unsigned candidate** and SHA-256 checksum. It cannot install updates on users' computers. The optional Microsoft [App Installer update channel](https://learn.microsoft.com/en-us/windows/msix/app-installer/update-settings) uses Windows scheduling with no new resident app process. This channel is separate from portable builds.

1. Use a clean Windows machine and run `python scripts/build.py --release --tests` with the reviewed sources. Run the tests and audit, inspect the inventory and keep a matching source archive, FLAC source and all notices. Use the same version throughout **src/Version.cs**, client metadata, the exact artifact names in **.github/workflows/package.yml** and **packaging/AppxManifest.xml**. Increase the four-part version for every update.
2. Run `./scripts/package.ps1` from PowerShell 7 to validate packaging in an empty **dist** directory. The script maps only files from the build inventory. The portable installer is omitted. No account or signing key is needed for this step.
3. For an actual feed, use a trusted code-signing certificate with a stable publisher. In a separate output directory pass `-CertificateThumbprint` with its reference in CurrentUser/My and `-BaseUrl` with a dedicated HTTPS directory. The script signs, verifies and writes a local .appinstaller file. It does not publish. Arrange trusted timestamping and test certificate rotation before a public rollout.
4. Test initial install, startup, removal, an interrupted download and a version upgrade on a separate machine. Check profile access, legacy data, OAuth and that no recording is interrupted. Keep portable and packaged installations separate. Windows package storage and path handling can differ.
5. Only after a release decision, host the signed MSIX and matching .appinstaller together on HTTPS. Users opt into this channel by installing from that feed. On-launch checks use a 24-hour interval and background checks depend on Windows settings and policy.

No certificate, trusted publisher, public feed, telemetry or periodic network task is provisioned by this source checkout.
