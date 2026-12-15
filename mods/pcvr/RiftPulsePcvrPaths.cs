using System;
using System.IO;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace RiftPulse.Pcvr
{
    internal static class RiftPulsePcvrPaths
    {
        private static string GameRoot
        {
            get
            {
                // A deterministic root makes the config store testable outside Unity.
                var configuredRoot = Environment.GetEnvironmentVariable("RIFTPULSE_GAME_ROOT");
                if (!string.IsNullOrWhiteSpace(configuredRoot))
                    return Path.GetFullPath(configuredRoot);
                return ResolveUnityGameRoot();
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string ResolveUnityGameRoot()
        {
            try
            {
                var dataPath = Application.dataPath;
                if (!string.IsNullOrWhiteSpace(dataPath))
                {
                    var dataDirectory = Directory.GetParent(dataPath);
                    if (dataDirectory != null) return dataDirectory.FullName;
                }
            }
            catch { }
            return Environment.CurrentDirectory;
        }

        private static string UserDataDirectory =>
            Path.Combine(GameRoot, "UserData", "RiftPulse");

        internal static string LegacyDirectory =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RiftPulse");

        internal static string GetPath(string fileName, params string[] legacyFileNames)
        {
            Directory.CreateDirectory(UserDataDirectory);
            var destination = Path.Combine(UserDataDirectory, fileName);
            if (File.Exists(destination)) return destination;

            try
            {
                var legacyDirectory = LegacyDirectory;
                var candidates = new string[1 + (legacyFileNames?.Length ?? 0)];
                candidates[0] = fileName;
                if (legacyFileNames != null)
                    Array.Copy(legacyFileNames, 0, candidates, 1, legacyFileNames.Length);

                foreach (var candidate in candidates)
                {
                    if (string.IsNullOrWhiteSpace(candidate)) continue;
                    var source = Path.Combine(legacyDirectory, candidate);
                    if (!File.Exists(source)) continue;
                    File.Copy(source, destination, false);
                    break;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return destination;
        }
    }
}
