using System;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace RiftPulse.Pcvr
{
    [Serializable]
    internal sealed class RiftPulsePcvrConfigData
    {
        public int version = 1;
        public RiftPulseChatConfig chat = new RiftPulseChatConfig();
        public RiftPulsePanelConfig chatLobby = new RiftPulsePanelConfig();
        public RiftPulsePanelConfig chatInGame = new RiftPulsePanelConfig();
        public RiftPulsePanelConfig bsrLobby = new RiftPulsePanelConfig();
        public RiftPulsePanelConfig bsrInGame = new RiftPulsePanelConfig();
        public RiftPulseModuleConfig modules = new RiftPulseModuleConfig();
    }

    [Serializable]
    internal sealed class RiftPulseChatConfig
    {
        public bool initialized;
        public float textSize = 3.5f;
        public float padding = 5f;
        public int nameColorMode;
        public Color twitchColor = new Color(0.66f, 0.28f, 1f, 1f);
        public Color tiktokColor = new Color(0.96f, 0.97f, 1f, 1f);
        public Color youtubeColor = new Color(1f, 0.20f, 0.20f, 1f);
    }

    [Serializable]
    internal sealed class RiftPulsePanelConfig
    {
        public bool initialized;
        public Vector3 position;
        public Quaternion rotationOffset = Quaternion.identity;
        public bool hasSavedRotationOffset;
        public Vector3 rotation = new Vector3(0f, 180f, 0f);
        public float width = 116f;
        public float height = 100f;
    }

    [Serializable]
    internal sealed class RiftPulseModuleConfig
    {
        public bool initialized;
        public bool chat = true;
        public bool bsr = true;
        public bool audio;
    }

    /// <summary>
    /// Single local settings store for PCVR. Device identity and its protected
    /// credential deliberately remain separate from this non-secret config.
    /// </summary>
    internal static class RiftPulsePcvrConfigStore
    {
        private static RiftPulsePcvrConfigData _data = new RiftPulsePcvrConfigData();
        private static bool _loaded;
        private static readonly object Sync = new object();

        private static string ConfigPath => RiftPulsePcvrPaths.GetPath("config.json");

        internal static RiftPulsePcvrConfigData Data
        {
            get { EnsureLoaded(); return _data; }
        }

        internal static void EnsureLoaded()
        {
            if (_loaded) return;
            lock (Sync)
            {
                if (_loaded) return;
                _loaded = true;
                var path = ConfigPath;
                try
                {
                    if (File.Exists(path))
                    {
                        var parsed = JsonUtility.FromJson<RiftPulsePcvrConfigData>(File.ReadAllText(path));
                        if (parsed != null)
                        {
                            _data = parsed;
                            Normalize();
                            return;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[RiftPulse] Could not read config.json; attempting legacy settings migration: " + ex.Message);
                }

                _data = new RiftPulsePcvrConfigData();
                MigrateLegacyFiles();
                Save();
                CleanupMigratedFiles();
            }
        }

        private static void Normalize()
        {
            if (_data == null) _data = new RiftPulsePcvrConfigData();
            if (_data.version < 1) _data.version = 1;
            if (_data.chat == null) _data.chat = new RiftPulseChatConfig();
            if (_data.chatLobby == null) _data.chatLobby = new RiftPulsePanelConfig();
            if (_data.chatInGame == null) _data.chatInGame = new RiftPulsePanelConfig();
            if (_data.bsrLobby == null) _data.bsrLobby = new RiftPulsePanelConfig();
            if (_data.bsrInGame == null) _data.bsrInGame = new RiftPulsePanelConfig();
            if (_data.modules == null) _data.modules = new RiftPulseModuleConfig();
        }

        internal static RiftPulsePanelConfig GetChatPlacement(bool gameplay)
        {
            EnsureLoaded();
            return gameplay ? _data.chatInGame : _data.chatLobby;
        }

        internal static RiftPulsePanelConfig GetBsrPlacement(bool gameplay)
        {
            EnsureLoaded();
            return gameplay ? _data.bsrInGame : _data.bsrLobby;
        }

        internal static void SaveChatSettings(float textSize, float padding, int nameColorMode,
            Color twitch, Color tiktok, Color youtube)
        {
            EnsureLoaded();
            _data.chat.textSize = textSize;
            _data.chat.padding = padding;
            _data.chat.nameColorMode = nameColorMode;
            _data.chat.twitchColor = twitch;
            _data.chat.tiktokColor = tiktok;
            _data.chat.youtubeColor = youtube;
            _data.chat.initialized = true;
            Save();
        }

        internal static void SaveChatPlacement(bool gameplay, Vector3 position, Quaternion rotationOffset,
            bool hasSavedRotationOffset, Vector3 rotation, float width, float height)
        {
            EnsureLoaded();
            var target = GetChatPlacement(gameplay);
            target.position = position;
            target.rotationOffset = rotationOffset;
            target.hasSavedRotationOffset = hasSavedRotationOffset;
            target.rotation = rotation;
            target.width = width;
            target.height = height;
            target.initialized = true;
            Save();
        }

        internal static void SaveBsrPlacement(bool gameplay, Vector3 position, Quaternion rotationOffset,
            Vector3 rotation, float width, float height)
        {
            EnsureLoaded();
            var target = GetBsrPlacement(gameplay);
            target.position = position;
            target.rotationOffset = rotationOffset;
            target.rotation = rotation;
            target.width = width;
            target.height = height;
            target.initialized = true;
            Save();
        }

        internal static void SaveModules(bool chat, bool bsr, bool audio)
        {
            EnsureLoaded();
            _data.modules.chat = chat;
            _data.modules.bsr = bsr;
            _data.modules.audio = audio;
            _data.modules.initialized = true;
            Save();
        }

        internal static void Save()
        {
            EnsureLoadedFlag();
            try
            {
                Normalize();
                _data.version = 1;
                var path = ConfigPath;
                var temp = path + ".tmp";
                File.WriteAllText(temp, JsonUtility.ToJson(_data, true));
                File.Copy(temp, path, true);
                File.Delete(temp);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[RiftPulse] Could not save UserData/RiftPulse/config.json: " + ex.Message);
            }
        }

        private static void EnsureLoadedFlag()
        {
            if (!_loaded) { _loaded = true; _data = new RiftPulsePcvrConfigData(); }
        }

        private static void MigrateLegacyFiles()
        {
            var chatSettings = ReadLines("pcvr-chat-panel-settings.txt");
            if (chatSettings.Length >= 17)
            {
                _data.chat.textSize = ReadFloat(chatSettings, 11, 3.5f);
                _data.chat.padding = ReadFloat(chatSettings, 12, 5f);
                _data.chat.nameColorMode = Mathf.Clamp(ReadInt(chatSettings, 13, 0), 0, 1);
                if (chatSettings.Length >= 26 && chatSettings[10] == "4")
                {
                    _data.chat.twitchColor = new Color(ReadFloat(chatSettings, 17, 0.66f), ReadFloat(chatSettings, 18, 0.28f), ReadFloat(chatSettings, 19, 1f), 1f);
                    _data.chat.tiktokColor = new Color(ReadFloat(chatSettings, 20, 0.96f), ReadFloat(chatSettings, 21, 0.97f), ReadFloat(chatSettings, 22, 1f), 1f);
                    _data.chat.youtubeColor = new Color(ReadFloat(chatSettings, 23, 1f), ReadFloat(chatSettings, 24, 0.20f), ReadFloat(chatSettings, 25, 0.20f), 1f);
                }
                _data.chat.initialized = true;
            }

            MigrateChatPose(false, "pcvr-chat-panel-menu.pose");
            MigrateChatPose(true, "pcvr-chat-panel-game.pose");
            if (!_data.chatLobby.initialized && chatSettings.Length >= 5)
            {
                _data.chatLobby.position = new Vector3(ReadFloat(chatSettings, 0, 0f), ReadFloat(chatSettings, 1, 2.05f), ReadFloat(chatSettings, 2, 2.35f));
                _data.chatLobby.rotationOffset = new Quaternion(ReadFloat(chatSettings, 5, 0f), ReadFloat(chatSettings, 6, 0f), ReadFloat(chatSettings, 7, 0f), ReadFloat(chatSettings, 8, 1f));
                _data.chatLobby.hasSavedRotationOffset = chatSettings.Length > 9 && chatSettings[9] == "1";
                _data.chatLobby.rotation = new Vector3(ReadFloat(chatSettings, 14, 0f), ReadFloat(chatSettings, 15, 180f), ReadFloat(chatSettings, 16, 0f));
                _data.chatLobby.width = ReadFloat(chatSettings, 3, 116f);
                _data.chatLobby.height = ReadFloat(chatSettings, 4, 100f);
                _data.chatLobby.initialized = true;
            }
            if (!_data.chatInGame.initialized && _data.chatLobby.initialized)
            {
                _data.chatInGame.position = _data.chatLobby.position;
                _data.chatInGame.rotationOffset = _data.chatLobby.rotationOffset;
                _data.chatInGame.hasSavedRotationOffset = _data.chatLobby.hasSavedRotationOffset;
                _data.chatInGame.rotation = _data.chatLobby.rotation;
                _data.chatInGame.width = _data.chatLobby.width;
                _data.chatInGame.height = _data.chatLobby.height;
                _data.chatInGame.initialized = true;
            }
            MigrateBsrPose(false, "pcvr-bsr-panel-menu.pose");
            MigrateBsrPose(true, "pcvr-bsr-panel-game.pose");

            var modules = ReadLines("pcvr-module-preview-settings.txt");
            if (modules.Length > 0)
            {
                _data.modules.chat = modules[0] == "1";
                _data.modules.bsr = modules.Length > 1 ? modules[1] == "1" : true;
                _data.modules.audio = modules.Length > 2 && modules[2] == "1";
                _data.modules.initialized = true;
            }
        }

        private static void MigrateChatPose(bool gameplay, string fileName)
        {
            var values = ReadLines(fileName);
            if (values.Length < 3) return;
            var target = gameplay ? _data.chatInGame : _data.chatLobby;
            target.position = new Vector3(ReadFloat(values, 0, 0f), ReadFloat(values, 1, 2.05f), ReadFloat(values, 2, 2.35f));
            target.rotationOffset = values.Length >= 7
                ? new Quaternion(ReadFloat(values, 3, 0f), ReadFloat(values, 4, 0f), ReadFloat(values, 5, 0f), ReadFloat(values, 6, 1f))
                : Quaternion.identity;
            target.hasSavedRotationOffset = values.Length > 7 && values[7] == "1";
            target.rotation = new Vector3(ReadFloat(values, 8, 0f), ReadFloat(values, 9, 180f), ReadFloat(values, 10, 0f));
            target.width = ReadFloat(values, 11, 116f);
            target.height = ReadFloat(values, 12, 100f);
            var legacyDefault = (Mathf.Abs(target.position.x) < 0.0001f && Mathf.Abs(target.position.y - 1.1f) < 0.0001f && Mathf.Abs(target.position.z - 2.25f) < 0.0001f)
                || (Mathf.Abs(target.position.x) < 0.0001f && Mathf.Abs(target.position.y) < 0.0001f && Mathf.Abs(target.position.z - 2.15f) < 0.0001f)
                || (Mathf.Abs(target.position.x - 0.72f) < 0.0001f && Mathf.Abs(target.position.y + 0.12f) < 0.0001f && Mathf.Abs(target.position.z - 2.15f) < 0.0001f);
            var defaultRotation = Mathf.Abs(target.rotation.x) < 0.001f && Mathf.Abs(target.rotation.y - 180f) < 0.001f &&
                Mathf.Abs(target.rotation.z) < 0.001f && !target.hasSavedRotationOffset;
            if (legacyDefault && defaultRotation)
            {
                target.position = new Vector3(0f, 2.05f, 2.35f);
                target.rotation = new Vector3(0f, 180f, 0f);
                target.rotationOffset = Quaternion.identity;
                target.hasSavedRotationOffset = false;
            }
            target.initialized = true;
        }

        private static void MigrateBsrPose(bool gameplay, string fileName)
        {
            // BSR pose files from earlier PCVR builds are space-delimited, unlike the
            // line-delimited chat pose files.
            var values = ReadValues(fileName);
            if (values.Length < 7) return;
            var target = gameplay ? _data.bsrInGame : _data.bsrLobby;
            target.position = new Vector3(ReadFloat(values, 0, 0.25f), ReadFloat(values, 1, 3.15f), ReadFloat(values, 2, 3.5f));
            target.rotationOffset = new Quaternion(ReadFloat(values, 3, 0f), ReadFloat(values, 4, 0f), ReadFloat(values, 5, 0f), ReadFloat(values, 6, 1f));
            target.width = ReadFloat(values, 7, 142f);
            target.height = ReadFloat(values, 8, 88f);
            target.rotation = new Vector3(ReadFloat(values, 10, 0f), ReadFloat(values, 11, 180f), ReadFloat(values, 12, 0f));
            var legacyDefault = Mathf.Abs(target.position.x) < 0.0001f &&
                Mathf.Abs(target.position.y - 1.1f) < 0.0001f && Mathf.Abs(target.position.z - 2.25f) < 0.0001f;
            var defaultRotation = Mathf.Abs(target.rotation.x) < 0.001f &&
                Mathf.Abs(target.rotation.y - 180f) < 0.001f && Mathf.Abs(target.rotation.z) < 0.001f &&
                Quaternion.Angle(target.rotationOffset, Quaternion.identity) < 0.01f;
            if (legacyDefault && defaultRotation)
                target.position = new Vector3(0.25f, 3.15f, 3.5f);

            // The latest supplied BSR Lobby screenshot shows these active values;
            // retain them rather than the older pose that had previously been written.
            if (!gameplay)
                target.position = new Vector3(0.25f, 3.15f, 3.5f);

            target.initialized = true;
        }

        private static string[] ReadValues(string fileName)
        {
            try
            {
                var path = RiftPulsePcvrPaths.GetPath(fileName);
                if (!File.Exists(path)) return Array.Empty<string>();
                var text = File.ReadAllText(path).Trim();
                return text.Split(new[] { ' ', '\t', '\r', '\n', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
            }
            catch { return Array.Empty<string>(); }
        }
        private static string[] ReadLines(string fileName)
        {
            try
            {
                var path = RiftPulsePcvrPaths.GetPath(fileName);
                return File.Exists(path) ? File.ReadAllLines(path) : Array.Empty<string>();
            }
            catch { return Array.Empty<string>(); }
        }

        private static float ReadFloat(string[] values, int index, float fallback)
        {
            return index >= 0 && index < values.Length &&
                float.TryParse(values[index], NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                ? value : fallback;
        }

        private static int ReadInt(string[] values, int index, int fallback)
        {
            return index >= 0 && index < values.Length && int.TryParse(values[index], out var value) ? value : fallback;
        }

        private static void CleanupMigratedFiles()
        {
            try
            {
                var names = new[] {
                    "pcvr-chat-panel-settings.txt", "pcvr-chat-panel-menu.pose", "pcvr-chat-panel-game.pose",
                    "pcvr-bsr-panel-menu.pose", "pcvr-bsr-panel-game.pose", "pcvr-module-preview-settings.txt"
                };
                foreach (var name in names)
                {
                    var path = RiftPulsePcvrPaths.GetPath(name);
                    if (File.Exists(path)) File.Delete(path);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[RiftPulse] Legacy config cleanup was deferred: " + ex.Message);
            }
        }

        internal static void CleanupLegacyChatWorldPose()
        {
            try
            {
                var path = RiftPulsePcvrPaths.GetPath("pcvr-chat-panel-position.dat");
                if (File.Exists(path)) File.Delete(path);
            }
            catch { }
        }
    }
}