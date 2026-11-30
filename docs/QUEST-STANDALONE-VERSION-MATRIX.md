# RiftPulse Quest Standalone build matrix

RiftPulse maintains two independent Quest Standalone targets. They are parallel supported builds, not a migration that replaces the older target.

| Target | Beat Saber package version | Source/build folder | Runtime game version | Download artifact |
| --- | --- | --- | --- | --- |
| Legacy Quest | 1.40.8 | mods/quest | 1.40.8_7379 | RiftPulse-Quest-1.40.8-0.3.48-Alpha.qmod |
| Current Quest | 1.45.3 | mods/quest-1.45.3 | 1.45.3_30054 | RiftPulse-Quest-1.45.3-0.3.48-Alpha.qmod |

## Shared account features

- Both Quest targets use the same paired RiftPulse account identity and device-authenticated audio configuration route.
- The in-game status reports Free, RiftPulse Premium, or a 24-hour TTS pass from the server entitlement.
- Premium and pass access follow the account across PCVR, Quest 1.40.8, and Quest 1.45.3.
- The 24-hour TTS pass unlocks speech limits only; full Premium unlocks additional audio storage and provider-specific audio profiles.
- TTS and Sound Alerts are implemented separately against each target's Unity/IL2CPP toolchain.

## Maintenance rules

- Keep both targets buildable. Never replace or retarget mods/quest when updating mods/quest-1.45.3.
- Port feature changes and bug fixes across both Quest targets unless a game-version-specific implementation is required.
- Keep each target's game-version identifier, dependency set, NDK/CMake configuration, package manifest, and QMOD output isolated.
- The website must show both Quest game versions as separate install/download choices.
- PCVR remains a separate target and is not changed by this Quest version split.

## Validation

Both native Quest targets and QMOD archives were built and package metadata was inspected in the development workspace. A real headset runtime/install test is still required for each target.
