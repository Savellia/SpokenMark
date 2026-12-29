# SpokenMark privacy policy

SpokenMark is a Windows desktop application. You control the local library. The project does not operate a meeting storage service, sell meeting data or collect usage analytics. No SpokenMark account is required.

## What stays on the PC

With automatic recording enabled, the app monitors Windows audio sessions and uses process, window and call control information to detect calls. It checks accessible web addresses to verify the meeting origin. The optional dedicated Chrome mode can access the dedicated profile through a local debugging pipe. Use that profile only for meetings.

Recording saves the other participants as one track, optionally your microphone, and a mix. The fallback can include other system sounds. Microphone tracking may lag behind a mute change. Stop recording before a private conversation. Inform participants and obtain the permissions needed to record and share their speech.

Audio, transcripts, timings, notes, settings and processing state are stored under your Windows account. Transcription and search run locally. The on-demand search index and pairing data use Windows user protection. Recording encryption is optional for future meetings. Temporary or interrupted work can be readable. Other software running as you may access your data.

## Network connections

- The GitHub installer retrieves dependencies from [GitHub](https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement), [Hugging Face](https://huggingface.co/privacy), [Node.js](https://nodejs.org/en/about/privacy) and [Xiph](https://xiph.org/). Download hosts and their delivery networks receive normal request data such as IP addresses and file names. See the [download list](dependencies.lock.json). The MSIX package includes the standard models. [Microsoft](https://privacy.microsoft.com/privacystatement) handles Store downloads and updates for Store installations.
- Enabling automatic recording with microphone tracking opens Chrome to configure automatic Picture-in-Picture for Meet. You can reverse this in Chrome's site settings. [Google](https://policies.google.com/privacy) and [Microsoft](https://privacy.microsoft.com/privacystatement) process calls in their own services.
- MCP clients you connect can read eligible meeting text and metadata and send results to their providers. Local tools can also offer note and playback actions when enabled. Remote access is optional and read-only. Traffic passes through the chosen relay, which can see requests and responses. See [Cloudflare](https://www.cloudflare.com/privacypolicy/) if using its relay. Check the privacy terms of any client you connect, including [OpenAI](https://openai.com/policies/privacy-policy/) or [Anthropic](https://www.anthropic.com/legal/privacy). Automatic sharing includes future completed transcripts except exclusions. Closing the window keeps sharing active.

## Your controls

By default the app keeps meetings until you remove them. Use **Settings → Local privacy** to configure retention and encryption. **Transcripts → Delete** moves transcript files to the Recycle Bin and removes the search index for that meeting. Audio and notes remain. Review exclusions in **Search → MCP access**, stop sharing and revoke pairings before removing the app. Past recipients, exports, backups and the Recycle Bin may retain copies.

Use the app's files shortcut to locate your meetings. Quit before removing local files. Back up anything you want to keep before uninstalling, especially a packaged installation. Windows can remove package-local data. Read the [removal instructions](docs/updates.md) and [security guidance](SECURITY.md).

For privacy questions, [contact the maintainer through GitHub](https://github.com/Savellia/SpokenMark/issues) to request a private channel. Never post recordings, names, personal contact details, codes or other private content in a public issue.
