RIFTPULSE PCVR 0.8.4 - MODULAR INSTALL

Supported game: Beat Saber PCVR 1.40.8

Plugins contains:
- RiftPulse.Pcvr.dll       - Core (required; BSIPA manifest embedded in DLL)
- RiftPulse.Pcvr.Chat.dll  - Live Chat
- RiftPulse.Pcvr.Bsr.dll   - Song Requests
- RiftPulse.Pcvr.Audio.dll - Audio & Events
- System.Speech.dll        - Windows speech synthesis dependency for Audio & Events

All four plugin assemblies embed their own BSIPA manifest. The Audio module's
System.Speech.dll dependency is included beside the plugin. There are no loose
manifest sidecars in this package. Do not add separate manifest.json or
.manifest.json files to Plugins; duplicate metadata can prevent a plugin entry point from loading.

EASY INSTALL - COPY THE PLUGINS FOLDER
1. Fully close Beat Saber.
2. Open this ZIP file and copy its Plugins folder.
3. Paste Plugins into the Beat Saber 1.40.8 game folder containing Beat Saber.exe.
4. If Windows asks, choose Merge folders and Replace the existing RiftPulse DLL files.
5. Launch Beat Saber. RiftPulse appears in the Mods panel.
PERFORMANCE:
- Chat state reconciliation runs only when enabled state changes.
- Unchanged feed and queue snapshots do not rebuild the complete UI.
- Chat font discovery is cached.
- Chat and BSR floating screens are repositioned across lobby/gameplay transitions rather than rebuilt.

Your UserData\RiftPulse account, pairing, and configuration files are preserved.