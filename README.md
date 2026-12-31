<img src="artwork/mark-150.png" width="72" alt="SpokenMark logo">

# SpokenMark

**Just join the call. SpokenMark hits Record.**

[![Get SpokenMark from the Microsoft Store](https://get.microsoft.com/images/en-us%20dark.svg)](https://apps.microsoft.com/detail/9PJBL9P9ZQRR)

**[Install from the Microsoft Store](https://apps.microsoft.com/detail/9PJBL9P9ZQRR) (recommended)** · Free for Windows 11 x64 · No SpokenMark account required

[Other installation options](#other-installation-options) · [Code signing policy](#code-signing-policy) · [Privacy policy](https://github.com/Savellia/SpokenMark/blob/main/PRIVACY.md)

Turn on **Automatic recording** once, then join Microsoft Teams or Google Meet as usual. SpokenMark runs in the Windows system tray. It starts recording when it detects your call and stops when the call ends. **No extra clicks per meeting.**

*“Did we agree on Thursday or Friday?”* Press **Ctrl+K**, choose **Meaning FR / EN**, search for *launch date* and replay the moment your team decided. SpokenMark transcribes and searches in English and French right on your PC, even when the conversation switches languages.

**Free and open source** · **No meeting bot** · **No browser extension** · **No transcription fees**

[Guide en français](docs/Mode-emploi.md) · [MCP guide](docs/MCP.md) · [Build and test](CONTRIBUTING.md) · [Privacy and security](SECURITY.md)

![SpokenMark showing separate audio meters for participants, microphone and mix](docs/images/Apercu-simulation.png)

## Project sponsor

[**Manifst.net**](https://manifst.net/) sponsors SpokenMark and contributes its expertise in project management.

In the Windows app, open **Settings → About** or select **About SpokenMark** from the tray menu.

## Installation

### Microsoft Store (recommended)

[Get SpokenMark from the Microsoft Store](https://apps.microsoft.com/detail/9PJBL9P9ZQRR) and open it from the Start menu. Microsoft signs the package, and the Store handles updates. The download includes the speech and search models, so recording, transcription and search work offline after installation.

### Other installation options

- **GitHub installer** · [Download SpokenMark-Setup-x64.exe](https://github.com/Savellia/SpokenMark/releases/latest/download/SpokenMark-Setup-x64.exe). This installer is **unsigned** and may trigger a SmartScreen warning. Check the [release notes and SHA-256 checksum](https://github.com/Savellia/SpokenMark/releases/latest) before running it. Allow 2.1 GB of free space. Click **Install** to download and verify about 1.9 GB of models and tools. If prompted, install the [Microsoft Visual C++ x64 runtime](https://aka.ms/vc14/vc_redist.x64.exe) first. [Update or remove this installation](docs/updates.md#github-installer-for-windows-x64).
- **Portable build** · [Build SpokenMark from source](CONTRIBUTING.md#build-on-windows), keep the complete output folder together and launch **SpokenMark.exe**.

### First launch

1. Choose **Enable with my microphone** or **Manual mode**. SpokenMark remembers your choice. Automatic recording starts only if you enable it. Windows microphone access is required to record your voice.
2. Before recording, tell participants and obtain the required permissions. Open **Record** to check both audio levels.
3. Closing the window keeps SpokenMark running in the system tray. To stop monitoring, right-click the tray icon and choose **Quit SpokenMark**.

Use an up-to-date x64 Windows 11 PC with .NET Framework 4.8 and a working Windows audio stack. The interface follows Windows. Choose English or French in **Settings → Language and updates** and restart to apply. Detection depends on the client and browser exposing audio sessions. When application capture stays silent, output capture may include notifications and other audio. Test a short meeting on your own setup.

## Follow the meeting mute button

**Join Teams or Google Meet as usual.** After you choose automatic recording with your mic once, SpokenMark looks for the call and follows its mute button automatically in Teams for Windows, Teams web and Google Meet. You can use your regular browser or installed web app. No separate Chrome profile, extension or action per meeting is required.

**Record → Follow meeting mute** is on by default. Upgrades preserve explicit choices, including manual mode and an independent mic. SpokenMark reads English and French call controls through Windows accessibility.

- Browser window titles are matched to the process using audio. If the meeting starts without a microphone session, audible playback and verified live call controls can trigger recording. There is no local voice track content until an input is available and the mic is confirmed on. Silent calls or hidden controls can delay detection.
- **Google Meet in Chrome on Windows.** Open the Meet tab when joining. SpokenMark checks the microphone and leave buttons on the original tab through Windows accessibility. It keeps checking that tab in the background while Chrome exposes those controls. Automatic Picture-in-Picture can interrupt these checks.
- **Muted in call** or **Unknown** keeps the local microphone silent in both its track and the mix. Incoming audio continues. When the control shows that the microphone is back on, recording of your voice resumes automatically. Turning off **My microphone** always takes priority.
- Chrome setup is optional. Only **Settings → Meet Picture-in-Picture → Set up Chrome for Meet** opens Chrome to block automatic Picture-in-Picture for **meet.google.com** in the profile Chrome opens. To undo, change **Automatic picture-in-picture** in Chrome’s site settings for Meet. SpokenMark recognizes French and English controls.
- If Chrome stops responding, a second call conflicts or the controls disappear, the mic track stays silent until the state is confirmed. Bring the meeting tab back into view. In a manual recording without a recognized meeting the mic stays silent too. If you turn off **Follow meeting mute**, recording can include your voice even while muted in the call.
- **Test your setup first.** Windows can continue to show the mic in use. The app filters the captured signal locally. Brief mute changes between checks or delayed controls can be missed. If you start talking as you unmute, the beginning of a word may be clipped. For private conversations, turn off **My microphone** in SpokenMark or stop recording. Audio returned through speakers or loopback can still be recorded.

### Advanced settings

**Settings → Advanced → Dedicated Chrome** is optional. For experimental background tracking, select Google Meet, Google Meet in a window or Teams web and click **Open dedicated Chrome** before joining. Chrome must be installed in Program Files. Each service uses its own persistent profile and may require a new sign-in. The local DevTools pipe can access that entire dedicated profile. Reserve it for meetings. No debugging port is opened. Background tracking remains subject to Chrome and site behavior.

## Try it in three steps

**Record.** Get everyone’s permission before the call. With **Automatic recording** on, just join the meeting. To check the audio, open **Record** and watch **Participants** and **My microphone**. **Mix** combines both tracks. **Participants** is a group channel. The app does not identify individual speakers.

Audio writes run independently of the dashboard. SpokenMark warns after eight seconds without a confirmed write across the tracks. Silence still counts as progress.

**Read.** Open **Transcripts** to follow progress. Whisper Large v3 Turbo runs locally. French and English can alternate. Short switches, overlapping voices, names and accents can produce errors. Verify important passages against the original audio.

When RAM is low, completed meetings can use two CPU threads with the same model if Windows has enough memory headroom. Transcription can slow down or pause. The queue keeps completed passages and retries automatically.

**Find.** Press **Ctrl+K**, select **Meaning FR / EN** and search for “Who will send the invoice?” The first match below is “I will forward the new invoice tomorrow.” Open the result to see the context and play the passage. All screenshots use synthetic data.

![Search results for “Who will send the invoice?” with the matching passage selected](docs/images/Apercu-MCP.png)

### Delete a transcript

In **Transcripts**, select a finished meeting, click **Delete** and confirm the meeting date. SpokenMark moves the text, subtitles, word timings, drafts and cached transcript fragments to the Windows Recycle Bin in one folder. It removes the meeting’s semantic index. The recording and personal notes stay on your PC. Choose **Transcribe** to generate fresh text from the audio.

Deletion is unavailable during recording, processing or a paused job. Previously exported copies and text already sent to a connected client remain with their recipients. The button does not change MCP sharing preferences. If you transcribe the audio again, the existing sharing rules apply.

## Where data goes

- Capture, transcription and search work offline after installation. By default meetings are kept indefinitely. New profiles use Windows user protection for recordings after capture, transcripts and notes. Review **Settings → Local privacy** to change this or to opt into a Recycle Bin schedule. Before uninstalling, use **Transcripts → Export ZIP** for an unencrypted copy of the selected audio and transcript outside the app. Processing and recovery files can be temporarily readable. Previously recorded meetings are left alone. The semantic index is encrypted for the Windows user. It is built on demand.
- New profiles use `%LOCALAPPDATA%\SpokenMark`. Upgrades reuse the existing EchoLocal profile when no new profile exists. This preserves recordings, exclusions and pairing. Existing relay addresses can retain their old name.
- **Local MCP** uses `SpokenMark-MCP.exe --stdio`. The installer creates `spokenmark.mcp.json` in the profile. A connected client can forward retrieved text to its own provider. Review exclusions in **Search → MCP access**.
- With the Store package use the Windows app execution alias `spokenmark-mcp.exe` with `--stdio` from a local client. Verify the alias belongs to SpokenMark in Windows Settings.
- **Remote MCP is optional.** An authorized client can request text and metadata from the enabled meetings. Automatic sharing includes future completed transcripts, except exclusions. At activation, unchecked meetings are excluded from both search and MCP until you restore them in MCP access. Obtain consent before sharing. Stop and exclude the meeting if someone withdraws. Closing the window keeps sharing active. Use **Stop sharing** to disable automatic reconnection and **Revoke access** to revoke pairings. [Self-hosting](docs/hosting.md) is available as an alternative to the managed relay.

## Local transcription engines

The accelerated Microsoft Store build uses a compatible Intel GPU when enough memory is available. The GPU encoder computes in FP32 from the original Whisper Large v3 Turbo weights. It starts with at least 5 GiB of available RAM and 6 GiB of commit headroom. The first GPU run creates a local cache of about 2.6 GB. When memory is tight or the GPU is unavailable, the optimized CPU engine uses the same model. Open Settings to choose the reference engine. Actual speed and word timings depend on your hardware, memory pressure and the audio.

## Code signing policy

[Microsoft signs Store packages after certification](https://learn.microsoft.com/en-us/windows/apps/publish/faq/get-started-with-the-microsoft-store). This signature covers the MSIX distributed through the Microsoft Store.

The [GitHub installer](#other-installation-options) is **unsigned**. Its SHA-256 checksum verifies file integrity. It cannot establish the publisher's identity.

[Savellia](https://github.com/Savellia) maintains the project and reviews outside contributions. Third-party binaries retain their upstream signatures, if any. Contributors with signing or repository write access must use multi-factor authentication. See the [privacy policy](https://github.com/Savellia/SpokenMark/blob/main/PRIVACY.md).

## Maintenance

[Updating or uninstalling](docs/updates.md) · [Distribution on Windows](https://github.com/Savellia/SpokenMark/blob/main/docs/distribution.md) · [Contributing](CONTRIBUTING.md) · [Third-party notices](THIRD_PARTY.md) · [MIT license for original work](LICENSE)

The portable app has no background updater. No account is needed for local use. An optional provider, hosted service or external AI client may have separate terms or charges.
