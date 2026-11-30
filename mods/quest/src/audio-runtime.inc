// RiftPulse device-side TTS and Sound Alerts. Included by each Quest version's
// main.cpp so version-specific IL2CPP/NDK dependencies remain isolated.
#include "UnityEngine/AudioClip.hpp"
#include "UnityEngine/AudioSource.hpp"
#include "UnityEngine/AndroidJavaClass.hpp"
#include "UnityEngine/AndroidJavaObject.hpp"
#include "beatsaber-hook/shared/utils/typedefs-array.hpp"
#ifdef UNITY_6
#include "beatsaber-hook/shared/types.hpp"
#else
#include "beatsaber-hook/shared/utils/il2cpp-utils-boxing.hpp"
#include "System/Single.hpp"
#include "System/Int32.hpp"
#endif

#include <unordered_map>
#include <unordered_set>
#include <cstdio>


#ifdef UNITY_6
static System::Object* BoxWorldAudioValue(float_t value) {
  return reinterpret_cast<System::Object*>(i2c::to_object<true>(value, false));
}
static System::Object* BoxWorldAudioValue(int32_t value) {
  return reinterpret_cast<System::Object*>(i2c::to_object<true>(value, false));
}
#else
// Box primitive values directly through the IL2CPP runtime API. This Hook
// version's generic Box<T> overload leaves primitive wrappers unresolved.
static System::Object* BoxWorldAudioValue(float_t value) {
  auto* klass = il2cpp_functions::class_from_name(
      il2cpp_functions::get_corlib(), "System", "Single");
  if (!klass) return nullptr;
  return reinterpret_cast<System::Object*>(il2cpp_functions::value_box(klass, &value));
}
static System::Object* BoxWorldAudioValue(int32_t value) {
  auto* klass = il2cpp_functions::class_from_name(
      il2cpp_functions::get_corlib(), "System", "Int32");
  if (!klass) return nullptr;
  return reinterpret_cast<System::Object*>(il2cpp_functions::value_box(klass, &value));
}
#endif
static std::string worldAudioConfigJson;
static std::string worldAudioEntitlementLabel;
static bool worldAudioConfigRequestInFlight = false;
static bool worldAudioFeedBaseline = false;
static float worldAudioNextConfigRefresh = 0.0f;
static float worldAudioNextSpeechAt = 0.0f;
static UnityEngine::AudioSource* worldAudioAlertSource = nullptr;
static UnityEngine::AudioSource* worldAudioTtsSource = nullptr;
static UnityEngine::AudioClip* worldAudioDefaultPing = nullptr;
static UnityEngine::AndroidJavaObject* worldAudioTts = nullptr;
static std::string worldAudioTtsLanguage;
static std::unordered_set<std::string> worldAudioSeenIds;
static std::vector<std::string> worldAudioSeenOrder;
static std::vector<std::string> worldAudioPendingMessages;
static std::unordered_map<std::string, UnityEngine::AudioClip*> worldAudioClipCache;
static std::unordered_set<std::string> worldAudioAssetLoads;
static std::unordered_map<std::string, std::vector<float>> worldAudioPendingVolumes;

static std::string AudioJsonObject(const std::string& json, const std::string& key) {
  const auto marker = "\"" + key + "\"";
  const auto found = json.find(marker);
  if (found == std::string::npos) return {};
  const auto colon = json.find(':', found + marker.size());
  if (colon == std::string::npos) return {};
  const auto start = json.find('{', colon + 1);
  if (start == std::string::npos) return {};
  const auto end = FindMatchingJsonObjectEnd(json, start);
  if (end == std::string::npos || end < start) return {};
  return json.substr(start, end - start + 1);
}

static bool AudioJsonBool(const std::string& json, const std::string& key, bool fallback) {
  const std::regex expression("\"" + key + "\"\\s*:\\s*(true|false)");
  std::smatch match;
  if (!std::regex_search(json, match, expression) || match.size() < 2) return fallback;
  return match[1].str() == "true";
}

static float AudioJsonFloat(const std::string& json, const std::string& key, float fallback) {
  return std::clamp(JsonNumber(json, key, fallback), 0.0f, 2.0f);
}

static std::string AudioProfileJson(const std::string& provider, const std::string& part) {
  const auto config = AudioJsonObject(worldAudioConfigJson, "config");
  const auto defaults = AudioJsonObject(config, "defaults");
  const auto platformOverrides = AudioJsonObject(config, "platformOverrides");
  const auto providerOverride = AudioJsonObject(platformOverrides, provider);
  const auto overridePart = AudioJsonObject(providerOverride, part);
  if (!overridePart.empty()) return overridePart;
  return AudioJsonObject(defaults, part);
}

static UnityEngine::AudioSource* EnsureWorldAudioSource(UnityEngine::AudioSource*& source,
                                                        const std::string& name) {
  if (source) return source;
  auto* object = UnityEngine::GameObject::New_ctor(StringW(name));
  if (!object) return nullptr;
  UnityEngine::Object::DontDestroyOnLoad(object);
  source = object->AddComponent<UnityEngine::AudioSource*>();
  if (!source) {
    UnityEngine::Object::Destroy(object);
    return nullptr;
  }
  source->set_playOnAwake(false);
  source->set_loop(false);
  source->set_spatialBlend(0.0f);
  source->set_volume(1.0f);
  return source;
}

static UnityEngine::AudioClip* MakeWorldAudioClip(
    const std::string& name, const std::vector<uint8_t>& waveBytes) {
  if (waveBytes.size() < 44 || waveBytes.size() > 10 * 1024 * 1024) return nullptr;
  auto ascii = [&waveBytes](size_t offset) {
    return std::string(reinterpret_cast<const char*>(waveBytes.data() + offset), 4);
  };
  auto u16 = [&waveBytes](size_t offset) -> uint16_t {
    return static_cast<uint16_t>(waveBytes[offset]) |
           (static_cast<uint16_t>(waveBytes[offset + 1]) << 8);
  };
  auto u32 = [&waveBytes](size_t offset) -> uint32_t {
    return static_cast<uint32_t>(waveBytes[offset]) |
           (static_cast<uint32_t>(waveBytes[offset + 1]) << 8) |
           (static_cast<uint32_t>(waveBytes[offset + 2]) << 16) |
           (static_cast<uint32_t>(waveBytes[offset + 3]) << 24);
  };
  if (ascii(0) != "RIFF" || ascii(8) != "WAVE") return nullptr;
  uint16_t format = 0, channels = 0, bits = 0;
  uint32_t sampleRate = 0;
  size_t dataOffset = 0, dataLength = 0;
  for (size_t offset = 12; offset + 8 <= waveBytes.size();) {
    const auto size = static_cast<size_t>(u32(offset + 4));
    const auto start = offset + 8;
    if (size > waveBytes.size() - start) return nullptr;
    const auto chunk = ascii(offset);
    if (chunk == "fmt ") {
      if (size < 16) return nullptr;
      format = u16(start);
      channels = u16(start + 2);
      sampleRate = u32(start + 4);
      bits = u16(start + 14);
    } else if (chunk == "data") {
      dataOffset = start;
      dataLength = size;
    }
    offset = start + size + (size & 1);
  }
  if (format != 1 || (channels != 1 && channels != 2) || bits != 16
      || sampleRate < 8000 || sampleRate > 48000 || dataOffset == 0
      || dataLength < 2 || dataLength % (channels * 2) != 0) return nullptr;
  const auto sampleCount = dataLength / 2;
  const auto frameCount = sampleCount / channels;
  if (frameCount == 0 || frameCount > sampleRate * 15) return nullptr;

  auto samples = ArrayW<float_t>(static_cast<int32_t>(sampleCount));
  for (size_t i = 0; i < sampleCount; ++i) {
    const size_t offset = dataOffset + i * 2;
    const int16_t pcm = static_cast<int16_t>(
        static_cast<uint16_t>(waveBytes[offset]) |
        (static_cast<uint16_t>(waveBytes[offset + 1]) << 8));
    samples[static_cast<int32_t>(i)] = static_cast<float_t>(pcm) / 32768.0f;
  }
  auto clip = UnityEngine::AudioClip::Create(
      StringW(name), static_cast<int32_t>(frameCount),
      static_cast<int32_t>(channels), static_cast<int32_t>(sampleRate), false, false);
  if (!clip || !clip->SetData(samples, 0)) return nullptr;
  return clip;
}

static std::vector<uint8_t> DecodeWorldAudioBase64(const std::string& encoded) {
  static const std::string alphabet =
      "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
  std::vector<uint8_t> output;
  output.reserve(encoded.size() * 3 / 4);
  uint32_t buffer = 0;
  int bits = 0;
  for (const unsigned char ch : encoded) {
    if (ch == '=') break;
    if (std::isspace(ch)) continue;
    const auto value = alphabet.find(static_cast<char>(ch));
    if (value == std::string::npos) return {};
    buffer = (buffer << 6) | static_cast<uint32_t>(value);
    bits += 6;
    if (bits >= 8) {
      bits -= 8;
      output.push_back(static_cast<uint8_t>((buffer >> bits) & 0xff));
    }
    if (output.size() > 10 * 1024 * 1024) return {};
  }
  return output;
}

static std::string WorldAudioCachePath(const std::string& assetId) {
  return RiftPulseDataFile("audio-" + assetId + ".wav");
}

static void PlayWorldAudioClip(UnityEngine::AudioClip* clip, float volume,
                               UnityEngine::AudioSource* source) {
  if (!clip || !source) return;
  source->PlayOneShot(clip, std::clamp(volume, 0.0f, 1.0f));
}

static void PlayWorldDefaultPing(float volume) {
  if (!worldAudioDefaultPing) {
    constexpr int32_t sampleRate = 24000;
    constexpr int32_t count = 3600;
    auto samples = ArrayW<float_t>(count);
    for (int32_t i = 0; i < count; ++i) {
      const float t = static_cast<float>(i) / sampleRate;
      const float envelope = std::min(1.0f, i / 120.0f) *
          std::clamp((count - i) / 500.0f, 0.0f, 1.0f);
      const float frequency = i < count / 2 ? 880.0f : 1320.0f;
      samples[i] = std::sin(2.0f * 3.14159265f * frequency * t) * envelope * 0.20f;
    }
    auto clip = UnityEngine::AudioClip::Create(
        StringW("RiftPulse Default Ping"), count, 1, sampleRate, false, false);
    if (clip && clip->SetData(samples, 0)) worldAudioDefaultPing = clip;
  }
  EnsureWorldAudioSource(worldAudioAlertSource, "RiftPulse Event Audio");
  PlayWorldAudioClip(worldAudioDefaultPing, volume, worldAudioAlertSource);
}

static bool WorldAudioBlockedWord(const std::string& ttsJson, const std::string& text) {
  const auto marker = ttsJson.find("\"blockedWords\"");
  if (marker == std::string::npos) return false;
  const auto start = ttsJson.find('[', marker);
  const auto end = start == std::string::npos ? std::string::npos : ttsJson.find(']', start);
  if (end == std::string::npos) return false;
  const auto array = ttsJson.substr(start + 1, end - start - 1);
  const std::regex wordExpression("\"((?:\\\\.|[^\"\\\\])*)\"");
  for (std::sregex_iterator it(array.begin(), array.end(), wordExpression), last; it != last; ++it) {
    auto word = (*it)[1].str();
    if (word.empty()) continue;
    std::transform(word.begin(), word.end(), word.begin(),
        [](unsigned char ch) { return static_cast<char>(std::tolower(ch)); });
    std::string lowered = text;
    std::transform(lowered.begin(), lowered.end(), lowered.begin(),
        [](unsigned char ch) { return static_cast<char>(std::tolower(ch)); });
    if (lowered.find(word) != std::string::npos) return true;
  }
  return false;
}

static bool EnsureWorldAndroidTts(const std::string& language, float rate, float pitch) {
  try {
    if (!worldAudioTts) {
      auto* unityPlayer = UnityEngine::AndroidJavaClass::New_ctor(
          StringW("com.unity3d.player.UnityPlayer"));
      if (!unityPlayer) return false;
      auto* activity = unityPlayer->GetStatic<UnityEngine::AndroidJavaObject*>(
          StringW("currentActivity"));
      if (!activity) return false;
      auto args = ArrayW<System::Object*>(2);
      args[0] = activity;
      args[1] = nullptr;
      worldAudioTts = UnityEngine::AndroidJavaObject::New_ctor(
          StringW("android.speech.tts.TextToSpeech"), args);
      if (!worldAudioTts) return false;
    }
    if (worldAudioTtsLanguage != language) {
      const std::string languageTag = language.empty() ? "en-US" : language;
      const auto separator = languageTag.find('-');
      const auto languageCode = languageTag.substr(0, separator);
      const auto countryCode = separator == std::string::npos ? std::string{} : languageTag.substr(separator + 1);
      auto localeArgs = ArrayW<StringW>(2);
      localeArgs[0] = StringW(languageCode);
      localeArgs[1] = StringW(countryCode);
      auto* locale = UnityEngine::AndroidJavaObject::New_ctor(
          StringW("java.util.Locale"), localeArgs);
      if (locale) {
        auto languageArgs = ArrayW<UnityEngine::AndroidJavaObject*>(1);
        languageArgs[0] = locale;
        const auto languageResult = worldAudioTts->Call<int32_t>(StringW("setLanguage"), languageArgs);
        if (languageResult < 0) return false;
      }
      worldAudioTtsLanguage = language;
    }
    auto rateArgs = ArrayW<float_t>(1);
    rateArgs[0] = std::clamp(rate, 0.5f, 2.0f);
    worldAudioTts->Call(StringW("setSpeechRate"), rateArgs);
    auto pitchArgs = ArrayW<float_t>(1);
    pitchArgs[0] = std::clamp(pitch, 0.5f, 2.0f);
    worldAudioTts->Call(StringW("setPitch"), pitchArgs);
    return true;
  } catch (...) {
    worldAudioTts = nullptr;
    return false;
  }
}

static void SpeakWorldAudioText(const std::string& message, const std::string& language,
                                float rate, float pitch, float volume) {
  if (message.empty()) return;
  if (!EnsureWorldAndroidTts(language, rate, pitch)) return;
  try {
    ArrayW<StringW> emptyBundleArgs;
    auto* bundle = UnityEngine::AndroidJavaObject::New_ctor(
        StringW("android.os.Bundle"), emptyBundleArgs);
    if (bundle) {
      auto volumeArgs = ArrayW<System::Object*>(2);
      const StringW volumeKey("volume");
      volumeArgs[0] = reinterpret_cast<System::Object*>(volumeKey.convert());
      volumeArgs[1] = BoxWorldAudioValue(std::clamp(volume, 0.0f, 1.0f));
      bundle->Call(StringW("putFloat"), volumeArgs);
    }
    auto speakArgs = ArrayW<System::Object*>(4);
    const StringW speechText(message);
    speakArgs[0] = reinterpret_cast<System::Object*>(speechText.convert());
    speakArgs[1] = BoxWorldAudioValue(0); // TextToSpeech.QUEUE_FLUSH: latest utterance replaces an older queued one.
    speakArgs[2] = bundle;
    const StringW utteranceId("riftpulse-" + std::to_string(static_cast<uint64_t>(UnityEngine::Time::get_realtimeSinceStartup() * 1000.0f)));
    speakArgs[3] = reinterpret_cast<System::Object*>(utteranceId.convert());
    worldAudioTts->Call<int32_t>(StringW("speak"), speakArgs);
  } catch (...) {
    worldAudioTts = nullptr;
  }
}

static void ProcessWorldAudioMessage(const std::string& object) {
  const auto provider = ReadJsonStringField(object, "provider");
  auto sender = ReadJsonStringField(object, "senderName");
  if (sender.empty()) sender = ReadJsonStringField(object, "displayName");
  const auto text = ReadJsonStringField(object, "text");
  const auto eventKind = ReadJsonStringField(object, "eventKind");
  const bool isEvent = !eventKind.empty();

  const auto tts = AudioProfileJson(provider, "tts");
  if (!tts.empty() && AudioJsonBool(tts, "enabled", false)
      && AudioJsonBool(tts, isEvent ? "speakEvents" : "speakChat", false)) {
    const auto now = UnityEngine::Time::get_realtimeSinceStartup();
    const float cooldown = std::clamp(JsonNumber(tts, "cooldownMs", 1800.0f), 500.0f, 15000.0f) / 1000.0f;
    if (now >= worldAudioNextSpeechAt && !WorldAudioBlockedWord(tts, text)) {
      worldAudioNextSpeechAt = now + cooldown;
      auto spoken = sender.empty() ? text : sender + (isEvent ? " " : " says ") + text;
      const auto maximum = static_cast<size_t>(
          std::clamp(JsonNumber(tts, "maxChars", 160.0f), 40.0f, 240.0f));
      if (spoken.size() > maximum) spoken = spoken.substr(0, maximum);
      EnsureWorldAudioSource(worldAudioTtsSource, "RiftPulse Text To Speech");
      SpeakWorldAudioText(spoken,
          ReadJsonStringField(tts, "language").empty() ? "en-US" : ReadJsonStringField(tts, "language"),
          AudioJsonFloat(tts, "rate", 1.0f),
          AudioJsonFloat(tts, "pitch", 1.0f),
          std::clamp(JsonNumber(tts, "volume", 0.8f), 0.0f, 1.0f));
    }
  }

  if (!isEvent) return;
  const auto sounds = AudioProfileJson(provider, "soundAlerts");
  if (sounds.empty() || !AudioJsonBool(sounds, "enabled", false)) return;
  const auto events = AudioJsonObject(sounds, "events");
  const auto event = AudioJsonObject(events, eventKind);
  if (event.empty() || !AudioJsonBool(event, "enabled", false)) return;
  const float volume = std::clamp(JsonNumber(sounds, "volume", 0.8f), 0.0f, 1.0f) *
      std::clamp(JsonNumber(event, "volume", 1.0f), 0.0f, 1.0f);
  const auto assetId = ReadJsonStringField(event, "assetId");
  // No assigned asset means no alert sound is played.
  if (assetId.empty()) return;

  auto cached = worldAudioClipCache.find(assetId);
  if (cached != worldAudioClipCache.end()) {
    EnsureWorldAudioSource(worldAudioAlertSource, "RiftPulse Event Audio");
    PlayWorldAudioClip(cached->second, volume, worldAudioAlertSource);
    return;
  }
  auto& pending = worldAudioPendingVolumes[assetId];
  pending.push_back(volume);
  if (worldAudioAssetLoads.contains(assetId)) return;

  const auto path = WorldAudioCachePath(assetId);
  std::vector<uint8_t> cachedBytes;
  {
    std::ifstream input(path, std::ios::binary);
    if (input) cachedBytes.assign(std::istreambuf_iterator<char>(input), std::istreambuf_iterator<char>());
  }
  if (!cachedBytes.empty()) {
    auto* clip = MakeWorldAudioClip("RiftPulse " + assetId, cachedBytes);
    if (clip) {
      worldAudioClipCache[assetId] = clip;
      EnsureWorldAudioSource(worldAudioAlertSource, "RiftPulse Event Audio");
      for (const auto pendingVolume : pending)
        PlayWorldAudioClip(clip, pendingVolume, worldAudioAlertSource);
      worldAudioPendingVolumes.erase(assetId);
      return;
    }
  }

  worldAudioAssetLoads.insert(assetId);
  auto* request = CreateGetRequest(
      std::string(API_BASE) + "/device/audio/assets/" + assetId + "?encoding=base64",
      deviceCredential);
  if (!request || !SendAsync(request, [assetId, path](int64_t status, const std::string& body) {
        worldAudioAssetLoads.erase(assetId);
        const auto encoded = ReadJsonStringField(body, "contentBase64");
        auto bytes = DecodeWorldAudioBase64(encoded);
        if (status < 200 || status >= 300 || bytes.empty()) {
          worldAudioPendingVolumes.erase(assetId);
          return;
        }
        {
          std::ofstream output(path, std::ios::binary | std::ios::trunc);
          if (output) output.write(reinterpret_cast<const char*>(bytes.data()), static_cast<std::streamsize>(bytes.size()));
        }
        auto* clip = MakeWorldAudioClip("RiftPulse " + assetId, bytes);
        if (!clip) {
          worldAudioPendingVolumes.erase(assetId);
          return;
        }
        worldAudioClipCache[assetId] = clip;
        EnsureWorldAudioSource(worldAudioAlertSource, "RiftPulse Event Audio");
        auto waiting = worldAudioPendingVolumes.find(assetId);
        if (waiting != worldAudioPendingVolumes.end()) {
          for (const auto pendingVolume : waiting->second)
            PlayWorldAudioClip(clip, pendingVolume, worldAudioAlertSource);
          worldAudioPendingVolumes.erase(waiting);
        }
      })) {
    worldAudioAssetLoads.erase(assetId);
    worldAudioPendingVolumes.erase(assetId);
  }
}

static void ProcessWorldChatAudioFeed(const std::string& response) {
  const auto marker = response.find("\"messages\"");
  const auto arrayStart = marker == std::string::npos ? std::string::npos : response.find('[', marker);
  const auto arrayEnd = FindMatchingJsonArrayEnd(response, arrayStart);
  if (arrayStart == std::string::npos || arrayEnd == std::string::npos) return;
  std::vector<std::pair<std::string, std::string>> entries;
  size_t cursor = arrayStart + 1;
  while (cursor < arrayEnd) {
    while (cursor < arrayEnd && (std::isspace(static_cast<unsigned char>(response[cursor])) || response[cursor] == ',')) ++cursor;
    const auto start = response.find('{', cursor);
    if (start == std::string::npos || start >= arrayEnd) break;
    const auto end = FindMatchingJsonObjectEnd(response, start);
    if (end == std::string::npos || end > arrayEnd) break;
    auto object = response.substr(start, end - start + 1);
    cursor = end + 1;
    auto id = ReadJsonStringField(object, "id");
    if (id.empty()) continue;
    if (worldAudioSeenIds.contains(id)) continue;
    worldAudioSeenIds.insert(id);
    worldAudioSeenOrder.push_back(id);
    entries.push_back({ReadJsonStringField(object, "receivedAt"), std::move(object)});
  }
  while (worldAudioSeenOrder.size() > 400) {
    worldAudioSeenIds.erase(worldAudioSeenOrder.front());
    worldAudioSeenOrder.erase(worldAudioSeenOrder.begin());
  }
  if (!worldAudioFeedBaseline) {
    worldAudioFeedBaseline = true;
    return;
  }
  std::stable_sort(entries.begin(), entries.end(),
      [](const auto& left, const auto& right) { return left.first < right.first; });
  for (const auto& entry : entries) {
    if (worldAudioConfigJson.empty()) {
      if (worldAudioPendingMessages.size() >= 32) worldAudioPendingMessages.erase(worldAudioPendingMessages.begin());
      worldAudioPendingMessages.push_back(entry.second);
    }
    else ProcessWorldAudioMessage(entry.second);
  }
}

static void RefreshWorldAudioConfig() {
  if (worldAudioConfigRequestInFlight || !isPaired || deviceCredential.empty()) return;
  worldAudioConfigRequestInFlight = true;
  auto* request = CreateGetRequest(
      std::string(API_BASE) + "/device/audio/config", deviceCredential);
  if (!request || !SendAsync(request, [](int64_t status, const std::string& body) {
        worldAudioConfigRequestInFlight = false;
        worldAudioNextConfigRefresh = UnityEngine::Time::get_realtimeSinceStartup() +
            (status >= 200 && status < 300 ? 60.0f : 20.0f);
        if (status < 200 || status >= 300 || body.find("\"config\"") == std::string::npos) return;
        worldAudioConfigJson = body;
        const auto tier = ReadJsonStringField(body, "tier");
        const bool hasTtsPass = AudioJsonBool(body, "hasTtsPass", false);
        const std::string planLabel = tier == "premium" ? "ACCOUNT PLAN: PREMIUM"
            : hasTtsPass ? "ACCOUNT PLAN: 24H TTS PASS" : "ACCOUNT PLAN: FREE";
        if (planLabel != worldAudioEntitlementLabel) {
          worldAudioEntitlementLabel = planLabel;
          SetAccountPlanStatus(planLabel);
        }
        for (const auto& message : worldAudioPendingMessages)
          ProcessWorldAudioMessage(message);
        worldAudioPendingMessages.clear();
      })) {
    worldAudioConfigRequestInFlight = false;
    worldAudioNextConfigRefresh = UnityEngine::Time::get_realtimeSinceStartup() + 10.0f;
  }
}

static void UpdateWorldAudioRuntime() {
  // Feed polling is already the mod's existing 3-second cadence. Configuration
  // refresh is much slower, and clips are stored locally after their first R2 read.
  if (UnityEngine::Time::get_realtimeSinceStartup() >= worldAudioNextConfigRefresh)
    RefreshWorldAudioConfig();
}
