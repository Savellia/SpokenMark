# Security and privacy

## Reporting a problem

This project is in private preview. Report sensitive findings directly to the maintainer using the private channel through which you received the build. Before public launch the maintainer must set up and test a private disclosure channel. Do not post security details in a public issue.

Send the version, Windows build, affected component, expected behavior, actual behavior and steps using **synthetic data only**. Never send real media, transcripts, client configuration, OAuth codes, access tokens, logs, remote URLs, profile folders or screenshots of private meetings.

## Trust boundaries

- The desktop app and its native helpers run with the Windows user's rights. Keep the installation directory writable only by trusted users. Review microphone access, the output fallback and recording permissions. Meeting mute synchronization is enabled by default and uses read-only Windows UI Automation. A short-lived helper checks the detected process, call controls and, for web meetings, the accessible document origin. Observed button labels and addresses stay in memory. Confirmed intervals filter the mic before writing audio and before transcription. A missing, conflicting or stale signal suppresses the local track. Accessibility providers can lag or give inaccurate information. Stop recording before sensitive side conversations. Loopback can contain other applications and audio routed back to the speakers.
- By default local media and text are ordinary files and automatic deletion is off. Optional current-user DPAPI encryption applies to newly recorded sessions, with audio protected after processing. Original capture and temporary files may remain readable during processing or following an interruption. File names, state and timestamps remain visible. Restoring protected data requires the same Windows profile and unchanged file and meeting names. Encryption does not revoke authorized MCP access. Diagnostic messages can contain file paths. Use Windows account permissions and device encryption. Local backups can contain the same information. DPAPI protects the semantic cache and remote profile under the current Windows user. It does not isolate processes running as that user.
- MCP exclusions filter tools. They do not change Windows file permissions or retract previously delivered text. Local stdio starts read-only. Only enable the optional local note or playback actions for trusted software. Treat transcripts and client-provided text as untrusted input.
- The remote gateway exposes five read-only tools. A proxy terminates TLS and can observe traffic. The connected service can store text it receives. Keep the pairing code private. In automatic mode, all current and future completed transcripts except exclusions become available to authorized services.
- To respond to an exposed pairing, stop sharing, revoke existing access in the desktop app and remove the connector on the client. If the relay itself is compromised, take it offline and provision a fresh endpoint. Check exclusions before resuming.
- No production credentials are required to develop or test. Never run online demos against real profiles. The offline checks use test executables and fixtures. Review staged files as well as running the automated source scan.

## Release gate

Review third-party notices, source provenance and current dependency advisories. Verify the source inventory, clean Windows build, synthetic permission tests, signed package and update path on a separate machine. Publish a support policy and a private report address before accepting public reports. The tests in this preview are regression checks, not an independent security assessment.

## Safe distribution boundary

A portable installation can contain absolute machine paths in its generated MCP configuration and in native diagnostics. Never zip an installation directory. The offline source export in [CONTRIBUTING.md](CONTRIBUTING.md) rebuilds the source archive from a reviewed commit. Standard packages require a separate allowlist in **packaging/portable-files.txt**. Accelerated builds are intended for personal use until they have an independent reproducible build and privacy audit.

Source checks combine exact content hashes, checks for common personal data and credential formats, and a manual image and license review. They do not classify every name, proprietary statement, arbitrary binary payload, or encoded secret. Review every proposed change to both the inventory and the checks. The SHA-256 sidecar detects accidental changes. Supply authenticated signatures separately for a public release.
