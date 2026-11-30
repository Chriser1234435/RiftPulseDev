# RiftPulse PCVR 0.3.48

PCVR plugin for Beat Saber 1.40.8 (1.40.8_7379). RiftPulse provides account pairing, live chat, viewer events, a movable BSR song-request queue, and account-synced TTS and Sound Alerts.

## In-game modules

- Chat and BSR settings are loaded from the signed-in RiftPulse account.
- Floating chat and BSR panels have saved placement and display controls.
- The BSR queue supports request approval/removal and refresh while open.
- TTS and custom event sounds use the paired account's server-enforced audio configuration.
- The pairing menu shows the current account plan: Free, RiftPulse Premium, or a 24-hour TTS pass.

## Audio and access

- Configure Text-to-Speech and Sound Alerts on the RiftPulse website under Modules.
- PCVR speech synthesis uses installed Windows voices; custom sounds are private paired-account WAV downloads.
- Premium entitlement and temporary TTS passes are account-wide and sync to paired PCVR and Quest builds.
- A 24-hour TTS pass unlocks expanded TTS settings only; Premium unlocks the full Premium audio feature set.
- Free and Premium limits are enforced by the server, not by the mod UI.

## Install

The BSIPA manifest and BSML views are embedded in `RiftPulse.Pcvr.dll`. The release ZIP contains `Plugins/RiftPulse.Pcvr.dll` and `README.txt`; it intentionally has no loose manifest. Extract the ZIP into the Beat Saber game root. This package is PCVR only and must not be installed on Quest Standalone.

The package was built successfully. A real in-game test is still needed to confirm menu interaction, panel placement/grabbing, BSR navigation, and TTS/Sound Alerts on the target PCVR installation.
