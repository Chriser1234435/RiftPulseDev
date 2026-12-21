using System;
using System.Collections.Concurrent;
using System.Net.Http;
using System.Threading.Tasks;
using UnityEngine;

namespace RiftPulse.Pcvr
{
    internal static class RiftPulseDeviceFeedRuntime
    {
        private const string FeedUrl = "https://app.riftpulse.me/api/v1/device/chat/panel";
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        private static readonly ConcurrentQueue<Action> PendingMainThread = new ConcurrentQueue<Action>();
        private static volatile bool _requestInFlight;
        private static float _nextPollAt;
        private static float _retryDelaySeconds = 3f;
        private static string _sessionStartedAtUtc = string.Empty;

        internal static event Action<string>? FeedReceived;
        internal static event Action<string>? FeedStatus;

        internal static void Update()
        {
            while (PendingMainThread.TryDequeue(out var action))
            {
                try { action(); }
                catch (Exception exception)
                {
                    Debug.LogWarning("[RiftPulse] A device-feed consumer failed: " + exception.Message);
                }
            }

            // The FlowCoordinator is created only when a user opens the RiftPulse
            // menu. Requiring its in-memory paired state here starves the chat
            // feed on normal game startup even when a device credential is saved.
            // The API validates the persisted credential on every poll instead.
            if (_requestInFlight)
                return;
            if (!RiftPulseModuleRegistry.IsInstalled("chat") &&
                !RiftPulseModuleRegistry.IsInstalled("audio"))
                return;

            // Never create a new device credential just because a module is installed.
            // Only poll after the user has generated and linked a pairing code.
            if (!RiftPulsePairingViewController.HasStoredDeviceCredential)
                return;

            var now = Time.realtimeSinceStartup;
            if (now < _nextPollAt) return;
            _nextPollAt = now + _retryDelaySeconds;
            _ = PollAsync();
        }

        private static async Task PollAsync()
        {
            _requestInFlight = true;
            try
            {
                var url = string.IsNullOrEmpty(_sessionStartedAtUtc)
                    ? FeedUrl
                    : FeedUrl + "?sessionStartedAt=" + Uri.EscapeDataString(_sessionStartedAtUtc);
                using (var request = new HttpRequestMessage(HttpMethod.Get, url))
                {
                    request.Headers.Authorization =
                        new System.Net.Http.Headers.AuthenticationHeaderValue(
                            "Bearer", RiftPulsePairingViewController.DeviceCredential);
                    using (var response = await Http.SendAsync(request).ConfigureAwait(false))
                    {
                        var status = (int)response.StatusCode;
                        var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (status >= 200 && status < 300)
                        {
                            var match = System.Text.RegularExpressions.Regex.Match(
                                body, "\"sessionStartedAt\"\\s*:\\s*\"([^\"]+)\"");
                            if (match.Success) _sessionStartedAtUtc = match.Groups[1].Value;
                            _retryDelaySeconds = 3f;
                            PendingMainThread.Enqueue(() => FeedReceived?.Invoke(body));
                        }
                        else if (status == 401)
                        {
                            _retryDelaySeconds = 30f;
                            Debug.LogWarning("[RiftPulse] PCVR device chat feed returned HTTP 401; retrying in 30 seconds.");
                            PendingMainThread.Enqueue(() => FeedStatus?.Invoke(
                                "This device is no longer paired. Generate a new RiftPulse pairing code."));
                        }
                        else
                        {
                            _retryDelaySeconds = Math.Min(30f, Math.Max(3f, _retryDelaySeconds * 2f));
                            Debug.LogWarning("[RiftPulse] PCVR device chat feed returned HTTP " + status +
                                "; retrying in " + _retryDelaySeconds + " seconds.");
                            PendingMainThread.Enqueue(() => FeedStatus?.Invoke(
                                "RiftPulse feed paused (HTTP " + status + "). Retrying..."));
                        }
                    }
                }
            }
            catch (Exception exception)
            {
                var detail = exception is TaskCanceledException
                    ? "RiftPulse feed request timed out."
                    : "Could not reach the RiftPulse feed.";

                Debug.LogWarning("[RiftPulse] PCVR device chat feed poll failed: " + exception.Message);
                _retryDelaySeconds = Math.Min(30f, Math.Max(3f, _retryDelaySeconds * 2f));

                PendingMainThread.Enqueue(() => FeedStatus?.Invoke(detail + " Retrying..."));
            }
            finally
            {
                _requestInFlight = false;
            }
        }
    }
}
