# RiftPulse Quest Standalone 0.3.48 — Beat Saber 1.45.3

Native ARM64 Scotland2 client for Beat Saber 1.45.3 (1.45.3_30054). This target is maintained independently from the Quest 1.40.8 build.

## Floating Chat and BSR panels

- Chat is a movable world-space panel with a visible controller grab handle.
- X/Y/Z position, width, and height are saved on the headset.
- Chat rows show a timestamp, platform color, sender, and message.
- Supported follows, memberships, gifts, bits, Super Chats, donations, likes, shares, raids, and member events use highlighted labels.
- BSR uses a movable queue panel with request selection, approval/removal, paging, and automatic refresh.
- BSR placement and size settings are saved in Quest app storage.

## Account and audio features

- The mod generates its own five-digit pairing code and loads Chat, BSR, and audio configuration through paired-device authentication.
- The in-game menu reports the account's current plan: Free, RiftPulse Premium, or a 24-hour TTS pass.
- Premium status and temporary passes follow the RiftPulse account across paired PCVR and Quest versions.
- Quest TTS uses Android's local TextToSpeech service. Sound Alerts use private WAV files retrieved with paired-device authentication.
- A 24-hour TTS pass unlocks expanded speech controls only; it does not unlock Premium sound storage or per-platform profiles.
- Free and Premium limits are enforced server-side.

## Install and validation

Download `RiftPulse-Quest-1.45.3-0.3.48-Alpha.qmod` and install it with a Quest mod installer that supports Beat Saber 1.45.3 and the matching dependency versions.

The native library and QMOD package build successfully. A real headset test is still required for QMOD import, menu interaction, panel placement/grabbing, request approvals, and BeatSaver installation into SongCore CustomLevels.
