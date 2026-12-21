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
#include <deque>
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
static bool worldAudioModuleEnabled = true;
static bool worldAudioConfigRequestInFlight = false;
static bool worldAudioFeedBaseline = false;
static float worldAudioNextConfigRefresh = 0.0f;
static float worldAudioNextSpeechAt = 0.0f;
static UnityEngine::AudioSource* worldAudioAlertSource = nullptr;
static UnityEngine::AudioSource* worldAudioTtsSource = nullptr;
static UnityEngine::AudioClip* worldAudioDefaultPing = nullptr;
static UnityEngine::AndroidJavaObject* worldAudioTts = nullptr;
static std::string worldAudioTtsLanguage;
static float worldAudioTtsReadyAt = 0.0f;
struct WorldPendingSpeech { std::string message; std::string language; float rate; float pitch; float volume; };
static std::deque<WorldPendingSpeech> worldAudioPendingSpeech;
static std::unordered_set<std::string> worldAudioSeenIds;
static std::vector<std::string> worldAudioSeenOrder;
static std::vector<std::string> worldAudioPendingMessages;
static std::unordered_map<std::string, UnityEngine::AudioClip*> worldAudioClipCache;
static std::unordered_set<std::string> worldAudioAssetLoads;
static std::unordered_map<std::string, std::vector<float>> worldAudioPendingVolumes;
static bool worldTtsFeatureEnabled = false;
static bool worldAudioTtsPreviewBaseline = false;
static bool worldAudioSoundPreviewBaseline = false;
static std::string worldAudioLastSoundPreviewId;
static std::string worldAudioLastTtsPreviewId;
static bool worldSoundAlertsFeatureEnabled = false;
static float worldAudioTtsRetryAt = 0.0f;
static bool worldAudioPreloadRunning = false;
static std::vector<std::string> worldAudioPreloadQueue;
static void DownloadNextWorldAudioAsset();
static float GetWorldTtsSetting(const std::string& field, float fallback);
static void TestWorldAudioTtsPreview();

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

      // Android binds this service asynchronously. Do not call setLanguage or
      // speak on the same frame as construction; keep the first speech queued.
      worldAudioTtsLanguage.clear();
      worldAudioTtsReadyAt = UnityEngine::Time::get_realtimeSinceStartup() + 1.5f;
      worldAudioTtsRetryAt = worldAudioTtsReadyAt;
      return false;
    }

    const float now = UnityEngine::Time::get_realtimeSinceStartup();
    if (now < worldAudioTtsReadyAt || now < worldAudioTtsRetryAt) return false;

    const std::string languageTag = language.empty() ? "en-US" : language;
    if (worldAudioTtsLanguage != languageTag) {
      const auto separator = languageTag.find('-');
      const auto languageCode = languageTag.substr(0, separator);
      const auto countryCode = separator == std::string::npos ? std::string{} : languageTag.substr(separator + 1);
      auto localeArgs = ArrayW<StringW>(2);
      localeArgs[0] = StringW(languageCode);
      localeArgs[1] = StringW(countryCode);
      auto* locale = UnityEngine::AndroidJavaObject::New_ctor(
          StringW("java.util.Locale"), localeArgs);
      if (!locale) {
        worldAudioTtsRetryAt = now + 1.0f;
        return false;
      }
      auto languageArgs = ArrayW<UnityEngine::AndroidJavaObject*>(1);
      languageArgs[0] = locale;
      const auto languageResult = worldAudioTts->Call<int32_t>(StringW("setLanguage"), languageArgs);
      if (languageResult < 0) {
        // The Java service may still be binding. Retry without dropping speech.
        worldAudioTtsRetryAt = now + 1.0f;
        return false;
      }
      worldAudioTtsLanguage = languageTag;
    }

    auto rateArgs = ArrayW<float_t>(1);
    rateArgs[0] = std::clamp(rate, 0.5f, 2.0f);
    worldAudioTts->Call(StringW("setSpeechRate"), rateArgs);
    auto pitchArgs = ArrayW<float_t>(1);
    pitchArgs[0] = std::clamp(pitch, 0.5f, 2.0f);
    worldAudioTts->Call(StringW("setPitch"), pitchArgs);
    worldAudioTtsRetryAt = 0.0f;
    return true;
  } catch (...) {
    worldAudioTts = nullptr;
    worldAudioTtsLanguage.clear();
    worldAudioTtsReadyAt = 0.0f;
    worldAudioTtsRetryAt = UnityEngine::Time::get_realtimeSinceStartup() + 1.5f;
    return false;
  }
}
static bool DispatchWorldAndroidSpeech(const WorldPendingSpeech& pending) {
  if (!worldAudioTts) return false;
  try {
    ArrayW<StringW> emptyBundleArgs;
    auto* bundle = UnityEngine::AndroidJavaObject::New_ctor(
        StringW("android.os.Bundle"), emptyBundleArgs);
    if (bundle) {
      auto volumeArgs = ArrayW<System::Object*>(2);
      const StringW volumeKey("volume");
      volumeArgs[0] = reinterpret_cast<System::Object*>(volumeKey.convert());
      volumeArgs[1] = BoxWorldAudioValue(std::clamp(pending.volume, 0.0f, 1.0f));
      bundle->Call(StringW("putFloat"), volumeArgs);
    }
    auto speakArgs = ArrayW<System::Object*>(4);
    const StringW speechText(pending.message);
    speakArgs[0] = reinterpret_cast<System::Object*>(speechText.convert());
    speakArgs[1] = BoxWorldAudioValue(1); // TextToSpeech.QUEUE_ADD.
    speakArgs[2] = bundle;
    const StringW utteranceId("riftpulse-" + std::to_string(
        static_cast<uint64_t>(UnityEngine::Time::get_realtimeSinceStartup() * 1000.0f)));
    speakArgs[3] = reinterpret_cast<System::Object*>(utteranceId.convert());
    const auto speakResult = worldAudioTts->Call<int32_t>(StringW("speak"), speakArgs);
    if (speakResult == 0) return true;
    worldAudioTtsLanguage.clear();
    worldAudioTtsRetryAt = UnityEngine::Time::get_realtimeSinceStartup() + 1.0f;
    return false;
  } catch (...) {
    worldAudioTts = nullptr;
    worldAudioTtsLanguage.clear();
    worldAudioTtsReadyAt = 0.0f;
    worldAudioTtsRetryAt = UnityEngine::Time::get_realtimeSinceStartup() + 1.5f;
    return false;
  }
}

static void SpeakWorldAudioText(const std::string& message, const std::string& language,
                                float rate, float pitch, float volume) {
  if (message.empty()) return;
  WorldPendingSpeech pending{
      message, language.empty() ? "en-US" : language, rate, pitch, volume};

  // Preserve FIFO order whenever the Android service is still starting or
  // a previous utterance is waiting to be retried.
  if (!worldAudioPendingSpeech.empty() ||
      !EnsureWorldAndroidTts(pending.language, pending.rate, pending.pitch) ||
      !DispatchWorldAndroidSpeech(pending)) {
    if (worldAudioPendingSpeech.size() >= 16)
      worldAudioPendingSpeech.erase(worldAudioPendingSpeech.begin());
    worldAudioPendingSpeech.push_back(pending);
  }
}

static void FlushWorldAudioPendingSpeech() {
  size_t dispatched = 0;
  while (!worldAudioPendingSpeech.empty() && dispatched < 4) {
    const auto pending = worldAudioPendingSpeech.front();
    if (!EnsureWorldAndroidTts(pending.language, pending.rate, pending.pitch))
      return;
    if (!DispatchWorldAndroidSpeech(pending))
      return;
    worldAudioPendingSpeech.erase(worldAudioPendingSpeech.begin());
    ++dispatched;
  }
}
static void ProcessWorldAudioMessage(const std::string& object, bool skipTts = false) {
  if (!worldAudioModuleEnabled) return;
  const auto provider = ReadJsonStringField(object, "provider");
  auto sender = ReadJsonStringField(object, "senderName");
  if (sender.empty()) sender = ReadJsonStringField(object, "displayName");
  const auto text = ReadJsonStringField(object, "text");
  const auto eventKind = ReadJsonStringField(object, "eventKind");
  const bool isEvent = !eventKind.empty();
  // TTS is synthesized and played by the paired Quest client. The website
  // stores voice preferences only; it must never speak live chat itself.
  const auto tts = AudioProfileJson(provider, "tts");
  const bool shouldSpeak = !tts.empty() && AudioJsonBool(tts, "enabled", false) &&
      AudioJsonBool(tts, isEvent ? "speakEvents" : "speakChat", false);
  if (!skipTts && shouldSpeak && !text.empty()) {
    std::string cleanText;
    cleanText.reserve(text.size());
    bool insideTag = false;
    bool pendingSpace = false;
    for (const auto character : text) {
      if (character == '<') { insideTag = true; continue; }
      if (character == '>') { insideTag = false; pendingSpace = true; continue; }
      if (insideTag) continue;
      if (std::isspace(static_cast<unsigned char>(character))) {
        pendingSpace = !cleanText.empty();
        continue;
      }
      if (pendingSpace) cleanText.push_back(' ');
      pendingSpace = false;
      cleanText.push_back(character);
    }
    if (!cleanText.empty() && !WorldAudioBlockedWord(tts, cleanText)) {
      const float now = UnityEngine::Time::get_realtimeSinceStartup();
      const float cooldown = std::clamp(JsonNumber(tts, "cooldownMs", 1800.0f), 500.0f, 15000.0f) / 1000.0f;
      if (now >= worldAudioNextSpeechAt) {
        std::string spoken = isEvent ? sender + " " + cleanText : sender + " says " + cleanText;
        const auto maximum = std::clamp(static_cast<int>(JsonNumber(tts, "maxChars", 160.0f)), 40, 240);
        if (spoken.size() > static_cast<size_t>(maximum)) {
          spoken.resize(static_cast<size_t>(maximum - 3));
          spoken += "...";
        }
        auto language = ReadJsonStringField(tts, "language");
        if (language.empty()) language = "en-US";
        SpeakWorldAudioText(spoken, language,
            AudioJsonFloat(tts, "rate", 1.0f),
            AudioJsonFloat(tts, "pitch", 1.0f),
            AudioJsonFloat(tts, "volume", 0.8f));
        worldAudioNextSpeechAt = now + cooldown;
      }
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
        worldAudioModuleEnabled = AudioJsonBool(body, "moduleEnabled", true);
        const auto config = AudioJsonObject(body, "config");
        const auto defaults = AudioJsonObject(config, "defaults");
        worldTtsFeatureEnabled = AudioJsonBool(AudioJsonObject(defaults, "tts"), "enabled", false);
         const auto previewId = ReadJsonStringField(body, "deviceTtsPreviewId");
         if (!worldAudioTtsPreviewBaseline) {
           worldAudioTtsPreviewBaseline = true;
           worldAudioLastTtsPreviewId = previewId;
         } else if (!previewId.empty() && previewId != worldAudioLastTtsPreviewId) {
           worldAudioLastTtsPreviewId = previewId;
           if (worldAudioModuleEnabled && worldTtsFeatureEnabled)
             TestWorldAudioTtsPreview();
         }
        worldSoundAlertsFeatureEnabled = AudioJsonBool(AudioJsonObject(defaults, "soundAlerts"), "enabled", false);
         const auto soundPreviewId = ReadJsonStringField(body, "deviceSoundPreviewId");
         if (!worldAudioSoundPreviewBaseline) {
           worldAudioSoundPreviewBaseline = true;
           worldAudioLastSoundPreviewId = soundPreviewId;
         } else if (!soundPreviewId.empty() && soundPreviewId != worldAudioLastSoundPreviewId) {
           worldAudioLastSoundPreviewId = soundPreviewId;
           if (worldAudioModuleEnabled) {
             auto provider = ReadJsonStringField(body, "deviceSoundPreviewProvider");
             auto eventKind = ReadJsonStringField(body, "deviceSoundPreviewEventKind");
             if (provider.empty()) provider = "default";
             if (!eventKind.empty()) {
               const std::string preview = "{\"provider\":\"" + provider + "\",\"senderName\":\"RiftPulse\",\"text\":\"Sound alert preview\",\"eventKind\":\"" + eventKind + "\"}";
               ProcessWorldAudioMessage(preview, true);
             }
           }
         }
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
  FlushWorldAudioPendingSpeech();
  // Feed polling is already the mod's existing 3-second cadence. Configuration
  // refresh is much slower, and clips are stored locally after their first R2 read.
  if (UnityEngine::Time::get_realtimeSinceStartup() >= worldAudioNextConfigRefresh)
    RefreshWorldAudioConfig();
  if (worldAudioPreloadRunning && !requestInFlight)
    DownloadNextWorldAudioAsset();
}

static void ForceRefreshWorldAudioConfig() {
  worldAudioNextConfigRefresh = 0.0f;
  RefreshWorldAudioConfig();
}

static void TestWorldAudioTtsPreview() {
  if (!worldTtsFeatureEnabled) {
    SetStatus("Enable TTS in the in-game module settings before testing the preview.");
    return;
  }
  const auto ttsJson = AudioProfileJson("twitch", "tts");
  const auto language = ReadJsonStringField(ttsJson, "language");
  SpeakWorldAudioText("This is a RiftPulse TTS preview",
      language.empty() ? "en-US" : language,
      GetWorldTtsSetting("rate", 1.0f),
      GetWorldTtsSetting("pitch", 1.0f),
      GetWorldTtsSetting("volume", 0.8f));
  SetStatus("Playing the RiftPulse TTS preview in Beat Saber.");
}

static void DownloadNextWorldAudioAsset() {
  if (!worldAudioPreloadRunning || requestInFlight) return;
  while (!worldAudioPreloadQueue.empty()) {
    const auto assetId = worldAudioPreloadQueue.front();
    worldAudioPreloadQueue.erase(worldAudioPreloadQueue.begin());
    if (worldAudioClipCache.contains(assetId)) continue;
    const auto path = WorldAudioCachePath(assetId);
    {
      std::ifstream input(path, std::ios::binary);
      if (input) {
        std::vector<uint8_t> bytes((std::istreambuf_iterator<char>(input)), std::istreambuf_iterator<char>());
        auto* clip = MakeWorldAudioClip("RiftPulse " + assetId, bytes);
        if (clip) {
          worldAudioClipCache[assetId] = clip;
          continue;
        }
      }
    }
    if (worldAudioAssetLoads.contains(assetId)) continue;
    worldAudioAssetLoads.insert(assetId);
    requestInFlight = true;
    auto* request = CreateGetRequest(
        std::string(API_BASE) + "/device/audio/assets/" + assetId + "?encoding=base64",
        deviceCredential);
    if (!request || !SendAsync(request, [assetId, path](int64_t status, const std::string& body) {
          requestInFlight = false;
          worldAudioAssetLoads.erase(assetId);
          if (status >= 200 && status < 300) {
            auto bytes = DecodeWorldAudioBase64(ReadJsonStringField(body, "contentBase64"));
            if (!bytes.empty()) {
              std::ofstream output(path, std::ios::binary | std::ios::trunc);
              if (output) {
                output.write(reinterpret_cast<const char*>(bytes.data()), static_cast<std::streamsize>(bytes.size()));
                output.close();
                auto* clip = MakeWorldAudioClip("RiftPulse " + assetId, bytes);
                if (clip) worldAudioClipCache[assetId] = clip;
              }
            }
          }
          DownloadNextWorldAudioAsset();
        })) {
      requestInFlight = false;
      worldAudioAssetLoads.erase(assetId);
      DownloadNextWorldAudioAsset();
    }
    return;
  }
  worldAudioPreloadRunning = false;
  SetStatus("Your uploaded RiftPulse sounds are cached on this device.");
}

static void PreloadWorldAudioAssets() {
  if (!isPaired || !worldAudioModuleEnabled) return;
  if (worldAudioConfigJson.empty()) {
    ForceRefreshWorldAudioConfig();
    SetStatus("Refreshing your sound list. Press Download Sounds again when it appears.");
    return;
  }
  const auto assetsMarker = worldAudioConfigJson.find("\"assets\"");
  const auto arrayStart = assetsMarker == std::string::npos
      ? std::string::npos : worldAudioConfigJson.find('[', assetsMarker);
  const auto arrayEnd = FindMatchingJsonArrayEnd(worldAudioConfigJson, arrayStart);
  if (arrayStart == std::string::npos || arrayEnd == std::string::npos) {
    SetStatus("No uploaded RiftPulse sounds were found.");
    return;
  }
  const auto assetsJson = worldAudioConfigJson.substr(arrayStart, arrayEnd - arrayStart + 1);
  const std::regex idPattern("\"id\"\\s*:\\s*\"([0-9a-fA-F-]{36})\"");
  worldAudioPreloadQueue.clear();
  for (std::sregex_iterator it(assetsJson.begin(), assetsJson.end(), idPattern), last; it != last; ++it)
    worldAudioPreloadQueue.push_back((*it)[1].str());
  worldAudioPreloadRunning = !worldAudioPreloadQueue.empty();
  if (!worldAudioPreloadRunning) {
    SetStatus("No uploaded sounds need to be downloaded.");
    return;
  }
  SetStatus("Downloading your uploaded RiftPulse sounds to this device...");
  DownloadNextWorldAudioAsset();
}

static void SaveWorldAudioFeatureSetting(const std::string& feature, bool enabled) {
  if (!isPaired || requestInFlight || (feature != "tts" && feature != "soundAlerts")) return;
  requestInFlight = true;
  const std::string body = "{\"feature\":\"" + feature + "\",\"enabled\":" +
      (enabled ? "true" : "false") + "}";
  auto* request = CreateHttpRequest(
      "PATCH", std::string(API_BASE) + "/device/audio/config", body, deviceCredential);
  if (!request || !SendAsync(request, [feature, enabled](int64_t status, const std::string& response) {
        requestInFlight = false;
        if (status < 200 || status >= 300) {
          const auto message = ReadJsonStringField(response, "message");
          SetStatus("Could not save audio settings. " + (message.empty() ? requestDiagnostic : message));
          return;
        }
        if (feature == "tts") worldTtsFeatureEnabled = enabled;
        else worldSoundAlertsFeatureEnabled = enabled;
        ForceRefreshWorldAudioConfig();
        SetStatus(feature == "tts"
            ? (enabled ? "Text-to-speech enabled." : "Text-to-speech disabled.")
            : (enabled ? "Sound alerts enabled." : "Sound alerts disabled."));
        CloseQuestSettingsSubmenu();
      })) {
    requestInFlight = false;
    SetStatus("Could not start the audio settings update. " + requestDiagnostic);
  }
}

static void TestWorldAudioSoundPreview(const std::string& eventKind) {
  if (!isPaired || !worldAudioModuleEnabled || !worldSoundAlertsFeatureEnabled ||
      worldAudioConfigJson.empty()) return;
  if (eventKind.empty()) return;
  const auto preview = std::string("{\"provider\":\"twitch\",\"senderName\":\"RiftPulse\",") +
      "\"displayName\":\"RiftPulse\",\"text\":\"RiftPulse sound alert preview\"," +
      "\"eventKind\":\"" + eventKind + "\"}";
  ProcessWorldAudioMessage(preview);
}

static float GetWorldTtsSetting(const std::string& field, float fallback) {
  return AudioJsonFloat(AudioProfileJson("twitch", "tts"), field, fallback);
}

static float GetWorldAlertVolume(const std::string& eventKind = {}) {
  const auto soundJson = AudioProfileJson("twitch", "soundAlerts");
  if (eventKind.empty()) return std::clamp(AudioJsonFloat(soundJson, "volume", 0.8f), 0.0f, 1.0f);
  const auto events = AudioJsonObject(soundJson, "events");
  const auto mapping = AudioJsonObject(events, eventKind);
  return std::clamp(AudioJsonFloat(mapping, "volume", 1.0f), 0.0f, 1.0f);
}

static void SaveWorldAudioNumericSetting(const std::string& feature, const std::string& field,
    float value, const std::string& eventKind = {}) {
  if (!isPaired || requestInFlight ||
      (feature != "tts" && feature != "soundAlerts") ||
      (feature == "tts" && field != "rate" && field != "pitch" && field != "volume") ||
      (feature == "soundAlerts" && field != "volume")) return;
  value = std::clamp(value, 0.0f, 2.0f);
  requestInFlight = true;
  std::string body = "{\"feature\":\"" + feature + "\",\"settings\":{\"" +
      field + "\":" + std::to_string(value) + "}";
  if (!eventKind.empty()) body += ",\"event\":\"" + eventKind + "\"";
  body += "}";
  auto* request = CreateHttpRequest(
      "PATCH", std::string(API_BASE) + "/device/audio/config", body, deviceCredential);
  if (!request || !SendAsync(request, [feature, eventKind](int64_t status, const std::string& response) {
        requestInFlight = false;
        if (status < 200 || status >= 300) {
          const auto message = ReadJsonStringField(response, "message");
          SetStatus("Could not save audio volume or voice settings. " + (message.empty() ? requestDiagnostic : message));
          return;
        }
        ForceRefreshWorldAudioConfig();
        SetStatus(eventKind.empty() ? "Audio settings saved to your RiftPulse account."
                                   : "Sound alert volume saved.");
      })) {
    requestInFlight = false;
    SetStatus("Could not start the audio setting update. " + requestDiagnostic);
  }
}

static void ShowAudioSettingsPage() {
  if (!moduleInstalledAudio) { SetStatus("The Audio & Events module is not installed."); return; }
  if (!mainMenuRoot || !isPaired) return;
  auto* container = BeginQuestSettingsSubmenu("audio", []() { CloseQuestSettingsSubmenu(); });
  if (!container) return;
  ApplyQuestDarkBackground(container, UnityEngine::Color(0.008f, 0.018f, 0.036f, 0.96f));
  BSML::Lite::CreateText(container, "RIFTPULSE  /  TTS + SOUND ALERTS", 3.5f,
      {0.0f, 19.0f}, {60.0f, 4.0f});
  auto* sections = CreateQuestHorizontalLayout(
      container->GetComponent<UnityEngine::RectTransform*>(), "Audio Feature Sections", 60.0f, 36.0f,
      1.0f, UnityEngine::Color(0.0f, 0.0f, 0.0f, 0.0f), false, 0);
  if (sections) {
    auto* ttsSection = CreateQuestVerticalLayout(
        sections, "TTS Feature Card", 29.5f, 35.0f, 0.7f,
        UnityEngine::Color(0.008f, 0.018f, 0.036f, 0.66f), true, 1);
    auto* soundSection = CreateQuestVerticalLayout(
        sections, "Sound Alerts Feature Card", 29.5f, 35.0f, 0.7f,
        UnityEngine::Color(0.008f, 0.018f, 0.036f, 0.66f), true, 1);
    if (ttsSection) {
      CreateQuestLayoutText(ttsSection, "TEXT TO SPEECH", 3.0f, 27.0f, 3.0f,
          TMPro::TextAlignmentOptions::Center);
      CreateQuestLayoutText(ttsSection,
          "Reads stream chat and supported events using your saved voice settings.",
          2.1f, 27.0f, 6.0f, TMPro::TextAlignmentOptions::Center);
      CreateQuestLayoutButton(ttsSection,
          worldTtsFeatureEnabled ? "DISABLE TTS" : "ENABLE TTS", 26.5f, 3.6f,
          []() { SaveWorldAudioFeatureSetting("tts", !worldTtsFeatureEnabled); },
          UnityEngine::Color(0.88f, 0.30f, 0.37f, 1.0f));
      CreateQuestLayoutButton(ttsSection, "TEST", 26.5f, 3.6f,
          []() { TestWorldAudioTtsPreview(); },
          UnityEngine::Color(0.35f, 0.42f, 0.52f, 1.0f));
      BSML::Lite::CreateSliderSetting(ttsSection, "SPEECH RATE", 0.05f,
          GetWorldTtsSetting("rate", 1.0f), 0.5f, 2.0f,
          [](float value) { SaveWorldAudioNumericSetting("tts", "rate", value); });
      BSML::Lite::CreateSliderSetting(ttsSection, "PITCH", 0.05f,
          GetWorldTtsSetting("pitch", 1.0f), 0.5f, 2.0f,
          [](float value) { SaveWorldAudioNumericSetting("tts", "pitch", value); });
      BSML::Lite::CreateSliderSetting(ttsSection, "TTS VOLUME", 0.05f,
          GetWorldTtsSetting("volume", 0.8f), 0.0f, 1.0f,
          [](float value) { SaveWorldAudioNumericSetting("tts", "volume", value); });

    }
    if (soundSection) {
      CreateQuestLayoutText(soundSection, "SOUND ALERTS", 3.0f, 27.0f, 3.0f,
          TMPro::TextAlignmentOptions::Center);
      CreateQuestLayoutText(soundSection,
          "Follow, subscription, gift, bits, Super Chat, raid, like, share, and donation alerts.",
          2.0f, 27.0f, 7.0f, TMPro::TextAlignmentOptions::Center);
      CreateQuestLayoutButton(soundSection,
          worldSoundAlertsFeatureEnabled ? "DISABLE ALERTS" : "ENABLE ALERTS", 26.5f, 3.6f,
          []() { SaveWorldAudioFeatureSetting("soundAlerts", !worldSoundAlertsFeatureEnabled); },
          UnityEngine::Color(0.88f, 0.30f, 0.37f, 1.0f));
      CreateQuestLayoutButton(soundSection, "DOWNLOAD SOUNDS", 26.5f, 3.6f,
          []() { PreloadWorldAudioAssets(); },
          UnityEngine::Color(0.22f, 0.48f, 0.92f, 1.0f));
      BSML::Lite::CreateSliderSetting(soundSection, "MASTER ALERT VOLUME", 0.05f,
          GetWorldAlertVolume(), 0.0f, 1.0f,
          [](float value) { SaveWorldAudioNumericSetting("soundAlerts", "volume", value); });
      struct QuestSoundRow { const char* key; const char* label; };
      const QuestSoundRow soundRows[] = {
          {"follow", "FOLLOW"}, {"subscription", "SUBSCRIPTION"}, {"gift", "GIFT"},
          {"bits", "BITS"}, {"super_chat", "SUPER CHAT"}, {"super_sticker", "SUPER STICKER"},
          {"raid", "RAID"}, {"like", "LIKE"}, {"share", "SHARE"},
          {"member_join", "MEMBER JOIN"}, {"donation", "DONATION"}
      };
      for (const auto& row : soundRows) {
        BSML::Lite::CreateSliderSetting(soundSection, std::string(row.label) + " VOLUME", 0.05f,
            GetWorldAlertVolume(row.key), 0.0f, 1.0f,
            [eventKind = std::string(row.key)](float value) {
              SaveWorldAudioNumericSetting("soundAlerts", "volume", value, eventKind);
            });
        CreateQuestLayoutButton(soundSection, std::string("PREVIEW ") + row.label, 26.5f, 3.0f,
            [eventKind = std::string(row.key)]() { TestWorldAudioSoundPreview(eventKind); },
            UnityEngine::Color(0.22f, 0.30f, 0.42f, 1.0f));
      }

    }
  }
}
