#include "main.hpp"
#include "RiftPulseChatPanel.hpp"
#include "bsml/shared/BSML/FloatingScreen/FloatingScreen.hpp"
#include "UnityEngine/PrimitiveType.hpp"
#include "UnityEngine/Camera.hpp"
#include "UnityEngine/Transform.hpp"
#include "UnityEngine/Quaternion.hpp"
#include "UnityEngine/GameObject.hpp"
#include "UnityEngine/RectTransform.hpp"
#include "UnityEngine/RectOffset.hpp"
#include "HMUI/ImageView.hpp"
#include "bsml/shared/BSML-Lite/Creation/Image.hpp"
#include "bsml/shared/Helpers/utilities.hpp"
#include "UnityEngine/UI/Button.hpp"
#include "UnityEngine/UI/VerticalLayoutGroup.hpp"
#include "UnityEngine/UI/HorizontalLayoutGroup.hpp"
#include "UnityEngine/UI/LayoutElement.hpp"
#include "TMPro/TextMeshProUGUI.hpp"
#include "TMPro/TextAlignmentOptions.hpp"
#include "TMPro/TMP_Settings.hpp"
#include "UnityEngine/Sprite.hpp"
#include "UnityEngine/Texture2D.hpp"
#include "UnityEngine/Rect.hpp"
#include "UnityEngine/UI/Image.hpp"
#include "UnityEngine/Resources.hpp"
#include "System/Type.hpp"
#include "UnityEngine/Time.hpp"
#include "UnityEngine/SceneManagement/Scene.hpp"
#include "UnityEngine/SceneManagement/SceneManager.hpp"
#include "UnityEngine/BoxCollider.hpp"
#include "UnityEngine/Collider.hpp"
#include "UnityEngine/Mathf.hpp"
#include "UnityEngine/MeshRenderer.hpp"
#include "UnityEngine/Material.hpp"
#include "UnityEngine/Object.hpp"
#include "TMPro/TextMeshPro.hpp"
#include "TMPro/TMP_Text.hpp"
#include "TMPro/FontStyles.hpp"
#include "TMPro/TMP_FontAsset.hpp"
#include <regex>
#include "bsml/shared/BSML.hpp"
#include "bsml/shared/BSML-Lite.hpp"
#include "bsml/shared/BSML-Lite/Creation/Settings.hpp"
#include "HMUI/CurvedTextMeshPro.hpp"
#include "HMUI/ViewController.hpp"
#include "UnityEngine/Application.hpp"
#include "System/Action_1.hpp"
#include "System/Object.hpp"
#include "System/Uri.hpp"
#include "System/Collections/Generic/List_1.hpp"
#include "System/Net/Http/HttpClient.hpp"
#include "System/Net/Http/HttpRequestMessage.hpp"
#include "System/Net/Http/HttpResponseMessage.hpp"
#include "System/Net/Http/HttpMethod.hpp"
#include "System/Net/Http/HttpCompletionOption.hpp"
#include "System/Net/Http/ByteArrayContent.hpp"
#include "System/Net/Http/Headers/HttpRequestHeaders.hpp"
#include "System/Net/Http/Headers/HttpContentHeaders.hpp"
#include "System/Net/Http/Headers/AuthenticationHeaderValue.hpp"
#include "System/Net/Http/Headers/MediaTypeHeaderValue.hpp"
#include "System/Threading/Tasks/Task_1.hpp"
#include "System/Threading/Tasks/TaskScheduler.hpp"
#include "System/Threading/SynchronizationContext.hpp"
#include "System/Threading/SendOrPostCallback.hpp"
#include "System/TimeSpan.hpp"
#include "custom-types/shared/delegate.hpp"
#include "beatsaber-hook/shared/utils/il2cpp-utils.hpp"
#include "beatsaber-hook/shared/utils/il2cpp-type-check.hpp"
#include "GlobalNamespace/MainFlowCoordinator.hpp"
#include "GlobalNamespace/SoloFreePlayFlowCoordinator.hpp"
#include "GlobalNamespace/LevelSelectionFlowCoordinator.hpp"
#include "GlobalNamespace/LevelSelectionNavigationController.hpp"
#include "GlobalNamespace/LevelCollectionNavigationController.hpp"
#include "GlobalNamespace/BeatmapLevel.hpp"
#include "GlobalNamespace/BeatmapLevelPack.hpp"
#include "songcore/shared/SongCore.hpp"

#include <algorithm>
#include <array>
#include <cctype>
#include <chrono>
#include <ctime>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <dirent.h>
#include <exception>
#include <fstream>
#include <functional>
#include <future>
#include <mutex>
#include <string>
#include <utility>
#include <vector>
#include <unordered_map>
#include <unordered_set>
#include <iterator>
#include <sys/stat.h>
#include <fcntl.h>
#include <unistd.h>
#include <cerrno>
#include <zlib.h>

using HttpResponseTask = System::Threading::Tasks::Task_1<System::Net::Http::HttpResponseMessage*>*;
using HttpTextTask = System::Threading::Tasks::Task_1<StringW>*;
using HttpCompletionDelegate = System::Action_1<HttpResponseTask>*;
using UiDispatchDelegate = System::Threading::SendOrPostCallback*;
using RequestCompletion = std::function<void(int64_t, const std::string&)>;

static modloader::ModInfo modInfo{MOD_ID, VERSION, 0};
static constexpr const char* API_BASE = "https://app.riftpulse.me/api/v1";
static constexpr const char* GAME_VERSION = "1.40.8_7379";
static constexpr const char* MOD_VERSION = "0.3.48";

static HMUI::CurvedTextMeshPro* heading = nullptr;
static HMUI::CurvedTextMeshPro* instructions = nullptr;
static HMUI::CurvedTextMeshPro* overview = nullptr;
static HMUI::CurvedTextMeshPro* modulePreviewStatusLabel = nullptr;
static HMUI::CurvedTextMeshPro* accountPlanLabel = nullptr;
static std::string accountPlanStatusText = "ACCOUNT PLAN: CHECKING";
static HMUI::CurvedTextMeshPro* pairingCodeLabel = nullptr;
static UnityEngine::UI::Button* codeButton = nullptr;
static UnityEngine::UI::Button* checkButton = nullptr;
static UnityEngine::UI::Button* chatButton = nullptr;
static UnityEngine::UI::Button* bsrButton = nullptr;
static HMUI::CurvedTextMeshPro* songQueueLabel = nullptr;
static UnityEngine::Transform* mainMenuRoot = nullptr;
static HMUI::ViewController* riftPulseMenuViewController = nullptr;
static BSML::ModalView* worldChatSettingsModal = nullptr;
static BSML::ModalView* bsrSettingsModal = nullptr;
static std::string bsrCommand = "!bsr";
static float bsrRequesterCooldownSeconds = 30.0f;
static float bsrQueueLimit = 25.0f;
static std::vector<UnityEngine::GameObject*> mainMenuObjects;

static std::string deviceId;
static std::string deviceCredential;
static std::string challengeId;
static std::string pairingCode;
static bool requestInFlight = false;
static std::string requestDiagnostic;
static bool isPaired = false;
static bool chatEnabled = true;
static bool bsrEnabled = true;

struct WorldChatPanelSettings {
  float x = 0.0f;
  float y = 1.1f;
  float z = 2.25f;
  float width = 88.0f;
  float height = 54.0f;
  float textSize = 2.55f;
  float padding = 2.5f;
  int nameColorMode = 0;
  UnityEngine::Vector3 rotationEuler = UnityEngine::Vector3(0.0f, 180.0f, 0.0f);
  UnityEngine::Quaternion rotationOffset = UnityEngine::Quaternion(0.0f, 0.0f, 0.0f, 1.0f);
  bool hasRotationOffset = false;
};
static WorldChatPanelSettings worldChatSettings;
static bool worldChatSettingsLoaded = false;
static bool worldChatRotationSettingChanged = false;
static bool worldChatActiveGameplayProfile = false;
static bool worldChatProfileInitialized = false;
// Snapshot headset pose when settings opens. Slider callbacks use this fixed frame,
// so turning the headset while adjusting values cannot drag the panel along.
static bool worldChatSettingsPoseCaptured = false;
static UnityEngine::Vector3 worldChatSettingsCameraPosition;
static UnityEngine::Vector3 worldChatSettingsCameraRight;
static UnityEngine::Vector3 worldChatSettingsCameraUp;
static UnityEngine::Vector3 worldChatSettingsCameraForward;
static UnityEngine::Quaternion worldChatSettingsCameraRotation = UnityEngine::Quaternion(0.0f, 0.0f, 0.0f, 1.0f);
static void LoadWorldChatSettings();
static void SaveWorldChatSettings();
static void SetWorldChatPanelSetting(int field, float value);
static void ShowChatPanelSettingsModal();
static void ApplyQuestDarkBackground(UnityEngine::GameObject* object, UnityEngine::Color color);

// Keep the panel at eye level regardless of HMD pitch. Z follows headset yaw,
// while Y is world vertical; looking down must never drive the panel into the floor.
static UnityEngine::Vector3 WorldChatHorizontalForward(UnityEngine::Transform* transform) {
  auto forward = transform->get_forward();
  forward.y = 0.0f;
  const float length = std::sqrt(forward.x * forward.x + forward.z * forward.z);
  if (length < 0.0001f) return UnityEngine::Vector3(0.0f, 0.0f, 1.0f);
  return UnityEngine::Vector3(forward.x / length, 0.0f, forward.z / length);
}

static UnityEngine::Vector3 WorldChatHorizontalRight(UnityEngine::Transform* transform) {
  const auto forward = WorldChatHorizontalForward(transform);
  return UnityEngine::Vector3(forward.z, 0.0f, -forward.x);
}

static UnityEngine::Quaternion WorldChatHorizontalCameraRotation(UnityEngine::Transform* transform) {
  return UnityEngine::Quaternion::LookRotation(
      WorldChatHorizontalForward(transform), UnityEngine::Vector3(0.0f, 1.0f, 0.0f));
}

static void SetStatus(const std::string& text) {
  if (!overview) return;
  // This label is confined to the Device Link card's status slot. Keep it
  // single-line and short so long account/API messages never spill beneath
  // the neighboring Song Request or Spatial Display cards.
  std::string compact;
  compact.reserve(std::min<size_t>(text.size(), 32));
  bool previousSpace = true;
  for (const unsigned char ch : text) {
    if (std::isspace(ch)) {
      if (!previousSpace) compact.push_back(' ');
      previousSpace = true;
    } else {
      compact.push_back(static_cast<char>(ch));
      previousSpace = false;
    }
    if (compact.size() >= 29) break;
  }
  while (!compact.empty() && compact.back() == ' ') compact.pop_back();
  if (text.size() > compact.size() && compact.size() >= 29) compact.replace(26, 3, "...");
  overview->set_text(StringW(compact));
  if (modulePreviewStatusLabel) {
    std::string footer = text;
    footer.erase(std::remove_if(footer.begin(), footer.end(),
        [](unsigned char ch) { return ch == 13 || ch == 10; }), footer.end());
    if (footer.size() > 60) footer = footer.substr(0, 57) + "...";
    modulePreviewStatusLabel->set_text(StringW(footer));
  }
}

static void SetAccountPlanStatus(const std::string& text) {
  accountPlanStatusText = text;
  if (accountPlanLabel) accountPlanLabel->set_text(StringW(accountPlanStatusText));
}

static void RefreshPairingCodeLabel() {
  if (pairingCodeLabel)
    pairingCodeLabel->set_text(StringW(pairingCode.empty() ? "-----" : pairingCode));
}

static bool RandomBytes(uint8_t* destination, size_t length) {
  int fd = open("/dev/urandom", O_RDONLY | O_CLOEXEC);
  if (fd < 0) return false;
  size_t offset = 0;
  while (offset < length) {
    const auto count = read(fd, destination + offset, length - offset);
    if (count <= 0) {
      close(fd);
      return false;
    }
    offset += static_cast<size_t>(count);
  }
  close(fd);
  return true;
}

static std::string Hex(const uint8_t* bytes, size_t length) {
  static const char digits[] = "0123456789abcdef";
  std::string result;
  result.reserve(length * 2);
  for (size_t i = 0; i < length; ++i) {
    result.push_back(digits[bytes[i] >> 4]);
    result.push_back(digits[bytes[i] & 0x0f]);
  }
  return result;
}

static std::string MakeUuid() {
  uint8_t bytes[16]{};
  if (!RandomBytes(bytes, sizeof(bytes))) return {};
  bytes[6] = static_cast<uint8_t>((bytes[6] & 0x0f) | 0x40);
  bytes[8] = static_cast<uint8_t>((bytes[8] & 0x3f) | 0x80);
  const auto h = Hex(bytes, sizeof(bytes));
  return h.substr(0, 8) + "-" + h.substr(8, 4) + "-" + h.substr(12, 4) + "-" +
         h.substr(16, 4) + "-" + h.substr(20, 12);
}

static std::string MakePairingCode() {
  uint8_t bytes[4]{};
  if (!RandomBytes(bytes, sizeof(bytes))) return {};
  const uint32_t value = (static_cast<uint32_t>(bytes[0]) << 24) |
                         (static_cast<uint32_t>(bytes[1]) << 16) |
                         (static_cast<uint32_t>(bytes[2]) << 8) |
                         static_cast<uint32_t>(bytes[3]);
  return std::to_string((value % 90000U) + 10000U);
}

// Keep RiftPulse's persistent settings in an explicit, discoverable folder.
// Existing files are moved forward on first access so pairing and placements
// survive the layout change without being reset.
static std::string RiftPulseDataFile(const std::string& fileName) {
  const std::string base = static_cast<std::string>(UnityEngine::Application::get_persistentDataPath());
  if (base.empty()) return {};
  const std::string userData = base + "/UserData";
  const std::string directory = userData + "/RiftPulse";
  mkdir(userData.c_str(), S_IRWXU);
  mkdir(directory.c_str(), S_IRWXU);
  const std::string target = directory + "/" + fileName;
  std::ifstream targetCheck(target, std::ios::binary);
  if (!targetCheck.good()) {
    targetCheck.close();
    const std::string legacy = base + "/" + fileName;
    std::ifstream legacyCheck(legacy, std::ios::binary);
    if (legacyCheck.good()) {
      legacyCheck.close();
      rename(legacy.c_str(), target.c_str());
      chmod(target.c_str(), S_IRUSR | S_IWUSR);
    }
  }
  return target;
}

static bool LoadOrCreateIdentity() {
  const std::string path = RiftPulseDataFile("riftpulse-device-identity.dat");
  if (path.empty()) return false;

  {
    std::ifstream input(path);
    std::string savedId;
    std::string savedCredential;
    if (input >> savedId >> savedCredential) {
      if (savedId.size() == 36 && savedCredential.size() == 64) {
        deviceId = savedId;
        deviceCredential = savedCredential;
        return true;
      }
    }
  }

  deviceId = MakeUuid();
  uint8_t secret[32]{};
  if (deviceId.empty() || !RandomBytes(secret, sizeof(secret))) return false;
  deviceCredential = Hex(secret, sizeof(secret));

  const std::string temporaryPath = path + ".tmp";
  {
    std::ofstream output(temporaryPath, std::ios::binary | std::ios::trunc);
    if (!output) return false;
    output << deviceId << "\n" << deviceCredential << "\n";
    output.flush();
    if (!output.good()) return false;
  }
  chmod(temporaryPath.c_str(), S_IRUSR | S_IWUSR);
  if (rename(temporaryPath.c_str(), path.c_str()) != 0) {
    unlink(temporaryPath.c_str());
    return false;
  }
  chmod(path.c_str(), S_IRUSR | S_IWUSR);
  return true;
}

static std::string PairingStatePath() {
  return RiftPulseDataFile("riftpulse-pairing-state.dat");
}

static bool SavePairingState(const std::string& code, const std::string& savedChallengeId) {
  const auto path = PairingStatePath();
  if (path.empty()) return false;
  const auto temporaryPath = path + ".tmp";
  {
    std::ofstream output(temporaryPath, std::ios::binary | std::ios::trunc);
    if (!output) return false;
    output << code << std::endl << savedChallengeId << std::endl;
    output.flush();
    if (!output.good()) return false;
  }
  chmod(temporaryPath.c_str(), S_IRUSR | S_IWUSR);
  if (rename(temporaryPath.c_str(), path.c_str()) != 0) {
    unlink(temporaryPath.c_str());
    return false;
  }
  chmod(path.c_str(), S_IRUSR | S_IWUSR);
  return true;
}

static bool LoadPairingState(std::string& savedCode, std::string& savedChallengeId) {
  savedCode.clear();
  savedChallengeId.clear();
  const auto path = PairingStatePath();
  if (path.empty()) return false;
  std::ifstream input(path, std::ios::binary);
  if (!input) return false;
  input >> savedCode >> savedChallengeId;
  if (!savedCode.empty() && savedCode.size() != 5) savedCode.clear();
  if (!savedChallengeId.empty() && savedChallengeId.size() != 36) savedChallengeId.clear();
  return !savedCode.empty() || !savedChallengeId.empty();
}

static void ClearPairingState() {
  const auto path = PairingStatePath();
  if (!path.empty()) unlink(path.c_str());
}

static System::Net::Http::HttpClient* httpClient = nullptr;
static System::Threading::SynchronizationContext* mainThreadContext = nullptr;
static UiDispatchDelegate uiDispatchDelegate = nullptr;
static std::mutex httpStateMutex;
static RequestCompletion pendingHttpCompletion;
static int64_t pendingHttpStatus = -1;
static std::string pendingHttpBody;
static std::string pendingHttpError;
static bool pendingHttpReady = false;
static std::chrono::steady_clock::time_point pendingHttpStartedAt{};
static uint64_t pendingHttpGeneration = 0;

// The UI busy flag and the actual HTTP callback slot must agree. If a
// completion was already retired but a code path missed clearing the UI flag,
// allow the next queue refresh to recover instead of blocking indefinitely.
static bool HasPendingHttpRequest() {
  std::lock_guard<std::mutex> lock(httpStateMutex);
  return pendingHttpReady || static_cast<bool>(pendingHttpCompletion);
}

static void RecoverStaleHttpRequest() {
  bool recovered = false;
  {
    std::lock_guard<std::mutex> lock(httpStateMutex);
    if ((pendingHttpReady || pendingHttpCompletion)
        && pendingHttpStartedAt.time_since_epoch().count() != 0
        && std::chrono::steady_clock::now() - pendingHttpStartedAt > std::chrono::seconds(75)) {
      pendingHttpCompletion = {};
      pendingHttpReady = false;
      pendingHttpBody.clear();
      pendingHttpError.clear();
      pendingHttpStartedAt = {};
      ++pendingHttpGeneration;
      recovered = true;
    }
  }
  if (recovered) {
    requestInFlight = false;
    requestDiagnostic = "The previous HTTPS request timed out. You can safely retry.";
  }
}

static void DispatchPendingHttpResponse(System::Object*) {
  RequestCompletion completion;
  int64_t status = -1;
  std::string body;
  std::string error;
  {
    std::lock_guard<std::mutex> lock(httpStateMutex);
    if (!pendingHttpReady) return;
    completion = std::move(pendingHttpCompletion);
    // A moved-from std::function is valid but unspecified; clear it so the
    // request-busy guard cannot mistake a completed callback for an active request.
    pendingHttpCompletion = {};
    status = pendingHttpStatus;
    body = std::move(pendingHttpBody);
    error = std::move(pendingHttpError);
    pendingHttpReady = false;
    pendingHttpStartedAt = {};
  }
  requestDiagnostic = error;
  if (completion) completion(status, body);
}

static bool EnsureHttpClient() {
  try {
    if (!httpClient) {
      httpClient = System::Net::Http::HttpClient::New_ctor();
      if (!httpClient) {
        requestDiagnostic = "System.Net.Http.HttpClient could not be created.";
        return false;
      }
      httpClient->set_Timeout(System::TimeSpan::FromSeconds(60.0));
    }
    if (!mainThreadContext) {
      mainThreadContext = System::Threading::SynchronizationContext::get_Current();
    }
    // SynchronizationContext.Post is a fast path only. The persistent Unity
    // panel drivers also pump completed responses on the main thread, so a
    // missing or stalled context cannot strand every device request forever.
    if (mainThreadContext && !uiDispatchDelegate) {
      uiDispatchDelegate = custom_types::MakeDelegate<UiDispatchDelegate>(
          std::function<void(System::Object*)>(
              [](System::Object* state) { DispatchPendingHttpResponse(state); }));
    }
    return true;
  } catch (const std::exception& error) {
    requestDiagnostic = std::string("HTTP client initialization failed: ") + error.what();
    return false;
  } catch (...) {
    requestDiagnostic = "HTTP client initialization failed.";
    return false;
  }
}

static System::Net::Http::HttpRequestMessage* CreateHttpRequest(
    const std::string& method, const std::string& url,
    const std::string& body = {}, const std::string& credential = {}) {
  requestDiagnostic.clear();
  try {
    auto* httpMethod = method == "GET"
        ? System::Net::Http::HttpMethod::get_Get()
        : method == "POST"
            ? System::Net::Http::HttpMethod::get_Post()
            : System::Net::Http::HttpMethod::New_ctor(StringW(method));
    auto* uri = System::Uri::New_ctor(StringW(url));
    if (!httpMethod || !uri) {
      requestDiagnostic = "Could not construct the HTTPS method or URI.";
      return nullptr;
    }
    auto* request = System::Net::Http::HttpRequestMessage::New_ctor(httpMethod, uri);
    if (!request) {
      requestDiagnostic = "HttpRequestMessage construction returned null.";
      return nullptr;
    }

    if (!credential.empty()) {
      auto* authorization =
          System::Net::Http::Headers::AuthenticationHeaderValue::New_ctor(
              StringW("Bearer"), StringW(credential));
      if (!authorization) {
        requestDiagnostic = "Could not create the device authorization value.";
        request->Dispose();
        return nullptr;
      }
      request->get_Headers()->set_Authorization(authorization);
    }

    if (!body.empty()) {
      const std::vector<uint8_t> bytes(body.begin(), body.end());
      const ArrayW<uint8_t> contentBytes(bytes);
      auto* content = System::Net::Http::ByteArrayContent::New_ctor(contentBytes);
      if (!content) {
        requestDiagnostic = "ByteArrayContent construction returned null.";
        request->Dispose();
        return nullptr;
      }
      auto* contentType =
          System::Net::Http::Headers::MediaTypeHeaderValue::New_ctor(StringW("application/json"));
      if (!contentType) {
        requestDiagnostic = "Could not create JSON Content-Type.";
        request->Dispose();
        return nullptr;
      }
      content->get_Headers()->set_ContentType(contentType);
      request->set_Content(content);
    }
    return request;
  } catch (const std::exception& error) {
    requestDiagnostic = std::string("HTTPS request construction failed: ") + error.what();
    return nullptr;
  } catch (...) {
    requestDiagnostic = "HTTPS request construction failed.";
    return nullptr;
  }
}


static bool SendAsync(System::Net::Http::HttpRequestMessage* request,
                      RequestCompletion completion) {
  if (!request) return false;
  RecoverStaleHttpRequest();
  if (!EnsureHttpClient()) {
    request->Dispose();
    return false;
  }

  uint64_t requestGeneration = 0;
  {
    std::lock_guard<std::mutex> lock(httpStateMutex);
    if (pendingHttpReady || pendingHttpCompletion) {
      requestDiagnostic = "Another HTTPS request is still being processed. Wait briefly or retry after the timeout.";
      request->Dispose();
      return false;
    }
    requestGeneration = ++pendingHttpGeneration;
    pendingHttpStartedAt = std::chrono::steady_clock::now();
    pendingHttpCompletion = std::move(completion);
    pendingHttpStatus = -1;
    pendingHttpBody.clear();
    pendingHttpError.clear();
  }

  auto releaseRequestSlot = [requestGeneration]() {
    std::lock_guard<std::mutex> lock(httpStateMutex);
    if (requestGeneration == pendingHttpGeneration) {
      pendingHttpCompletion = {};
      pendingHttpReady = false;
      pendingHttpStartedAt = {};
    }
  };

  try {
    auto* task = httpClient->SendAsync(
        request, System::Net::Http::HttpCompletionOption::ResponseContentRead);
    if (!task) {
      requestDiagnostic = "HttpClient.SendAsync returned null.";
      request->Dispose();
      releaseRequestSlot();
      return false;
    }

    auto continuation = custom_types::MakeDelegate<HttpCompletionDelegate>(
        std::function<void(HttpResponseTask)>(
            [request, requestGeneration](HttpResponseTask completed) {
              int64_t status = -1;
              std::string body;
              std::string error;
              System::Net::Http::HttpResponseMessage* response = nullptr;
              try {
                if (!completed || completed->get_IsCanceled() || completed->get_IsFaulted()) {
                  throw std::runtime_error("The HTTPS task was canceled or faulted.");
                }
                response = completed->get_Result();
                if (!response) throw std::runtime_error("The server returned no response object.");
                status = static_cast<int64_t>(response->get_StatusCode().value__);
                auto* bodyTask = response->get_Content()->ReadAsStringAsync();
                if (bodyTask) {
                  bodyTask->Wait();
                  body = static_cast<std::string>(bodyTask->get_Result());
                }
              } catch (const std::exception& failure) {
                error = std::string("HTTPS transport failed: ") + failure.what();
              } catch (...) {
                error = "HTTPS transport failed with an unknown managed exception.";
              }
              if (response) response->Dispose();
              request->Dispose();

              bool shouldDispatch = false;
              {
                std::lock_guard<std::mutex> lock(httpStateMutex);
                // Ignore late completions from requests that a watchdog already retired.
                if (requestGeneration == pendingHttpGeneration && pendingHttpCompletion) {
                  pendingHttpStatus = status;
                  pendingHttpBody = std::move(body);
                  pendingHttpError = std::move(error);
                  pendingHttpReady = true;
                  shouldDispatch = true;
                }
              }
              if (shouldDispatch && mainThreadContext && uiDispatchDelegate) {
                try {
                  mainThreadContext->Post(uiDispatchDelegate, nullptr);
                } catch (...) {
                  // The watchdog retires this request if Unity never services the post.
                }
              }
            }));
    if (!continuation) {
      requestDiagnostic = "Could not create the HTTPS completion callback.";
      request->Dispose();
      releaseRequestSlot();
      return false;
    }
    task->ContinueWith(continuation, System::Threading::Tasks::TaskScheduler::get_Default());
    return true;
  } catch (const std::exception& error) {
    requestDiagnostic = std::string("Could not start HTTPS request: ") + error.what();
    request->Dispose();
    releaseRequestSlot();
    return false;
  } catch (...) {
    requestDiagnostic = "Could not start HTTPS request.";
    request->Dispose();
    releaseRequestSlot();
    return false;
  }
}

static System::Net::Http::HttpRequestMessage* CreateGetRequest(
    const std::string& url, const std::string& credential = {}) {
  return CreateHttpRequest("GET", url, {}, credential);
}

static System::Net::Http::HttpRequestMessage* CreatePairingChallengeRequest(
    const std::string& code) {
  const std::string body =
      "{\"code\":\"" + code +
      "\",\"deviceCredential\":\"" + deviceCredential +
      "\",\"deviceId\":\"" + deviceId +
      "\",\"platform\":\"quest\",\"gameVersion\":\"" +
      GAME_VERSION + "\",\"modVersion\":\"" + MOD_VERSION + "\"}";
  return CreateHttpRequest("POST", std::string(API_BASE) + "/pairing/challenges", body);
}

static System::Net::Http::HttpRequestMessage* CreatePairingResumeRequest() {
  const std::string body =
      "{\"deviceId\":\"" + deviceId +
      "\",\"deviceCredential\":\"" + deviceCredential + "\"}";
  return CreateHttpRequest("POST", std::string(API_BASE) + "/pairing/resume", body);
}

static System::Net::Http::HttpRequestMessage* CreateModuleToggleRequest(
    const std::string& module, bool enabled) {
  const std::string body = std::string("{\"enabled\":") +
                           (enabled ? "true" : "false") + "}";
  return CreateHttpRequest("PATCH",
      std::string(API_BASE) + "/device/settings/modules/" + module,
      body, deviceCredential);
}

static std::string JsonString(const std::string& json, const std::string& key) {
  const std::string marker = "\"" + key + "\"";
  auto position = json.find(marker);
  if (position == std::string::npos) return {};
  position = json.find(':', position + marker.size());
  if (position == std::string::npos) return {};
  position = json.find('\"', position + 1);
  if (position == std::string::npos) return {};
  const auto end = json.find('\"', position + 1);
  if (end == std::string::npos) return {};
  return json.substr(position + 1, end - position - 1);
}

static float JsonNumber(const std::string& json, const std::string& key, float fallback) {
  const std::regex expression("\"" + key + "\"\\s*:\\s*(-?[0-9]+(?:\\.[0-9]+)?)");
  std::smatch match;
  if (!std::regex_search(json, match, expression) || match.size() < 2) return fallback;
  try { return std::stof(match[1].str()); } catch (...) { return fallback; }
}
static bool JsonModuleEnabled(const std::string& json, const std::string& module,
                              bool fallback) {
  const std::string marker = "\"" + module + "\"";
  auto position = json.find(marker);
  if (position == std::string::npos) return fallback;
  const auto end = json.find('}', position);
  const auto enabled = json.find("\"enabled\"", position);
  if (enabled == std::string::npos || (end != std::string::npos && enabled > end)) return fallback;
  const auto colon = json.find(':', enabled);
  if (colon == std::string::npos) return fallback;
  const auto value = json.find_first_not_of(" \t\r\n", colon + 1);
  if (value == std::string::npos) return fallback;
  if (json.compare(value, 4, "true") == 0) return true;
  if (json.compare(value, 5, "false") == 0) return false;
  return fallback;
}



static void RefreshSongRequestQueue();
static void ShowBsrSettingsModal();
static void ShowBsrQueuePanel();
static void SaveBsrSettings();
static void LoadBsrPanelPose();
static float GetBsrPanelSetting(int field);
static void SetBsrPanelSetting(int field, float value);

static void RefreshModuleButtons() {
  // Update the native BSML button captions in place. These curved labels are
  // the component used by the last known-good Quest main-menu implementation.
  if (chatButton)
    BSML::Lite::SetButtonText(chatButton,
        chatEnabled ? "CHAT MODULE: ON" : "CHAT MODULE: OFF");
  if (bsrButton)
    BSML::Lite::SetButtonText(bsrButton,
        bsrEnabled ? "BSR MODULE: ON" : "BSR MODULE: OFF");
}

static void LoadModuleSettings() {
  RecoverStaleHttpRequest();
  if (requestInFlight) return;
  requestInFlight = true;
  auto* request = CreateGetRequest(
      std::string(API_BASE) + "/device/settings/modules", deviceCredential);
  if (!request || !SendAsync(request, [](int64_t status, const std::string& body) {
        requestInFlight = false;
        if (status < 200 || status >= 300) {
          const auto code = JsonString(body, "code");
          const auto message = JsonString(body, "message");
          SetStatus("Account linked. Module settings failed (HTTP " +
                    std::to_string(status) + "). " +
                    (message.empty() ? requestDiagnostic : code + ": " + message));
          return;
        }
        chatEnabled = JsonModuleEnabled(body, "chat", true);
        bsrEnabled = JsonModuleEnabled(body, "bsr-song-request", true);
        bsrCommand = JsonString(body, "command");
        if (bsrCommand.empty()) bsrCommand = "!bsr";
        bsrRequesterCooldownSeconds = std::clamp(JsonNumber(body, "requesterCooldownSeconds", 30.0f), 0.0f, 3600.0f);
        bsrQueueLimit = std::clamp(JsonNumber(body, "queueLimit", 25.0f), 1.0f, 50.0f);
        RefreshModuleButtons();
        SetStatus("RIFTPULSE ACCOUNT LINKED\n\nCHAT AND BSR SETTINGS LOADED\n\nUse the module buttons to save changes.");
        RefreshSongRequestQueue();
      })) {
    requestInFlight = false;
    SetStatus("Account linked, but the HTTPS settings request could not start. " + requestDiagnostic);
  }
}

static void RefreshSongRequestQueue() {
  RecoverStaleHttpRequest();
  if (!songQueueLabel) return;
  if (!isPaired || deviceCredential.empty()) {
    songQueueLabel->set_text(StringW("Pair your headset to view the song queue."));
    return;
  }
  if (requestInFlight && !HasPendingHttpRequest()) {
    // Recover a stale UI-only lock when the shared HTTP slot is already free.
    requestInFlight = false;
  }
  if (requestInFlight) {
    songQueueLabel->set_text(StringW("Another RiftPulse request is still running. Refresh again shortly."));
    return;
  }

  requestInFlight = true;
  songQueueLabel->set_text(StringW("Loading viewer song requests..."));
  auto* request = CreateGetRequest(std::string(API_BASE) + "/device/song-requests", deviceCredential);
  if (!request || !SendAsync(request, [](int64_t status, const std::string& body) {
        requestInFlight = false;
        if (status < 200 || status >= 300) {
          if (songQueueLabel) songQueueLabel->set_text(StringW("Song queue unavailable. Refresh to retry."));
          return;
        }

        const auto requestsMarker = body.find("\"requests\"");
        const auto arrayStart = requestsMarker == std::string::npos
            ? std::string::npos : body.find('[', requestsMarker);
        if (arrayStart == std::string::npos) {
          if (songQueueLabel) songQueueLabel->set_text(StringW("RiftPulse returned an invalid song queue."));
          return;
        }

        std::vector<std::string> items;
        size_t cursor = arrayStart + 1;
        while (cursor < body.size() && items.size() < 50) {
          while (cursor < body.size()
              && (std::isspace(static_cast<unsigned char>(body[cursor])) || body[cursor] == ',')) ++cursor;
          if (cursor >= body.size() || body[cursor] == ']') break;
          if (body[cursor] != '{') { ++cursor; continue; }

          const size_t objectStart = cursor;
          int depth = 0;
          bool inString = false;
          bool escaped = false;
          for (; cursor < body.size(); ++cursor) {
            const char ch = body[cursor];
            if (inString) {
              if (escaped) escaped = false;
              else if (ch == '\\') escaped = true;
              else if (ch == '\"') inString = false;
            } else if (ch == '\"') {
              inString = true;
            } else if (ch == '{') {
              ++depth;
            } else if (ch == '}') {
              --depth;
              if (depth == 0) {
                ++cursor;
                items.push_back(body.substr(objectStart, cursor - objectStart));
                break;
              }
            }
          }
          if (depth != 0) break;
        }

        std::string output = "VIEWER SONG QUEUE / " + std::to_string(items.size());
        if (items.empty()) {
          output += "\nNo requests yet. Viewers can use your BSR command in live chat.";
          if (songQueueLabel) songQueueLabel->set_text(StringW(output));
          return;
        }
        output += items.size() == 1 ? " SONG\n" : " SONGS\n";
        size_t shown = 0;
        for (const auto& item : items) {
          if (shown >= 3) break;
          auto song = JsonString(item, "songName");
          const auto key = JsonString(item, "beatsaverKey");
          auto requester = JsonString(item, "requesterName");
          const auto state = JsonString(item, "status");
          if (song.empty()) song = "BeatSaver map " + key;
          if (song.size() > 42) song = song.substr(0, 39) + "...";
          if (requester.size() > 16) requester = requester.substr(0, 13) + "...";
          output += state == "playing" ? "NOW PLAYING  " : "NEXT  ";
          output += song;
          if (!requester.empty()) output += "  -  " + requester;
          output += "\n";
          ++shown;
        }
        if (items.size() > shown) output += "+" + std::to_string(items.size() - shown) + " more in queue";
        while (!output.empty() && (output.back() == '\n' || output.back() == ' ')) output.pop_back();
        if (songQueueLabel) songQueueLabel->set_text(StringW(output));
      })) {
    requestInFlight = false;
    songQueueLabel->set_text(StringW("Could not start the song-queue refresh."));
  }
}

static void SaveModuleSetting(const std::string& module, bool enabled) {
  RecoverStaleHttpRequest();
  if (!isPaired || requestInFlight) return;
  requestInFlight = true;
  auto* request = CreateModuleToggleRequest(module, enabled);
  if (!request || !SendAsync(request, [module, enabled](int64_t status, const std::string& response) {
        requestInFlight = false;
        if (status < 200 || status >= 300) {
          const auto code = JsonString(response, "code");
          const auto message = JsonString(response, "message");
          SetStatus("Could not save " + module + " settings (HTTP " +
                    std::to_string(status) + "). " +
                    (message.empty() ? requestDiagnostic : code + ": " + message));
          if (module == "chat") chatEnabled = !enabled;
          if (module == "bsr-song-request") bsrEnabled = !enabled;
          RefreshModuleButtons();
          return;
        }
        SetStatus("Module setting saved to your RiftPulse account.");
        RefreshModuleButtons();
      })) {
    requestInFlight = false;
    SetStatus("Could not start the module settings request.");
  }
}

static void ToggleChat() {
  RecoverStaleHttpRequest();
  if (requestInFlight) return;
  if (!isPaired) {
    SetStatus("Link this installation to your RiftPulse account first.");
    return;
  }
  chatEnabled = !chatEnabled;
  RefreshModuleButtons();
  SaveModuleSetting("chat", chatEnabled);
}

static void SaveBsrSettings() {
  RecoverStaleHttpRequest();
  if (!isPaired || requestInFlight) {
    SetStatus("Pair this headset and wait for the current request before saving BSR settings.");
    return;
  }
  std::string normalizedCommand;
  normalizedCommand.reserve(20);
  for (const unsigned char ch : bsrCommand) {
    if (std::isalnum(ch) || ch == '_' || ch == '-') {
      normalizedCommand.push_back(static_cast<char>(std::tolower(ch)));
      if (normalizedCommand.size() >= 19) break;
    }
  }
  if (normalizedCommand.empty()) bsrCommand = "!bsr";
  else bsrCommand = "!" + normalizedCommand;
  const int cooldown = static_cast<int>(std::clamp(std::round(bsrRequesterCooldownSeconds), 0.0f, 3600.0f));
  const int limit = static_cast<int>(std::clamp(std::round(bsrQueueLimit), 1.0f, 50.0f));
  const std::string body = "{\"settings\":{\"command\":\"" + bsrCommand +
      "\",\"requesterCooldownSeconds\":" + std::to_string(cooldown) +
      ",\"queueLimit\":" + std::to_string(limit) + "}}";
  requestInFlight = true;
  auto* request = CreateHttpRequest("PATCH",
      std::string(API_BASE) + "/device/settings/modules/bsr-song-request",
      body, deviceCredential);
  if (!request || !SendAsync(request, [](int64_t status, const std::string& response) {
        requestInFlight = false;
        if (status < 200 || status >= 300) {
          SetStatus("BSR settings could not be saved. Check the device connection and try again.");
          return;
        }
        SetStatus("BSR command, cooldown, and queue size saved to your RiftPulse account.");
        if (bsrSettingsModal) bsrSettingsModal->Hide();
      })) {
    requestInFlight = false;
    SetStatus("Could not start the BSR settings save request.");
  }
}

static void ShowBsrSettingsModal() {
  if (!mainMenuRoot) return;
  LoadBsrPanelPose();
  if (bsrSettingsModal) {
    ApplyQuestDarkBackground(bsrSettingsModal->get_gameObject(),
        UnityEngine::Color(0.018f, 0.028f, 0.060f, 0.98f));
    bsrSettingsModal->Show();
    return;
  }
  bsrSettingsModal = BSML::Lite::CreateModal(
      mainMenuRoot, UnityEngine::Vector2(0.0f, 0.0f), UnityEngine::Vector2(58.0f, 47.0f),
      []() {}, true);
  if (!bsrSettingsModal) return;
  ApplyQuestDarkBackground(bsrSettingsModal->get_gameObject(),
      UnityEngine::Color(0.018f, 0.028f, 0.060f, 0.98f));
  auto* container = BSML::Lite::CreateScrollableModalContainer(bsrSettingsModal);
  if (!container) { bsrSettingsModal->Hide(); bsrSettingsModal = nullptr; return; }
  ApplyQuestDarkBackground(container, UnityEngine::Color(0.025f, 0.038f, 0.075f, 0.98f));
  BSML::Lite::CreateText(container, "RIFTPULSE  /  BSR SETTINGS", 3.0f, {0.0f, 19.0f}, {52.0f, 3.8f});
  BSML::Lite::CreateText(container, "VIEWER COMMAND AND QUEUE PROTECTION", 2.2f, {0.0f, 15.7f}, {52.0f, 2.8f});
  BSML::Lite::CreateStringSetting(container, "CHAT COMMAND", StringW(bsrCommand),
      UnityEngine::Vector2(0.0f, 11.8f), [](StringW value) {
        bsrCommand = static_cast<std::string>(value);
      });
  BSML::Lite::CreateSliderSetting(container, "REQUESTER COOLDOWN  /  SECONDS", 5.0f,
      bsrRequesterCooldownSeconds, 0.0f, 3600.0f,
      [](float value) { bsrRequesterCooldownSeconds = std::clamp(value, 0.0f, 3600.0f); });
  BSML::Lite::CreateSliderSetting(container, "MAXIMUM QUEUE SIZE", 1.0f,
      bsrQueueLimit, 1.0f, 50.0f,
      [](float value) { bsrQueueLimit = std::clamp(value, 1.0f, 50.0f); });
  BSML::Lite::CreateText(container, "FLOATING BSR PANEL DISPLAY", 2.7f, {0.0f, -8.0f}, {52.0f, 3.0f});
  BSML::Lite::CreateSliderSetting(container, "LEFT / RIGHT  -  X", 0.05f,
      GetBsrPanelSetting(0), -5.0f, 5.0f,
      [](float value) { SetBsrPanelSetting(0, value); });
  BSML::Lite::CreateSliderSetting(container, "UP / DOWN  -  Y", 0.05f,
      GetBsrPanelSetting(1), -4.0f, 4.0f,
      [](float value) { SetBsrPanelSetting(1, value); });
  BSML::Lite::CreateSliderSetting(container, "DISTANCE  -  Z", 0.05f,
      GetBsrPanelSetting(2), 0.3f, 8.0f,
      [](float value) { SetBsrPanelSetting(2, value); });
  BSML::Lite::CreateSliderSetting(container, "PANEL WIDTH", 2.0f,
      GetBsrPanelSetting(3), 60.0f, 240.0f,
      [](float value) { SetBsrPanelSetting(3, value); });
  BSML::Lite::CreateSliderSetting(container, "PANEL HEIGHT", 2.0f,
      GetBsrPanelSetting(4), 40.0f, 180.0f,
      [](float value) { SetBsrPanelSetting(4, value); });
  BSML::Lite::CreateSliderSetting(container, "ROTATION  -  PITCH", 1.0f,
      GetBsrPanelSetting(5), -180.0f, 180.0f,
      [](float value) { SetBsrPanelSetting(5, value); });
  BSML::Lite::CreateSliderSetting(container, "ROTATION  -  YAW", 1.0f,
      GetBsrPanelSetting(6), 0.0f, 360.0f,
      [](float value) { SetBsrPanelSetting(6, value); });
  BSML::Lite::CreateSliderSetting(container, "ROTATION  -  ROLL", 1.0f,
      GetBsrPanelSetting(7), -180.0f, 180.0f,
      [](float value) { SetBsrPanelSetting(7, value); });
  BSML::Lite::CreateUIButton(container->get_transform(), "SAVE BSR SETTINGS", "PracticeButton",
      UnityEngine::Vector2(0.0f, 0.0f), UnityEngine::Vector2(45.0f, 3.6f),
      []() { SaveBsrSettings(); });
  BSML::Lite::CreateUIButton(container->get_transform(), "RE-CENTER REQUEST PANEL", "PracticeButton",
      UnityEngine::Vector2(0.0f, 0.0f), UnityEngine::Vector2(45.0f, 3.6f),
      []() { RiftPulse::RecenterBsrQueuePanel(); });
  auto* bsrSettingsInfo = BSML::Lite::CreateText(container,
      "Cooldown 0 disables the limit. Queue size is 1–50 requests. Settings sync to your account.",
      2.1f, {0.0f, -18.0f}, {52.0f, 3.8f});
  if (bsrSettingsInfo) bsrSettingsInfo->set_alignment(TMPro::TextAlignmentOptions::Center);
  bsrSettingsModal->Show();
}
static void ToggleBsr() {
  RecoverStaleHttpRequest();
  if (requestInFlight) return;
  if (!isPaired) {
    SetStatus("Link this installation to your RiftPulse account first.");
    return;
  }
  bsrEnabled = !bsrEnabled;
  RefreshModuleButtons();
  SaveModuleSetting("bsr-song-request", bsrEnabled);
}

static void ResumePairing() {
  RecoverStaleHttpRequest();
  if (requestInFlight) return;
  if (!LoadOrCreateIdentity()) {
    SetStatus("Could not load this headset's secure RiftPulse identity.");
    return;
  }

  std::string savedCode;
  std::string savedChallengeId;
  LoadPairingState(savedCode, savedChallengeId);
  pairingCode = savedCode;
  RefreshPairingCodeLabel();
  challengeId = savedChallengeId;
  if (codeButton) BSML::Lite::SetButtonText(codeButton, "GENERATE SECURE CODE");

  requestInFlight = true;
  SetStatus("Restoring this headset's pairing with RiftPulse...");
  auto* request = CreatePairingResumeRequest();
  if (!request || !SendAsync(request, [](int64_t status, const std::string& body) {
        requestInFlight = false;
        if (status == 404) {
          challengeId.clear();
          pairingCode.clear();
          RefreshPairingCodeLabel();
          isPaired = false;
          ClearPairingState();
          if (codeButton) BSML::Lite::SetButtonText(codeButton, "GENERATE SECURE CODE");
          if (checkButton) BSML::Lite::SetButtonText(checkButton, "CHECK LINK STATUS");
          if (chatButton) BSML::Lite::SetButtonText(chatButton, "CHAT MODULE: LOCKED");
          if (bsrButton) BSML::Lite::SetButtonText(bsrButton, "BSR MODULE: LOCKED");
          SetStatus("No active pairing session was found. Generate a new five-digit code to connect this headset.");
          return;
        }
        if (status < 200 || status >= 300) {
          const auto message = JsonString(body, "message");
          SetStatus("Could not restore pairing (HTTP " + std::to_string(status) +
                    "). " + (message.empty() ? requestDiagnostic : message) +
                    "\nPress CHECK PAIRING STATUS to retry.");
          return;
        }

        challengeId = JsonString(body, "challengeId");
        const auto state = JsonString(body, "status");
        // A still-valid linked device can be recovered from its credential
        // even if the historical pairing_challenges row is no longer present.
        // In that case the server intentionally returns an empty challenge ID.
        if ((state != "pending" && state != "claimed") ||
            (state == "pending" && challengeId.empty())) {
          SetStatus("RiftPulse returned an invalid pairing recovery response. Generate a new code and retry.");
          return;
        }
        SavePairingState(pairingCode, challengeId);
        if (state == "claimed") {
          isPaired = true;
          if (checkButton) BSML::Lite::SetButtonText(checkButton, "ACCOUNT LINKED");
          SetStatus("ACCOUNT LINK CONFIRMED\n\nLoading your Chat and BSR settings...");
          LoadModuleSettings();
        } else {
          isPaired = false;
          if (checkButton) BSML::Lite::SetButtonText(checkButton, "CHECK LINK STATUS");
          SetStatus("PAIRING SESSION RESTORED\n\nYour five-digit code is ready. Enter it on app.riftpulse.me, then check pairing status.");
        }
      })) {
    requestInFlight = false;
    SetStatus("Could not start pairing recovery. " + requestDiagnostic +
              "\nPress CHECK PAIRING STATUS to retry.");
  }
}

static void CheckPairingStatus() {
  RecoverStaleHttpRequest();
  if (requestInFlight) return;
  if (challengeId.empty()) {
    ResumePairing();
    return;
  }
  requestInFlight = true;
  SetStatus("Checking whether the website has linked this installation...");
  auto* request = CreateGetRequest(
      std::string(API_BASE) + "/pairing/challenges/" + challengeId);
  if (!request || !SendAsync(request, [](int64_t status, const std::string& body) {
        requestInFlight = false;
        if (status == 404) {
          challengeId.clear();
          ResumePairing();
          return;
        }
        if (status < 200 || status >= 300) {
          SetStatus("Pairing check failed (HTTP " + std::to_string(status) +
                    "). " + requestDiagnostic);
          return;
        }
        const auto state = JsonString(body, "status");
        if (state == "claimed") {
          SavePairingState(pairingCode, challengeId);
          isPaired = true;
          if (checkButton) BSML::Lite::SetButtonText(checkButton, "ACCOUNT LINKED");
          SetStatus("ACCOUNT LINK CONFIRMED\n\nLoading your Chat and BSR settings...");
          LoadModuleSettings();
        } else if (state == "expired" || state == "revoked") {
          challengeId.clear();
          pairingCode.clear();
          RefreshPairingCodeLabel();
          ClearPairingState();
          if (codeButton) BSML::Lite::SetButtonText(codeButton, "GENERATE SECURE CODE");
          SetStatus("This pairing code expired. Generate a new code to try again.");
        } else if (state == "pending") {
          SetStatus("Waiting for website confirmation. Enter the five-digit code on RiftPulse, then check again.");
        } else {
          SetStatus("RiftPulse returned an unknown pairing status. Try checking again.");
        }
      })) {
    requestInFlight = false;
    SetStatus("Could not start the pairing status request. " + requestDiagnostic);
  }
}

static void GeneratePairingCode() {
  RecoverStaleHttpRequest();
  if (requestInFlight) return;
  requestInFlight = true;
  challengeId.clear();
  isPaired = false;
  if (checkButton) BSML::Lite::SetButtonText(checkButton, "CHECK LINK STATUS");
  if (chatButton) BSML::Lite::SetButtonText(chatButton, "CHAT MODULE: LOCKED");
  if (bsrButton) BSML::Lite::SetButtonText(bsrButton, "BSR MODULE: LOCKED");

  if (!LoadOrCreateIdentity()) {
    requestInFlight = false;
    SetStatus("Could not securely create this installation identity. Check Quest storage permissions.");
    return;
  }

  pairingCode = MakePairingCode();
  RefreshPairingCodeLabel();
  if (pairingCode.empty()) {
    requestInFlight = false;
    SetStatus("Secure random number generation failed. Please restart Beat Saber and try again.");
    return;
  }
  challengeId.clear();
  SavePairingState(pairingCode, {});
  if (codeButton) BSML::Lite::SetButtonText(codeButton, "GENERATE SECURE CODE");
  SetStatus("Registering your five-digit code with RiftPulse...");

  const auto code = pairingCode;
  auto* request = CreatePairingChallengeRequest(code);
  if (!request || !SendAsync(request, [code](int64_t status, const std::string& response) {
        requestInFlight = false;
        if (status != 201) {
          const auto errorCode = JsonString(response, "code");
          const auto message = JsonString(response, "message");
          std::string detail = requestDiagnostic;
          if (!message.empty()) detail = errorCode + ": " + message;
          if (detail.size() > 180) detail.resize(180);
          SetStatus("RiftPulse registration response (HTTP " +
                    std::to_string(status) + "). " + detail +
                    "\nPress CHECK PAIRING STATUS to recover or generate a new code.");
          return;
        }
        challengeId = JsonString(response, "challengeId");
        if (challengeId.empty()) {
          SetStatus("RiftPulse registered the code but did not return its challenge ID. Checking for the saved session...");
          ResumePairing();
          return;
        }
        SavePairingState(code, challengeId);
        SetStatus("PAIRING CODE REGISTERED\n\nEnter the five-digit code shown above on the RiftPulse website. Then press CHECK PAIRING STATUS.");
        if (checkButton) BSML::Lite::SetButtonText(checkButton, "CHECK LINK STATUS");
      })) {
    requestInFlight = false;
    const std::string detail = requestDiagnostic.empty()
        ? "Unity could not create or start the HTTPS request."
        : requestDiagnostic;
    SetStatus("Could not start the pairing request.\n" + detail +
              "\nYou can retry with CHECK PAIRING STATUS.");
  }
}

static void ShowWorldChatPanel();
static UnityEngine::Sprite* GetWorldChatWhiteSprite();
// Native Quest canvases can leave custom white-sprite Images at their default
// white tint after a layout rebuild. Apply the surface color directly to the
// CanvasRenderer while keeping the Image vertex color neutral.
static void ApplyQuestImageTint(
    UnityEngine::GameObject* object, UnityEngine::UI::Image* image,
    UnityEngine::Color tint) {
  (void)object;
  if (!image) return;
  image->set_color(tint);
  image->set_enabled(true);
}

static void CreateQuestMenuCardPart(
    UnityEngine::Transform* parent, const std::string& name,
    UnityEngine::Vector2 size, UnityEngine::Vector2 position,
    UnityEngine::Color color) {
  if (!parent || !GetWorldChatWhiteSprite()) return;
  ArrayW<System::Type*> componentTypes{
      static_cast<System::Type*>(csTypeOf(UnityEngine::RectTransform*)),
      static_cast<System::Type*>(csTypeOf(UnityEngine::UI::Image*))
  };
  auto* partObject = UnityEngine::GameObject::New_ctor(StringW(name), componentTypes);
  if (!partObject) return;
  auto* rect = partObject->GetComponent<UnityEngine::RectTransform*>();
  auto* image = partObject->GetComponent<UnityEngine::UI::Image*>();
  if (!rect || !image) {
    UnityEngine::Object::Destroy(partObject);
    return;
  }
  rect->SetParent(parent, false);
  rect->set_anchorMin(UnityEngine::Vector2(0.5f, 0.5f));
  rect->set_anchorMax(UnityEngine::Vector2(0.5f, 0.5f));
  rect->set_pivot(UnityEngine::Vector2(0.5f, 0.5f));
  rect->set_anchoredPosition(position);
  rect->set_sizeDelta(size);
  image->set_sprite(GetWorldChatWhiteSprite());
  ApplyQuestImageTint(partObject, image, color);
  image->set_raycastTarget(false);
  mainMenuObjects.push_back(partObject);
}

static void CreateQuestMenuCard(
    UnityEngine::Transform* parent, const std::string& name,
    UnityEngine::Vector2 center, UnityEngine::Vector2 size) {
  // RiftPulse Nexus: layered midnight surfaces, violet top edge, cyan signal rail.
  CreateQuestMenuCardPart(parent, name + " Glass Surface", size, center,
      UnityEngine::Color(0.018f, 0.028f, 0.060f, 0.94f));
  CreateQuestMenuCardPart(parent, name + " Violet Header",
      UnityEngine::Vector2(std::max(1.0f, size.x - 1.0f), 0.48f),
      UnityEngine::Vector2(center.x, center.y + size.y * 0.5f - 0.48f),
      UnityEngine::Color(0.48f, 0.27f, 0.92f, 0.98f));
  CreateQuestMenuCardPart(parent, name + " Cyan Signal Rail",
      UnityEngine::Vector2(0.34f, std::max(1.0f, size.y - 1.8f)),
      UnityEngine::Vector2(center.x - size.x * 0.5f + 0.42f, center.y - 0.42f),
      UnityEngine::Color(0.08f, 0.78f, 0.92f, 0.95f));
}

static void TrackMainMenuObject(UnityEngine::GameObject* object) {
  if (object) mainMenuObjects.push_back(object);
}

#include "menu-layout-port.inc"

static void BuildRiftPulseMenu(HMUI::ViewController* viewController,
                               bool firstActivation,
                               bool addedToHierarchy,
                               bool screenSystemEnabling) {
  if (!viewController) return;
  riftPulseMenuViewController = viewController;
  mainMenuRoot = viewController->get_transform();
  auto root = mainMenuRoot;

  // A soft restart may reuse the registered ViewController but destroy the
  // child objects created during its first activation. Reuse live children;
  // rebuild the page when the old children have been destroyed.
  bool existingPageIsAlive = !firstActivation && !mainMenuObjects.empty();
  if (existingPageIsAlive) {
    for (auto* object : mainMenuObjects) {
      if (!object || !object->get_gameObject()) { existingPageIsAlive = false; break; }
    }
  }
  if (existingPageIsAlive) {
    for (auto* object : mainMenuObjects)
      if (object && object->get_gameObject()) object->get_gameObject()->SetActive(true);
    ResumePairing();
    return;
  }

  // Preserve the native ViewController orientation. The root-level 180-degree
  // correction made the Quest menu appear from its back side.
  mainMenuObjects.clear();
  // The BSML main-menu view can include a full-page default white Image. It is
  // not part of RiftPulse's content, so remove that inherited surface.
  if (auto* rootImage = viewController->get_gameObject()->GetComponent<UnityEngine::UI::Image*>()) {
    rootImage->set_enabled(false);
  }
  LoadWorldChatSettings();

  BuildRiftPulseMenuQuestLayout(root);
  ResumePairing();
  return;


  // Shared PCVR / Quest design blueprint: brand header, device-link rail,
  // paired module tiles, then a full-width spatial-display control deck.
  CreateQuestMenuCard(root, "RiftPulse Nexus Main Frame",
      UnityEngine::Vector2(0.0f, -4.0f), UnityEngine::Vector2(64.0f, 55.0f));
  CreateQuestMenuCard(root, "RiftPulse Device Link",
      UnityEngine::Vector2(-15.0f, -4.5f), UnityEngine::Vector2(30.0f, 26.0f));
  CreateQuestMenuCard(root, "RiftPulse Live Chat",
      UnityEngine::Vector2(15.0f, -2.0f), UnityEngine::Vector2(29.0f, 15.4f));
  CreateQuestMenuCard(root, "RiftPulse Song Requests",
      UnityEngine::Vector2(15.0f, -15.8f), UnityEngine::Vector2(29.0f, 11.0f));
  CreateQuestMenuCard(root, "RiftPulse Spatial Display",
      UnityEngine::Vector2(0.0f, -26.6f), UnityEngine::Vector2(59.0f, 8.8f));

  heading = BSML::Lite::CreateText(
      root, "RIFTPULSE", 5.2f,
      {0.0f, 17.0f}, {58.0f, 6.0f});
  if (heading) TrackMainMenuObject(heading->get_gameObject());

  instructions = BSML::Lite::CreateText(
      root, "NEXUS  /  STREAM COMMAND", 2.8f,
      {0.0f, 12.6f}, {58.0f, 3.0f});
  if (instructions) TrackMainMenuObject(instructions->get_gameObject());

  auto* tagline = BSML::Lite::CreateText(
      root, "YOUR STREAM. ONE CONTROL SURFACE.", 2.35f,
      {0.0f, 9.7f}, {58.0f, 2.8f});
  if (tagline) TrackMainMenuObject(tagline->get_gameObject());

  auto* pairingTitle = BSML::Lite::CreateText(
      root, "01  /  DEVICE LINK", 3.6f,
      {-15.0f, 4.0f}, {27.0f, 3.5f});
  if (pairingTitle) TrackMainMenuObject(pairingTitle->get_gameObject());

  auto* pairingCaption = BSML::Lite::CreateText(
      root, "PAIRING CODE", 2.55f,
      {-15.0f, 0.5f}, {27.0f, 2.8f});
  if (pairingCaption) TrackMainMenuObject(pairingCaption->get_gameObject());

  pairingCodeLabel = BSML::Lite::CreateText(
      root, pairingCode.empty() ? "-----" : pairingCode, 6.2f,
      {-15.0f, -3.2f}, {27.0f, 4.2f});
  if (pairingCodeLabel) TrackMainMenuObject(pairingCodeLabel->get_gameObject());

  overview = BSML::Lite::CreateText(
      root, "Generate a code to connect this installation to your RiftPulse account.",
      1.85f, {-15.0f, -6.4f}, {27.0f, 2.3f});
  if (overview) TrackMainMenuObject(overview->get_gameObject());

  codeButton = BSML::Lite::CreateUIButton(
      root, "GENERATE SECURE CODE", "PracticeButton",
      UnityEngine::Vector2({-15.0f, -10.0f}), UnityEngine::Vector2({25.5f, 4.0f}),
      []() { GeneratePairingCode(); });
  if (codeButton) TrackMainMenuObject(codeButton->get_gameObject());

  checkButton = BSML::Lite::CreateUIButton(
      root, "CHECK LINK STATUS", "PracticeButton",
      UnityEngine::Vector2({-15.0f, -13.6f}), UnityEngine::Vector2({25.5f, 3.4f}),
      []() { CheckPairingStatus(); });
  if (checkButton) TrackMainMenuObject(checkButton->get_gameObject());

  accountPlanLabel = BSML::Lite::CreateText(
      root, accountPlanStatusText, 2.0f,
      {-15.0f, -16.3f}, {27.0f, 1.8f});
  if (accountPlanLabel) TrackMainMenuObject(accountPlanLabel->get_gameObject());

  auto* chatTitle = BSML::Lite::CreateText(
      root, "02  /  LIVE CHAT", 3.5f,
      {15.0f, 4.0f}, {26.0f, 3.2f});
  if (chatTitle) TrackMainMenuObject(chatTitle->get_gameObject());

  auto* chatDescription = BSML::Lite::CreateText(
      root, "Combined platform chat and supported stream events.",
      2.5f, {15.0f, 0.0f}, {26.0f, 3.2f});
  if (chatDescription) TrackMainMenuObject(chatDescription->get_gameObject());

  auto* customizePanelButton = BSML::Lite::CreateUIButton(
      root, "OPEN CHAT DISPLAY LAB", "PracticeButton",
      UnityEngine::Vector2({15.0f, -4.5f}), UnityEngine::Vector2({25.5f, 3.4f}),
      []() { ShowChatPanelSettingsModal(); });
  if (customizePanelButton) TrackMainMenuObject(customizePanelButton->get_gameObject());

  chatButton = BSML::Lite::CreateUIButton(
      root, "CHAT MODULE: LOCKED", "PracticeButton",
      UnityEngine::Vector2({15.0f, -8.0f}), UnityEngine::Vector2({25.5f, 3.4f}),
      []() { ToggleChat(); });
  if (chatButton) TrackMainMenuObject(chatButton->get_gameObject());

  auto* bsrTitle = BSML::Lite::CreateText(
      root, "03  /  SONG REQUESTS", 3.3f,
      {15.0f, -12.2f}, {26.0f, 3.2f});
  if (bsrTitle) TrackMainMenuObject(bsrTitle->get_gameObject());

  auto* bsrDescription = BSML::Lite::CreateText(
      root, "Let viewers request songs through connected chats.",
      2.5f, {15.0f, -15.2f}, {26.0f, 3.1f});
  if (bsrDescription) TrackMainMenuObject(bsrDescription->get_gameObject());

  bsrButton = BSML::Lite::CreateUIButton(
      root, "BSR MODULE: LOCKED", "PracticeButton",
      UnityEngine::Vector2({15.0f, -19.0f}), UnityEngine::Vector2({25.5f, 3.4f}),
      []() { ToggleBsr(); });
  if (bsrButton) TrackMainMenuObject(bsrButton->get_gameObject());

  auto* displayTitle = BSML::Lite::CreateText(
      root, "04  /  SPATIAL DISPLAY", 3.2f,
      {-12.8f, -23.4f}, {29.0f, 2.6f});
  if (displayTitle) TrackMainMenuObject(displayTitle->get_gameObject());

  auto* displayDescription = BSML::Lite::CreateText(
      root, "Position and size your floating chat surface.",
      2.2f, {-12.8f, -26.0f}, {29.0f, 2.2f});
  if (displayDescription) TrackMainMenuObject(displayDescription->get_gameObject());

  auto* configureDisplayButton = BSML::Lite::CreateUIButton(
      root, "DISPLAY SETTINGS", "PracticeButton",
      UnityEngine::Vector2({15.0f, -23.7f}), UnityEngine::Vector2({24.0f, 3.2f}),
      []() { ShowChatPanelSettingsModal(); });
  if (configureDisplayButton) TrackMainMenuObject(configureDisplayButton->get_gameObject());

  auto* recenterDisplayButton = BSML::Lite::CreateUIButton(
      root, "RE-CENTER CHAT PANEL", "PracticeButton",
      UnityEngine::Vector2({15.0f, -28.1f}), UnityEngine::Vector2({24.0f, 3.2f}),
      []() { ShowWorldChatPanel(); });
  if (recenterDisplayButton) TrackMainMenuObject(recenterDisplayButton->get_gameObject());

  ResumePairing();
}

static std::string worldChatSessionStartedAt;

MOD_EXTERN_FUNC void setup(CModInfo *info) noexcept {
  *info = modInfo.to_c();
  worldChatSessionStartedAt.clear(); // initialized from the server on the first successful feed response
}

DEFINE_TYPE(RiftPulse, ChatPanelDriver);
DEFINE_TYPE(RiftPulse, BsrPanelDriver);

static BSML::FloatingScreen* worldChatPanel = nullptr;
static TMPro::TextMeshProUGUI* worldChatText = nullptr;
static TMPro::TextMeshProUGUI* worldChatHandleLabel = nullptr;
static UnityEngine::UI::Button* worldChatLockButton = nullptr;
static UnityEngine::UI::Image* worldChatLockBody = nullptr;
static UnityEngine::RectTransform* worldChatLockShackleRightRect = nullptr;
static UnityEngine::RectTransform* worldChatLockShackleTopRect = nullptr;
static UnityEngine::Sprite* worldChatWhiteSprite = nullptr;
static UnityEngine::RectTransform* worldChatPlatformMarkRects[6] = {};
static UnityEngine::RectTransform* worldChatSurfaceRect = nullptr;
static UnityEngine::RectTransform* worldChatHeaderRect = nullptr;
static UnityEngine::RectTransform* worldChatRailRect = nullptr;
static bool worldChatLocked = false;
static bool worldChatRequestInFlight = false;
static float worldChatRequestStartedAt = 0.0f;
static bool worldChatNeedsReposition = false;
static bool worldChatModuleEnabled = true;
static bool worldChatPairingPromptVisible = false;
static float worldChatNextPoll = 0.0f;
static float worldChatNextPlacementSave = 0.0f;
static bool worldChatHasSavedPanelPose = false;
static UnityEngine::Vector3 worldChatLastSavedPanelPosition;
static UnityEngine::Quaternion worldChatLastSavedPanelRotation = UnityEngine::Quaternion(0.0f, 0.0f, 0.0f, 1.0f);

static bool EnsureWorldChatDriver();

static bool IsRiftPulseGameplayScene() {
  try {
    const auto activeScene = UnityEngine::SceneManagement::SceneManager::GetActiveScene();
    const auto name = static_cast<std::string>(
        UnityEngine::SceneManagement::Scene::GetNameInternal(activeScene.m_Handle));
    return name.find("GameCore") != std::string::npos ||
           name.find("Gameplay") != std::string::npos;
  } catch (...) { return false; }
}

static void InitializeWorldChatPlacementProfile() {
  if (worldChatProfileInitialized) return;
  worldChatActiveGameplayProfile = IsRiftPulseGameplayScene();
  worldChatProfileInitialized = true;
}

static std::string WorldChatPlacementPath() {
  InitializeWorldChatPlacementProfile();
  const auto name = worldChatActiveGameplayProfile
      ? "riftpulse-world-chat-position-game.dat"
      : "riftpulse-world-chat-position-menu.dat";
  const auto path = RiftPulseDataFile(name);
  if (!worldChatActiveGameplayProfile) {
    std::ifstream current(path, std::ios::binary);
    if (!current.good()) {
      current.close();
      const auto legacy = RiftPulseDataFile("riftpulse-world-chat-position.dat");
      std::ifstream previous(legacy, std::ios::binary);
      if (previous.good()) { previous.close(); rename(legacy.c_str(), path.c_str()); }
    }
  }
  return path;
}

static std::string WorldChatSettingsPath() {
  InitializeWorldChatPlacementProfile();
  const auto name = worldChatActiveGameplayProfile
      ? "riftpulse-world-chat-settings-game.dat"
      : "riftpulse-world-chat-settings-menu.dat";
  const auto path = RiftPulseDataFile(name);
  if (!worldChatActiveGameplayProfile) {
    std::ifstream current(path, std::ios::binary);
    if (!current.good()) {
      current.close();
      const auto legacy = RiftPulseDataFile("riftpulse-world-chat-settings.dat");
      std::ifstream previous(legacy, std::ios::binary);
      if (previous.good()) { previous.close(); rename(legacy.c_str(), path.c_str()); }
    }
  }
  return path;
}

static UnityEngine::Vector3 WorldChatAnchorPosition(UnityEngine::Transform* cameraTransform) {
  if (!cameraTransform) return UnityEngine::Vector3(0.0f, 0.0f, 0.0f);
  // Use the XR tracking-origin root, not the moving HMD camera position.
  auto root = cameraTransform->get_root();
  return root ? root->get_position() : cameraTransform->get_position();
}

static void LoadWorldChatSettings() {
  if (worldChatSettingsLoaded) return;
  worldChatSettingsLoaded = true;
  std::ifstream input(WorldChatSettingsPath());
  if (!input) return;
  float x = worldChatSettings.x, y = worldChatSettings.y, z = worldChatSettings.z;
  float width = worldChatSettings.width, height = worldChatSettings.height;
  if (input >> x >> y >> z >> width >> height) {
    worldChatSettings.x = std::clamp(x, -5.0f, 5.0f);
    worldChatSettings.y = std::clamp(y, -4.0f, 4.0f);
    worldChatSettings.z = std::clamp(z, 0.3f, 8.0f);
    worldChatSettings.width = std::clamp(width, 60.0f, 240.0f);
    worldChatSettings.height = std::clamp(height, 40.0f, 180.0f);
    // The previous untouched defaults (110 x 70) produced an oversized
    // floating sheet in Quest. Migrate only that exact default to a more
    // readable headset-sized chat panel; preserve user-custom dimensions.
    if (std::abs(worldChatSettings.width - 110.0f) < 0.001f &&
        std::abs(worldChatSettings.height - 70.0f) < 0.001f) {
      worldChatSettings.width = 88.0f;
      worldChatSettings.height = 54.0f;
    }
    float rx = 0.0f, ry = 0.0f, rz = 0.0f, rw = 1.0f;
    int hasRotation = 0;
    int coordinateFrame = 0;
    if (input >> rx >> ry >> rz >> rw >> hasRotation >> coordinateFrame) {
      if (coordinateFrame == 4 || coordinateFrame == 3) {
        worldChatSettings.rotationOffset = UnityEngine::Quaternion(rx, ry, rz, rw);
        worldChatSettings.hasRotationOffset = hasRotation == 1;
        if (coordinateFrame == 3 && worldChatSettings.hasRotationOffset) {
          const auto faceCorrection = UnityEngine::Quaternion::Euler(0.0f, 180.0f, 0.0f);
          worldChatSettings.rotationOffset = UnityEngine::Quaternion::op_Multiply(
              UnityEngine::Quaternion::Inverse(faceCorrection), worldChatSettings.rotationOffset);
        }
        if (coordinateFrame == 4) {
          input >> worldChatSettings.textSize >> worldChatSettings.padding
                >> worldChatSettings.nameColorMode
                >> worldChatSettings.rotationEuler.x
                >> worldChatSettings.rotationEuler.y
                >> worldChatSettings.rotationEuler.z;
        }
      } else if (coordinateFrame == 2) {
        // Frame 2 saved a 180-degree yaw compensation because the previous
        // build assumed the FloatingScreen rendered its front on the -Z face.
        // Remove that compensation while migrating so an already-adjusted
        // panel keeps the exact same visible world rotation after this update.
        const auto legacyOffset = UnityEngine::Quaternion(rx, ry, rz, rw);
        const auto oldFaceCorrection = UnityEngine::Quaternion(0.0f, 1.0f, 0.0f, 0.0f);
        worldChatSettings.rotationOffset = UnityEngine::Quaternion::op_Multiply(
            legacyOffset, oldFaceCorrection);
        worldChatSettings.hasRotationOffset = hasRotation == 1;
        SaveWorldChatSettings();
      } else {
        // Older offsets used pitched headset axes. Preserve position and size,
        // but initialize a level, front-facing rotation using the corrected basis.
        worldChatSettings.rotationOffset = UnityEngine::Quaternion(0.0f, 0.0f, 0.0f, 1.0f);
        worldChatSettings.hasRotationOffset = false;
        SaveWorldChatSettings();
      }
    } else {
      worldChatSettings.rotationOffset = UnityEngine::Quaternion(0.0f, 0.0f, 0.0f, 1.0f);
      worldChatSettings.hasRotationOffset = false;
      SaveWorldChatSettings();
    }
    if (coordinateFrame == 4) {
      worldChatSettings.textSize = std::clamp(worldChatSettings.textSize, 1.4f, 6.0f);
      worldChatSettings.padding = std::clamp(worldChatSettings.padding, 0.0f, 10.0f);
      worldChatSettings.nameColorMode = std::clamp(worldChatSettings.nameColorMode, 0, 1);
      worldChatSettings.rotationEuler.x = std::clamp(worldChatSettings.rotationEuler.x, -180.0f, 180.0f);
      worldChatSettings.rotationEuler.y = std::clamp(worldChatSettings.rotationEuler.y, 0.0f, 360.0f);
      worldChatSettings.rotationEuler.z = std::clamp(worldChatSettings.rotationEuler.z, -180.0f, 180.0f);
    }
    // Migrate known untouched defaults from older builds. A centered origin with
    // zero height offset placed the panel at floor level; the corrected default
    // anchors it at a comfortable upright viewing height.
    if (std::abs(worldChatSettings.x) < 0.0001f &&
        std::abs(worldChatSettings.y) < 0.0001f &&
        std::abs(worldChatSettings.z - 2.15f) < 0.0001f) {
      worldChatSettings.y = 1.1f;
      worldChatSettings.z = 2.25f;
      SaveWorldChatSettings();
    }
    if (std::abs(worldChatSettings.x - 0.72f) < 0.0001f &&
        std::abs(worldChatSettings.y + 0.12f) < 0.0001f &&
        std::abs(worldChatSettings.z - 2.15f) < 0.0001f) {
      worldChatSettings.x = 0.0f;
      worldChatSettings.y = 1.1f;
      worldChatSettings.z = 2.25f;
      SaveWorldChatSettings();
    }
  }
}

static void SaveWorldChatSettings() {
  const auto path = WorldChatSettingsPath();
  if (path.empty()) return;
  const auto temporaryPath = path + ".tmp";
  {
    std::ofstream output(temporaryPath, std::ios::out | std::ios::trunc);
    if (!output) return;
    output.precision(9);
    output << worldChatSettings.x << " " << worldChatSettings.y << " "
           << worldChatSettings.z << " " << worldChatSettings.width << " "
           << worldChatSettings.height << " "
           << worldChatSettings.rotationOffset.x << " " << worldChatSettings.rotationOffset.y << " "
           << worldChatSettings.rotationOffset.z << " " << worldChatSettings.rotationOffset.w << " "
           << (worldChatSettings.hasRotationOffset ? 1 : 0) << " 4 "
           << worldChatSettings.textSize << " " << worldChatSettings.padding << " "
           << worldChatSettings.nameColorMode << " "
           << worldChatSettings.rotationEuler.x << " " << worldChatSettings.rotationEuler.y << " "
           << worldChatSettings.rotationEuler.z << "\n";
    output.flush();
    if (!output.good()) { unlink(temporaryPath.c_str()); return; }
  }
  if (rename(temporaryPath.c_str(), path.c_str()) != 0) unlink(temporaryPath.c_str());
}

static std::string ReadJsonStringField(const std::string& json, const std::string& key) {
  const std::string marker = "\"" + key + "\"";
  auto position = json.find(marker);
  if (position == std::string::npos) return {};
  position = json.find(':', position + marker.size());
  if (position == std::string::npos) return {};
  position = json.find('"', position + 1);
  if (position == std::string::npos) return {};
  std::string value;
  bool escaped = false;
  for (size_t i = position + 1; i < json.size(); ++i) {
    const char ch = json[i];
    if (escaped) {
      switch (ch) {
        case 'n': value.push_back(' '); break;
        case 'r': break;
        case 't': value.push_back(' '); break;
        default: value.push_back(ch); break;
      }
      escaped = false;
    } else if (ch == '\\') {
      escaped = true;
    } else if (ch == '"') {
      break;
    } else {
      value.push_back(ch);
    }
  }
  return value;
}

static std::string EscapeChatRichText(std::string value, size_t maxLength) {
  if (value.size() > maxLength) {
    size_t cut = maxLength;
    while (cut > 0 && cut < value.size()
           && (static_cast<unsigned char>(value[cut]) & 0xC0u) == 0x80u) --cut;
    value.resize(cut); // Never split a UTF-8 display-name character.
  }
  std::string safe;
  safe.reserve(value.size() + 16);
  for (const char ch : value) {
    if (ch == '<') safe += "&lt;";
    else if (ch == '>') safe += "&gt;";
    else if (ch == '&') safe += "&amp;";
    else if (ch == '\r' || ch == '\n') safe.push_back(' ');
    else if (static_cast<unsigned char>(ch) >= 0x20) safe.push_back(ch);
  }
  return safe;
}

static void SaveWorldChatRotationOffset(UnityEngine::Quaternion worldRotation,
                                       UnityEngine::Quaternion cameraRotation) {
  // Store any manual drag offset relative to the user-configured Euler rotation.
  const auto configured = UnityEngine::Quaternion::Euler(worldChatSettings.rotationEuler);
  const auto baseRotation = UnityEngine::Quaternion::op_Multiply(cameraRotation, configured);
  worldChatSettings.rotationOffset = UnityEngine::Quaternion::op_Multiply(
      UnityEngine::Quaternion::Inverse(baseRotation), worldRotation);
  worldChatSettings.hasRotationOffset = true;
  SaveWorldChatSettings();
}

static UnityEngine::Quaternion GetInitialWorldChatPanelRotation(
    UnityEngine::Transform* cameraTransform, UnityEngine::Vector3 panelPosition) {
  LoadWorldChatSettings();
  const auto configured = UnityEngine::Quaternion::Euler(worldChatSettings.rotationEuler);
  const auto baseRotation = UnityEngine::Quaternion::op_Multiply(
      WorldChatHorizontalCameraRotation(cameraTransform), configured);
  return worldChatSettings.hasRotationOffset
      ? UnityEngine::Quaternion::op_Multiply(baseRotation, worldChatSettings.rotationOffset)
      : baseRotation;
}

static void ResetWorldChatPanelPoseBaseline() {
  if (!worldChatPanel) {
    worldChatHasSavedPanelPose = false;
    return;
  }
  worldChatLastSavedPanelPosition = worldChatPanel->get_ScreenPosition();
  worldChatLastSavedPanelRotation = worldChatPanel->get_ScreenRotation();
  worldChatHasSavedPanelPose = true;
}

static void SaveWorldChatPlacement() {
  if (!worldChatPanel) {
    worldChatHasSavedPanelPose = false;
    return;
  }
  const auto position = worldChatPanel->get_ScreenPosition();
  const auto rotation = worldChatPanel->get_ScreenRotation();
  if (!worldChatHasSavedPanelPose) {
    ResetWorldChatPanelPoseBaseline();
    return;
  }

  const float dx = position.x - worldChatLastSavedPanelPosition.x;
  const float dy = position.y - worldChatLastSavedPanelPosition.y;
  const float dz = position.z - worldChatLastSavedPanelPosition.z;
  const bool positionChanged = (dx * dx + dy * dy + dz * dz) >= 0.000025f; // 5 mm
  float rotationDot =
      rotation.x * worldChatLastSavedPanelRotation.x +
      rotation.y * worldChatLastSavedPanelRotation.y +
      rotation.z * worldChatLastSavedPanelRotation.z +
      rotation.w * worldChatLastSavedPanelRotation.w;
  if (rotationDot < 0.0f) rotationDot = -rotationDot;
  const bool rotationChanged = (1.0f - rotationDot) >= 0.00002f;
  if (!positionChanged && !rotationChanged) return;

  const float now = UnityEngine::Time::get_realtimeSinceStartup();
  if (now < worldChatNextPlacementSave) return;
  auto camera = UnityEngine::Camera::get_main();
  if (!camera || !camera->get_transform()) return;
  auto cameraTransform = camera->get_transform();

  // A FloatingScreen stays world-space while the player looks around. Persist
  // headset-relative X/Y/Z only when the panel itself has moved (or rotated),
  // never simply because the headset/camera moved.
  const auto cameraPosition = WorldChatAnchorPosition(cameraTransform);
  const auto right = WorldChatHorizontalRight(cameraTransform);
  const auto forward = WorldChatHorizontalForward(cameraTransform);
  const float relativeX =
      (position.x - cameraPosition.x) * right.x +
      (position.z - cameraPosition.z) * right.z;
  const float relativeY = position.y - cameraPosition.y;
  const float relativeZ =
      (position.x - cameraPosition.x) * forward.x +
      (position.z - cameraPosition.z) * forward.z;
  worldChatSettings.x = std::clamp(relativeX, -5.0f, 5.0f);
  worldChatSettings.y = std::clamp(relativeY, -4.0f, 4.0f);
  worldChatSettings.z = std::clamp(relativeZ, 0.3f, 8.0f);
  SaveWorldChatRotationOffset(rotation, WorldChatHorizontalCameraRotation(cameraTransform));

  worldChatLastSavedPanelPosition = position;
  worldChatLastSavedPanelRotation = rotation;
  worldChatHasSavedPanelPose = true;
  worldChatNextPlacementSave = now + 0.25f;
}

static bool LoadWorldChatPlacement(UnityEngine::Vector3& position,
                                   UnityEngine::Quaternion& rotation) {
  std::ifstream input(WorldChatPlacementPath());
  if (!input) return false;
  float px = 0.0f, py = 0.0f, pz = 0.0f;
  float qx = 0.0f, qy = 0.0f, qz = 0.0f, qw = 1.0f;
  if (!(input >> px >> py >> pz >> qx >> qy >> qz >> qw)) return false;
  worldChatLocked = false;
  position = UnityEngine::Vector3(px, py, pz);
  rotation = UnityEngine::Quaternion(qx, qy, qz, qw);
  auto camera = UnityEngine::Camera::get_main();
  if (camera && camera->get_transform()) {
    auto cameraTransform = camera->get_transform();
    const auto cameraPosition = WorldChatAnchorPosition(cameraTransform);
    const auto deltaX = position.x - cameraPosition.x;
    const auto deltaY = position.y - cameraPosition.y;
    const auto deltaZ = position.z - cameraPosition.z;
    const auto right = WorldChatHorizontalRight(cameraTransform);
    const auto forward = WorldChatHorizontalForward(cameraTransform);
    worldChatSettings.x = std::clamp(deltaX * right.x + deltaZ * right.z, -2.5f, 2.5f);
    worldChatSettings.y = std::clamp(deltaY, -2.0f, 2.0f);
    worldChatSettings.z = std::clamp(deltaX * forward.x + deltaZ * forward.z, 0.8f, 4.5f);
    SaveWorldChatSettings();
  }
  return true;
}

static void SetWorldChatText(const std::string& value) {
  if (!worldChatText) return;
  auto textObject = worldChatText->get_gameObject();
  if (textObject) textObject->SetActive(true);
  worldChatText->set_enabled(true);
  if (worldChatPanel) worldChatPanel->get_gameObject()->SetActive(worldChatModuleEnabled);
  worldChatText->set_text(StringW(value));
}

static UnityEngine::Sprite* GetWorldChatWhiteSprite() {
  if (!worldChatWhiteSprite) {
    auto texture = UnityEngine::Texture2D::get_whiteTexture();
    if (texture) {
      worldChatWhiteSprite = UnityEngine::Sprite::Create(
          texture, UnityEngine::Rect(0.0f, 0.0f, 1.0f, 1.0f),
          UnityEngine::Vector2(0.5f, 0.5f));
    }
  }
  return worldChatWhiteSprite;
}

static void ApplyQuestDarkBackground(UnityEngine::GameObject* object,
                                       UnityEngine::Color color) {
  if (!object) return;
  // Some BSML/Unity prefabs ship with a bright white root Image even when
  // their child card/feed surface is custom-painted. Tint only the root image;
  // child controls, slider tracks, and accent images retain their own styling.
  auto* image = object->GetComponent<UnityEngine::UI::Image*>();
  if (image) {
    image->set_color(color);
    image->set_enabled(true);
  }
}

static UnityEngine::UI::Image* CreateWorldChatLockPart(
    UnityEngine::RectTransform* parent, const std::string& name,
    UnityEngine::Vector2 size, UnityEngine::Vector2 position) {
  (void)name;
  if (!parent) return nullptr;

  auto* sprite = BSML::Utilities::ImageResources::GetWhitePixel();
  if (!sprite) sprite = BSML::Utilities::ImageResources::GetBlankSprite();
  if (!sprite) sprite = GetWorldChatWhiteSprite();
  if (!sprite) return nullptr;

  // Floating chat surfaces must use Beat Saber's HMUI ImageView/material.
  // A raw Unity UI Image renders as solid white on the Quest world-space
  // canvas even when its Graphic.color is changed.
  auto* imageView = BSML::Lite::CreateImage(parent, sprite, position, size);
  if (!imageView) return nullptr;
  imageView->set_useScriptableObjectColors(false);
  imageView->set_gradient(false);
  imageView->set_color(UnityEngine::Color(0.91f, 0.95f, 1.0f, 1.0f));
  imageView->set_raycastTarget(false);
  return imageView;
}

static void ApplyWorldChatLockState() {
  if (!worldChatPanel) return;
  worldChatPanel->set_ShowHandle(true);
  worldChatPanel->set_HighlightHandle(true);

  auto* handle = worldChatPanel->handle;
  if (!handle) return;
  handle->SetActive(true);
  auto handleTransform = handle->get_transform();
  if (handleTransform) {
    handleTransform->set_localPosition(UnityEngine::Vector3(0.0f, -worldChatSettings.height * 0.5f + 2.2f, 0.0f));
    handleTransform->set_localRotation(UnityEngine::Quaternion::get_identity());
    handleTransform->set_localScale(UnityEngine::Vector3(1.0f, 1.0f, 1.0f));
  }

  // Keep BSML's stock white grab bar visible. The native handle owns the
  // controller pointer/drag behaviour, so preserve its renderer and hitbox.
  auto* nativeRenderer = handle->GetComponent<UnityEngine::MeshRenderer*>();
  if (nativeRenderer) {
    nativeRenderer->set_enabled(true);
    auto nativeMaterial = nativeRenderer->get_material();
    if (nativeMaterial) {
      nativeMaterial->set_color(UnityEngine::Color(1.0f, 1.0f, 1.0f, 1.0f));
    }
  }

  auto* hitBox = handle->GetComponent<UnityEngine::BoxCollider*>();
  if (!hitBox) hitBox = handle->AddComponent<UnityEngine::BoxCollider*>();
  if (hitBox) {
    hitBox->set_center(UnityEngine::Vector3(0.0f, 0.0f, 0.0f));
    hitBox->set_size(UnityEngine::Vector3(std::clamp(worldChatSettings.width * 0.34f, 24.0f, 42.0f), 4.5f, 4.5f));
  }
}

static void ApplyWorldChatSettingsToPanel() {
  if (!worldChatPanel) return;
  worldChatPanel->set_ScreenSize(UnityEngine::Vector2(
      worldChatSettings.width, worldChatSettings.height));
  if (worldChatText) {
    worldChatText->set_fontStyle(TMPro::FontStyles::Bold);
    worldChatText->set_fontSize(worldChatSettings.textSize);
  }
  if (worldChatSurfaceRect) {
    worldChatSurfaceRect->set_sizeDelta(UnityEngine::Vector2(
        worldChatSettings.width, worldChatSettings.height));
  }
  if (worldChatHeaderRect) {
    worldChatHeaderRect->set_sizeDelta(UnityEngine::Vector2(
        std::max(1.0f, worldChatSettings.width - 1.2f), 0.65f));
    worldChatHeaderRect->set_anchoredPosition(UnityEngine::Vector2(
        0.0f, worldChatSettings.height * 0.5f - 0.55f));
  }
  if (worldChatRailRect) {
    worldChatRailRect->set_sizeDelta(UnityEngine::Vector2(
        0.38f, std::max(1.0f, worldChatSettings.height - 1.8f)));
    worldChatRailRect->set_anchoredPosition(UnityEngine::Vector2(
        -worldChatSettings.width * 0.5f + 0.48f, -0.25f));
  }

  auto camera = UnityEngine::Camera::get_main();
  UnityEngine::Vector3 cameraPosition;
  UnityEngine::Vector3 right;
  UnityEngine::Vector3 up;
  UnityEngine::Vector3 forward;
  bool havePose = false;
  if (worldChatSettingsPoseCaptured) {
    cameraPosition = worldChatSettingsCameraPosition;
    right = worldChatSettingsCameraRight;
    up = worldChatSettingsCameraUp;
    forward = worldChatSettingsCameraForward;
    havePose = true;
  } else if (camera && camera->get_transform()) {
    auto cameraTransform = camera->get_transform();
    cameraPosition = WorldChatAnchorPosition(cameraTransform);
    up = UnityEngine::Vector3(0.0f, 1.0f, 0.0f);
    right = WorldChatHorizontalRight(cameraTransform);
    forward = WorldChatHorizontalForward(cameraTransform);
    havePose = true;
  }
  if (havePose) {
    UnityEngine::Vector3 position(
        cameraPosition.x + right.x * worldChatSettings.x + up.x * worldChatSettings.y + forward.x * worldChatSettings.z,
        cameraPosition.y + right.y * worldChatSettings.x + up.y * worldChatSettings.y + forward.y * worldChatSettings.z,
        cameraPosition.z + right.z * worldChatSettings.x + up.z * worldChatSettings.y + forward.z * worldChatSettings.z);
    worldChatPanel->set_ScreenPosition(position);
    // Keep the panel's existing orientation as settings change. Recomputing
    // LookRotation in each slider callback caused a visible front/back flip.
    auto currentRotation = worldChatPanel->get_ScreenRotation();
    const auto referenceRotation = worldChatSettingsPoseCaptured
        ? worldChatSettingsCameraRotation
        : (camera && camera->get_transform() ? WorldChatHorizontalCameraRotation(camera->get_transform())
                                            : UnityEngine::Quaternion::get_identity());
    if (worldChatRotationSettingChanged) {
      const auto configured = UnityEngine::Quaternion::Euler(worldChatSettings.rotationEuler);
      const auto baseRotation = UnityEngine::Quaternion::op_Multiply(referenceRotation, configured);
      currentRotation = worldChatSettings.hasRotationOffset
          ? UnityEngine::Quaternion::op_Multiply(baseRotation, worldChatSettings.rotationOffset)
          : baseRotation;
      worldChatPanel->set_ScreenRotation(currentRotation);
      worldChatRotationSettingChanged = false;
    }
    SaveWorldChatRotationOffset(currentRotation, referenceRotation);
  }

  if (worldChatText) {
    auto* rect = worldChatText->GetComponent<UnityEngine::RectTransform*>();
    if (rect) {
      rect->set_anchoredPosition(UnityEngine::Vector2(worldChatSettings.padding, -worldChatSettings.padding));
      rect->set_sizeDelta(UnityEngine::Vector2(
          std::max(24.0f, worldChatSettings.width - worldChatSettings.padding * 2.0f),
          std::max(18.0f, worldChatSettings.height - 12.0f - worldChatSettings.padding * 2.0f)));
    }
  }
  // Keep the base TMP font size so FloatingScreen scales chat text together with panel geometry.
  if (worldChatHandleLabel) {
    auto* rect = worldChatHandleLabel->GetComponent<UnityEngine::RectTransform*>();
    if (rect) {
      rect->set_anchoredPosition(UnityEngine::Vector2(
          0.0f, -worldChatSettings.height * 0.5f + 2.2f));
      rect->set_sizeDelta(UnityEngine::Vector2(
          std::min(42.0f, worldChatSettings.width * 0.45f), 3.5f));
    }
  }
  const float markX = -worldChatSettings.width * 0.5f + 8.0f;
  const float markY = worldChatSettings.height * 0.5f - 6.0f;
  const UnityEngine::Vector2 markPositions[6] = {
      UnityEngine::Vector2(markX, markY + 2.2f),
      UnityEngine::Vector2(markX, markY - 2.2f),
      UnityEngine::Vector2(markX - 3.0f, markY),
      UnityEngine::Vector2(markX + 3.0f, markY),
      UnityEngine::Vector2(markX - 4.2f, markY),
      UnityEngine::Vector2(markX + 4.2f, markY)
  };
  for (int i = 0; i < 6; ++i) {
    if (worldChatPlatformMarkRects[i])
      worldChatPlatformMarkRects[i]->set_anchoredPosition(markPositions[i]);
  }

  ApplyWorldChatLockState();
  ResetWorldChatPanelPoseBaseline();
}

static void SetWorldChatPanelSetting(int field, float value) {
  LoadWorldChatSettings();
  switch (field) {
    case 0: worldChatSettings.x = std::clamp(value, -5.0f, 5.0f); break;
    case 1: worldChatSettings.y = std::clamp(value, -4.0f, 4.0f); break;
    case 2: worldChatSettings.z = std::clamp(value, 0.3f, 8.0f); break;
    case 3: worldChatSettings.width = std::clamp(value, 60.0f, 240.0f); break;
    case 4: worldChatSettings.height = std::clamp(value, 40.0f, 180.0f); break;
    case 5: worldChatSettings.textSize = std::clamp(value, 1.4f, 6.0f); break;
    case 6: worldChatSettings.padding = std::clamp(value, 0.0f, 10.0f); break;
    case 7: worldChatSettings.rotationEuler.x = std::clamp(value, -180.0f, 180.0f); worldChatRotationSettingChanged = true; break;
    case 8: worldChatSettings.rotationEuler.y = std::clamp(value, 0.0f, 360.0f); worldChatRotationSettingChanged = true; break;
    case 9: worldChatSettings.rotationEuler.z = std::clamp(value, -180.0f, 180.0f); worldChatRotationSettingChanged = true; break;
    default: return;
  }
  SaveWorldChatSettings();
  if (worldChatPanel) {
    ApplyWorldChatSettingsToPanel();
  } else {
    // Allow the saved X/Y/Z offsets to position the panel on its next creation.
    std::remove(WorldChatPlacementPath().c_str());
  }
}

static void ShowChatPanelSettingsModal() {
  if (!mainMenuRoot) return;
  if (worldChatSettingsModal) {
    auto camera = UnityEngine::Camera::get_main();
    if (camera && camera->get_transform()) {
      auto transform = camera->get_transform();
      worldChatSettingsCameraPosition = WorldChatAnchorPosition(transform);
      worldChatSettingsCameraRight = WorldChatHorizontalRight(transform);
      worldChatSettingsCameraUp = UnityEngine::Vector3(0.0f, 1.0f, 0.0f);
      worldChatSettingsCameraForward = WorldChatHorizontalForward(transform);
      worldChatSettingsCameraRotation = WorldChatHorizontalCameraRotation(transform);
      worldChatSettingsPoseCaptured = true;
    }
    ApplyQuestDarkBackground(worldChatSettingsModal->get_gameObject(),
        UnityEngine::Color(0.018f, 0.028f, 0.060f, 0.98f));
    worldChatSettingsModal->Show();
    return;
  }
  LoadWorldChatSettings();
  auto camera = UnityEngine::Camera::get_main();
  if (camera && camera->get_transform()) {
    auto transform = camera->get_transform();
    worldChatSettingsCameraPosition = WorldChatAnchorPosition(transform);
    worldChatSettingsCameraRight = WorldChatHorizontalRight(transform);
    worldChatSettingsCameraUp = UnityEngine::Vector3(0.0f, 1.0f, 0.0f);
    worldChatSettingsCameraForward = WorldChatHorizontalForward(transform);
    worldChatSettingsCameraRotation = WorldChatHorizontalCameraRotation(transform);
    worldChatSettingsPoseCaptured = true;
  }
  worldChatSettingsModal = BSML::Lite::CreateModal(
      mainMenuRoot, UnityEngine::Vector2(0.0f, 0.0f), UnityEngine::Vector2(58.0f, 48.0f),
      []() { worldChatSettingsPoseCaptured = false; }, true);
  if (!worldChatSettingsModal) return;
  ApplyQuestDarkBackground(worldChatSettingsModal->get_gameObject(),
      UnityEngine::Color(0.018f, 0.028f, 0.060f, 0.98f));
  auto* container = BSML::Lite::CreateScrollableModalContainer(worldChatSettingsModal);
  if (!container) {
    worldChatSettingsModal->Hide();
    worldChatSettingsModal = nullptr;
    worldChatSettingsPoseCaptured = false;
    return;
  }
  ApplyQuestDarkBackground(container,
      UnityEngine::Color(0.025f, 0.038f, 0.075f, 0.98f));
  auto* displayLabTitle = BSML::Lite::CreateText(container, "RIFTPULSE  /  DISPLAY LAB", 3.1f, {0.0f, 19.5f}, {52.0f, 3.8f});
  auto* displayLabSubtitle = BSML::Lite::CreateText(container, "POSITION  •  DISTANCE  •  SURFACE SIZE", 2.25f, {0.0f, 16.0f}, {52.0f, 2.8f});
  BSML::Lite::CreateSliderSetting(container, "LEFT / RIGHT  •  X", 0.05f,
      worldChatSettings.x, -5.0f, 5.0f,
      [](float value) { SetWorldChatPanelSetting(0, value); });
  BSML::Lite::CreateSliderSetting(container, "UP / DOWN  •  Y", 0.05f,
      worldChatSettings.y, -4.0f, 4.0f,
      [](float value) { SetWorldChatPanelSetting(1, value); });
  BSML::Lite::CreateSliderSetting(container, "DISTANCE  •  Z", 0.05f,
      worldChatSettings.z, 0.3f, 8.0f,
      [](float value) { SetWorldChatPanelSetting(2, value); });
  BSML::Lite::CreateSliderSetting(container, "SURFACE WIDTH", 2.0f,
      worldChatSettings.width, 60.0f, 240.0f,
      [](float value) { SetWorldChatPanelSetting(3, value); });
  BSML::Lite::CreateSliderSetting(container, "SURFACE HEIGHT", 2.0f,
      worldChatSettings.height, 40.0f, 180.0f,
      [](float value) { SetWorldChatPanelSetting(4, value); });
  BSML::Lite::CreateSliderSetting(container, "TEXT SIZE", 0.1f,
      worldChatSettings.textSize, 1.4f, 6.0f,
      [](float value) { SetWorldChatPanelSetting(5, value); });
  BSML::Lite::CreateSliderSetting(container, "INNER PADDING", 0.25f,
      worldChatSettings.padding, 0.0f, 10.0f,
      [](float value) { SetWorldChatPanelSetting(6, value); });
  BSML::Lite::CreateSliderSetting(container, "ROTATION  •  PITCH", 1.0f,
      worldChatSettings.rotationEuler.x, -180.0f, 180.0f,
      [](float value) { SetWorldChatPanelSetting(7, value); });
  BSML::Lite::CreateSliderSetting(container, "ROTATION  •  YAW", 1.0f,
      worldChatSettings.rotationEuler.y, 0.0f, 360.0f,
      [](float value) { SetWorldChatPanelSetting(8, value); });
  BSML::Lite::CreateSliderSetting(container, "ROTATION  •  ROLL", 1.0f,
      worldChatSettings.rotationEuler.z, -180.0f, 180.0f,
      [](float value) { SetWorldChatPanelSetting(9, value); });
  BSML::Lite::CreateUIButton(container, "NAME COLORS  /  PLATFORM ↔ CHATTER", "PracticeButton",
      UnityEngine::Vector2(0.0f, -19.0f), UnityEngine::Vector2(48.0f, 3.4f),
      []() {
        worldChatSettings.nameColorMode = worldChatSettings.nameColorMode == 0 ? 1 : 0;
        SaveWorldChatSettings();
        worldChatNextPoll = 0.0f;
      });
  worldChatSettingsModal->Show();
}

static TMPro::TMP_FontAsset* ResolveWorldChatFont() {
  auto fonts = UnityEngine::Resources::FindObjectsOfTypeAll<TMPro::TMP_FontAsset*>();
  for (auto* font : fonts) {
    if (!font) continue;
    const auto name = static_cast<std::string>(font->get_name());
    if (name.find("Roboto") != std::string::npos ||
        name.find("Noto Sans") != std::string::npos ||
        name.find("Liberation") != std::string::npos ||
        name.find("Arial") != std::string::npos) {
      return font;
    }
  }
  if (heading && heading->get_font()) return heading->get_font();
  return TMPro::TMP_Settings::get_defaultFontAsset();
}

static TMPro::TextMeshProUGUI* CreateWorldChatText(
    const std::string& objectName, float x, float y, float width, float height,
    float fontSize, TMPro::TextAlignmentOptions alignment) {
  if (!worldChatPanel) return nullptr;
  ArrayW<System::Type*> componentTypes{
      static_cast<System::Type*>(csTypeOf(UnityEngine::RectTransform*)),
      static_cast<System::Type*>(csTypeOf(TMPro::TextMeshProUGUI*))
  };
  auto* textObject = UnityEngine::GameObject::New_ctor(StringW(objectName), componentTypes);
  if (!textObject) return nullptr;
  auto* rect = textObject->GetComponent<UnityEngine::RectTransform*>();
  auto* text = textObject->GetComponent<TMPro::TextMeshProUGUI*>();
  if (!rect || !text) {
    UnityEngine::Object::Destroy(textObject);
    return nullptr;
  }
  textObject->SetActive(true);
  text->set_enabled(true);
  rect->SetParent(worldChatPanel->get_rectTransform(), false);
  rect->set_anchorMin(UnityEngine::Vector2(0.5f, 0.5f));
  rect->set_anchorMax(UnityEngine::Vector2(0.5f, 0.5f));
  rect->set_pivot(UnityEngine::Vector2(0.5f, 0.5f));
  rect->set_anchoredPosition(UnityEngine::Vector2(x, y));
  rect->set_sizeDelta(UnityEngine::Vector2(width, height));
  // Prefer TMP's neutral default typeface over the curved headline face.
  // This keeps the floating feed readable at headset distance.
  auto* fontAsset = ResolveWorldChatFont();
  if (fontAsset) text->set_font(fontAsset);
  text->set_fontStyle(TMPro::FontStyles::Bold);
  text->set_fontSize(fontSize);
  text->set_enableWordWrapping(true);
  // Keep the world-space TMP canvas in its native overflow mode. The feed
  // renderer explicitly trims old entries to the visible capacity.
  text->set_alignment(alignment);
  text->set_richText(true);
  text->set_raycastTarget(false);
  text->set_color(UnityEngine::Color(0.91f, 0.93f, 1.0f, 1.0f));
  return text;
}

static void DestroyWorldChatPanel(bool savePlacement) {
  if (savePlacement) SaveWorldChatPlacement();
  if (worldChatPanel) {
    auto gameObject = worldChatPanel->get_gameObject();
    if (gameObject) UnityEngine::Object::Destroy(gameObject);
  }
  worldChatPanel = nullptr;
  worldChatText = nullptr;
  worldChatHandleLabel = nullptr;
  worldChatSurfaceRect = nullptr;
  worldChatHeaderRect = nullptr;
  worldChatRailRect = nullptr;
  for (auto& rect : worldChatPlatformMarkRects) rect = nullptr;
  worldChatLockButton = nullptr;
  worldChatLockBody = nullptr;
  worldChatLockShackleRightRect = nullptr;
  worldChatLockShackleTopRect = nullptr;
  worldChatPairingPromptVisible = false;
  worldChatHasSavedPanelPose = false;
}

static void CreateQuestPlatformMark(UnityEngine::RectTransform* parent) {
  // Font-independent headset silhouette anchored to the panel's left edge.
  const float markX = -worldChatSettings.width * 0.5f + 8.0f;
  const float markY = worldChatSettings.height * 0.5f - 6.0f;
  UnityEngine::UI::Image* parts[6] = {
      CreateWorldChatLockPart(parent, "RiftPulse Quest Headset Top",
          UnityEngine::Vector2(7.2f, 1.0f), UnityEngine::Vector2(markX, markY + 2.2f)),
      CreateWorldChatLockPart(parent, "RiftPulse Quest Headset Bottom",
          UnityEngine::Vector2(5.8f, 1.0f), UnityEngine::Vector2(markX, markY - 2.2f)),
      CreateWorldChatLockPart(parent, "RiftPulse Quest Headset Left",
          UnityEngine::Vector2(1.2f, 4.2f), UnityEngine::Vector2(markX - 3.0f, markY)),
      CreateWorldChatLockPart(parent, "RiftPulse Quest Headset Right",
          UnityEngine::Vector2(1.2f, 4.2f), UnityEngine::Vector2(markX + 3.0f, markY)),
      CreateWorldChatLockPart(parent, "RiftPulse Quest Headset Strap Left",
          UnityEngine::Vector2(1.0f, 2.0f), UnityEngine::Vector2(markX - 4.2f, markY)),
      CreateWorldChatLockPart(parent, "RiftPulse Quest Headset Strap Right",
          UnityEngine::Vector2(1.0f, 2.0f), UnityEngine::Vector2(markX + 4.2f, markY))
  };
  for (int i = 0; i < 6; ++i)
    worldChatPlatformMarkRects[i] = parts[i]
        ? parts[i]->GetComponent<UnityEngine::RectTransform*>() : nullptr;
}

static bool CreateWorldChatPanel() {
  LoadWorldChatSettings();
  auto camera = UnityEngine::Camera::get_main();
  if (!camera || !camera->get_transform()) return false;
  auto cameraTransform = camera->get_transform();
  const auto cameraPosition = WorldChatAnchorPosition(cameraTransform);
  const auto forward = WorldChatHorizontalForward(cameraTransform);
  const auto right = WorldChatHorizontalRight(cameraTransform);
  const UnityEngine::Vector3 up(0.0f, 1.0f, 0.0f);
  UnityEngine::Vector3 panelPosition(
      cameraPosition.x + right.x * worldChatSettings.x + up.x * worldChatSettings.y + forward.x * worldChatSettings.z,
      cameraPosition.y + right.y * worldChatSettings.x + up.y * worldChatSettings.y + forward.y * worldChatSettings.z,
      cameraPosition.z + right.z * worldChatSettings.x + up.z * worldChatSettings.y + forward.z * worldChatSettings.z);
  auto panelRotation = GetInitialWorldChatPanelRotation(cameraTransform, panelPosition);
  // Ignore stale absolute world coordinates; headset-relative settings persist across sessions.

  // BSML FloatingScreen supplies a real VR grab handle. This is a world-space
  // object in the play scene, not a camera-parented HUD or screen overlay.
  worldChatPanel = BSML::FloatingScreen::CreateFloatingScreen(
      UnityEngine::Vector2(worldChatSettings.width, worldChatSettings.height),
      true, panelPosition, panelRotation, 0.0f, false);
  if (!worldChatPanel) return false;
  worldChatPanel->set_ShowHandle(true);
  worldChatPanel->set_HighlightHandle(true);
  if (worldChatPanel->get_transform()->get_parent())
    worldChatPanel->get_transform()->SetParent(nullptr, true);
  UnityEngine::Object::DontDestroyOnLoad(worldChatPanel->get_gameObject());
  ApplyQuestDarkBackground(worldChatPanel->get_gameObject(),
      UnityEngine::Color(0.018f, 0.028f, 0.060f, 0.75f));

  auto root = worldChatPanel->get_rectTransform();
  if (!root) {
    DestroyWorldChatPanel(true);
    return false;
  }
  // Build a RiftPulse-styled surface instead of BSML's default opaque white
  // FloatingScreen background. Create it before text so it stays behind feed labels.
  auto* chatSurface = CreateWorldChatLockPart(root, "RiftPulse Quest Chat Glass",
      UnityEngine::Vector2(worldChatSettings.width, worldChatSettings.height),
      UnityEngine::Vector2(0.0f, 0.0f));
  if (chatSurface) {
    chatSurface->set_color(UnityEngine::Color(0.018f, 0.028f, 0.060f, 0.75f));
    worldChatSurfaceRect = chatSurface->GetComponent<UnityEngine::RectTransform*>();
  }
  auto* chatHeader = CreateWorldChatLockPart(root, "RiftPulse Quest Chat Violet Header",
      UnityEngine::Vector2(std::max(1.0f, worldChatSettings.width - 1.2f), 0.65f),
      UnityEngine::Vector2(0.0f, worldChatSettings.height * 0.5f - 0.55f));
  if (chatHeader) {
    chatHeader->set_color(UnityEngine::Color(0.48f, 0.27f, 0.92f, 0.98f));
    worldChatHeaderRect = chatHeader->GetComponent<UnityEngine::RectTransform*>();
  }
  auto* chatRail = CreateWorldChatLockPart(root, "RiftPulse Quest Chat Cyan Rail",
      UnityEngine::Vector2(0.38f, std::max(1.0f, worldChatSettings.height - 1.8f)),
      UnityEngine::Vector2(-worldChatSettings.width * 0.5f + 0.48f, -0.25f));
  if (chatRail) {
    chatRail->set_color(UnityEngine::Color(0.08f, 0.78f, 0.92f, 0.95f));
    worldChatRailRect = chatRail->GetComponent<UnityEngine::RectTransform*>();
  }
  // Create the labels as TextMeshProUGUI children on the world-space canvas.
  // The older BSML::Lite::CreateText path produced menu-curved labels that
  // were not reliably rendered by the floating screen's world-space canvas.
  // The chat feed gets the full panel body now; no oversized title competes
  // with incoming messages. Keep a separate compact controller grab hint.
  worldChatText = CreateWorldChatText(
      "RiftPulse Quest Chat Feed", worldChatSettings.padding, -worldChatSettings.padding,
      std::max(24.0f, worldChatSettings.width - worldChatSettings.padding * 2.0f),
      std::max(18.0f, worldChatSettings.height - 12.0f - worldChatSettings.padding * 2.0f),
      worldChatSettings.textSize, TMPro::TextAlignmentOptions::BottomLeft);
  worldChatHandleLabel = CreateWorldChatText(
      "RiftPulse Quest Drag Hint", 0.0f, -worldChatSettings.height * 0.5f + 2.2f,
      std::min(42.0f, worldChatSettings.width * 0.45f), 3.5f, 1.65f,
      TMPro::TextAlignmentOptions::Center);
  if (!worldChatText || !worldChatHandleLabel) {
    DestroyWorldChatPanel(true);
    return false;
  }
  worldChatText->set_fontStyle(TMPro::FontStyles::Normal);
  worldChatText->set_fontSize(worldChatSettings.textSize);
  worldChatText->set_text(StringW("RIFTPULSE  /  LIVE CHAT\nCOMBINED VIEWERS  -\n\nWaiting for your stream messages..."));
  // Keep the base font size; the floating panel scales chat text along with its dimensions.
  worldChatHandleLabel->set_text(StringW("DRAG TO MOVE"));
  worldChatHandleLabel->set_enableWordWrapping(false);
  worldChatHandleLabel->set_color(UnityEngine::Color(0.34f, 0.88f, 1.0f, 1.0f));
  CreateQuestPlatformMark(root);
  ApplyWorldChatLockState();
  ResetWorldChatPanelPoseBaseline();
  return true;
}

static size_t FindMatchingJsonArrayEnd(const std::string& json, size_t start) {
  if (start >= json.size() || json[start] != '[') return std::string::npos;
  size_t depth = 0;
  bool inString = false;
  bool escaped = false;
  for (size_t i = start; i < json.size(); ++i) {
    const char ch = json[i];
    if (inString) {
      if (escaped) escaped = false;
      else if (ch == '\\') escaped = true;
      else if (ch == '"') inString = false;
      continue;
    }
    if (ch == '"') inString = true;
    else if (ch == '[') ++depth;
    else if (ch == ']' && --depth == 0) return i;
  }
  return std::string::npos;
}
static size_t FindMatchingJsonObjectEnd(const std::string& json, size_t start) {
  if (start >= json.size() || json[start] != '{') return std::string::npos;
  size_t depth = 0;
  bool inString = false;
  bool escaped = false;
  for (size_t i = start; i < json.size(); ++i) {
    const char ch = json[i];
    if (inString) {
      if (escaped) escaped = false;
      else if (ch == '\\') escaped = true;
      else if (ch == '"') inString = false;
      continue;
    }
    if (ch == '"') inString = true;
    else if (ch == '{') ++depth;
    else if (ch == '}' && --depth == 0) return i;
  }
  return std::string::npos;
}
static std::string WorldChatProviderBadge(const std::string& provider) {
  const auto color = provider == "twitch" ? "#9146FF" : provider == "youtube" ? "#FF3333" : provider == "tiktok" ? "#FFFFFF" : "#64748B";
  // Platform glyphs are encoded as UTF-8 escapes for source portability.
  const auto mark = provider == "twitch" ? "T" : provider == "youtube" ? "\xE2\x96\xB6" : provider == "tiktok" ? "\xE2\x99\xAA" : "?";
  return "<size=105%><color=" + std::string(color) + "><b>" + mark + "</b></color></size>";
}

static std::string WorldChatChatterColor(const std::string& sender) {
  uint32_t hash = 2166136261u;
  for (const unsigned char character : sender) {
    hash ^= static_cast<uint32_t>(std::tolower(character));
    hash *= 16777619u;
  }
  static const char* palette[] = {
      "#66D9EF", "#F6C85F", "#9C8CFF", "#5DD39E",
      "#F28EAD", "#76B7B2", "#D7A6F5", "#FFA66B"};
  return palette[hash % (sizeof(palette) / sizeof(palette[0]))];
}

static std::string WorldChatTimestamp(const std::string& receivedAt) {
  int year = 0, month = 0, day = 0, hour = 0, minute = 0, second = 0;
  if (std::sscanf(receivedAt.c_str(), "%4d-%2d-%2dT%2d:%2d:%2d", &year, &month, &day, &hour, &minute, &second) < 5)
    return "--:--";
  std::tm utc{};
  utc.tm_year = year - 1900; utc.tm_mon = month - 1; utc.tm_mday = day;
  utc.tm_hour = hour; utc.tm_min = minute; utc.tm_sec = second;
  const std::time_t instant = timegm(&utc);
  std::tm local{};
  if (!localtime_r(&instant, &local)) return "--:--";
  char formatted[24]{};
  if (std::strftime(formatted, sizeof(formatted), "%I:%M %p", &local) == 0) return "--:--";
  return std::string(formatted);
}

static std::string FormatWorldChatEntry(const std::string& provider, const std::string& eventKind, const std::string& sender, const std::string& message, const std::string& receivedAt) {
  const auto safeSender = EscapeChatRichText(sender, 28);
  const auto safeMessage = EscapeChatRichText(message, 180);
  const auto prefix = WorldChatTimestamp(receivedAt) + " " + WorldChatProviderBadge(provider) + " ";
  const auto nameColor = worldChatSettings.nameColorMode == 1
      ? WorldChatChatterColor(sender)
      : provider == "twitch" ? "#D7C4FF" : provider == "youtube" ? "#FF8585" : provider == "tiktok" ? "#FFFFFF" : "#E1E8F3";
  if (eventKind.empty())
    return prefix + "<color=" + nameColor + "><b>" + safeSender + ":</b></color> <b>" + safeMessage + "</b>\n";
  const auto label = eventKind == "follow" ? "Follow"
      : eventKind == "subscription" ? "Membership"
      : eventKind == "gift" ? "Gift"
      : eventKind == "bits" ? "Bits"
      : eventKind == "super_chat" ? "Super Chat"
      : eventKind == "donation" ? "Donation"
      : eventKind == "like" ? "Like"
      : eventKind == "share" ? "Share"
      : eventKind == "raid" ? "Raid"
      : eventKind == "member_join" ? "Member joined" : "Stream event";
  const auto accent = provider == "twitch" ? "#B99AFB" : provider == "youtube" ? "#FF7777" : provider == "tiktok" ? "#E6EAF0" : "#AAB7C8";
  return WorldChatTimestamp(receivedAt) + " <mark=" + std::string(accent) + "><color=#FFFFFF><b> " + label + " </b></color></mark> "
      + WorldChatProviderBadge(provider) + " <color=" + nameColor + "><b>" + safeSender + ":</b></color> <color=#F4F6FA><b>" + safeMessage + "</b></color>\n";
}
static void RenderWorldChatFeed(const std::string& response) {
  const std::regex enabledRegex("\"chatEnabled\"\\s*:\\s*true");
  const bool enabled = std::regex_search(response, enabledRegex);
  worldChatModuleEnabled = enabled;
  if (worldChatPanel) worldChatPanel->get_gameObject()->SetActive(enabled);
  if (!enabled) return;

  std::string totalViewers = "-";
  std::smatch viewerMatch;
  const std::regex viewerRegex("\"total\"\\s*:\\s*(null|[0-9]+)");
  if (std::regex_search(response, viewerMatch, viewerRegex) && viewerMatch.size() > 1
      && viewerMatch[1].str() != "null") {
    totalViewers = viewerMatch[1].str();
  }

  std::string output = "RIFTPULSE  /  LIVE CHAT\n";
  output += "COMBINED VIEWERS  " + totalViewers + "\n";
  output += "----------------------------\n";

  const auto messagesStart = response.find("\"messages\"");
  const auto arrayStart = messagesStart == std::string::npos ? std::string::npos : response.find('[', messagesStart);
  const auto arrayEnd = FindMatchingJsonArrayEnd(response, arrayStart);
  if (arrayStart != std::string::npos && arrayEnd != std::string::npos) {
    size_t cursor = arrayStart + 1;
    std::vector<std::pair<std::string, std::string>> chatEntries;
    while (cursor < arrayEnd) {
      while (cursor < arrayEnd && (std::isspace(static_cast<unsigned char>(response[cursor])) || response[cursor] == ',')) ++cursor;
      const auto objectStart = response.find('{', cursor);
      if (objectStart == std::string::npos || objectStart >= arrayEnd) break;
      const auto objectEnd = FindMatchingJsonObjectEnd(response, objectStart);
      if (objectEnd == std::string::npos || objectEnd > arrayEnd) break;
      const auto object = response.substr(objectStart, objectEnd - objectStart + 1);
      cursor = objectEnd + 1;
      const auto provider = ReadJsonStringField(object, "provider");
      const auto eventKind = ReadJsonStringField(object, "eventKind");
      auto sender = ReadJsonStringField(object, "displayName");
      if (sender.empty()) sender = ReadJsonStringField(object, "senderName");
      const auto message = ReadJsonStringField(object, "text");
      auto receivedAt = ReadJsonStringField(object, "receivedAt");
      if (receivedAt.empty()) receivedAt = ReadJsonStringField(object, "sentAt");
      // Do not filter on Quest's local session clock: clock skew against API timestamps
      // can make all incoming messages disappear even while the provider is live.
      if (sender.empty() || message.empty()) continue;
      chatEntries.push_back({receivedAt, FormatWorldChatEntry(provider, eventKind, sender, message, receivedAt)});
    }
    std::stable_sort(chatEntries.begin(), chatEntries.end(),
        [](const auto& left, const auto& right) { return left.first < right.first; });
    const auto innerWidth = std::max(24.0f, worldChatSettings.width - worldChatSettings.padding * 2.0f);
    const auto charsPerMessageLine = std::max(22.0f,
        innerWidth * 0.70f / std::max(1.0f, worldChatSettings.textSize / 2.55f));
    const auto messageLines = 1.0f + std::ceil(180.0f / charsPerMessageLine);
    const auto innerHeight = std::max(1.0f,
        worldChatSettings.height - 12.0f - worldChatSettings.padding * 2.0f);
    const auto availableLines = std::max(1.0f,
        innerHeight / std::max(1.25f, worldChatSettings.textSize * 1.1f));
    const auto visibleMessageCapacity = static_cast<size_t>(
        std::clamp(std::floor(availableLines / messageLines), 1.0f, 24.0f));
    if (chatEntries.size() > visibleMessageCapacity) {
      chatEntries.erase(chatEntries.begin(), chatEntries.end() - visibleMessageCapacity);
    }
    // Bottom-anchored feed: keep chronological order so newest entries sit at the bottom.
    // Capacity trimming above removes the oldest messages from the top.
    for (const auto& entry : chatEntries) output += entry.second;
    if (chatEntries.empty()) output += "No messages yet. Your chat will appear here.\n";
  }
  SetWorldChatText(output);
}

#include "audio-runtime.inc"

static void PollWorldChatPanel() {
  if (!isPaired || worldChatRequestInFlight || !EnsureHttpClient()) return;
  worldChatRequestInFlight = true;
  worldChatRequestStartedAt = UnityEngine::Time::get_realtimeSinceStartup();
  // Use the API-issued session cutoff; never derive this from the headset clock.
  std::string feedUrl = std::string(API_BASE) + "/device/chat/panel";
  if (!worldChatSessionStartedAt.empty()) feedUrl += "?sessionStartedAt=" + worldChatSessionStartedAt;
  auto* request = CreateGetRequest(feedUrl, deviceCredential);
  if (!request || !SendAsync(request, [](int64_t status, const std::string& body) {
        worldChatRequestInFlight = false;
        worldChatRequestStartedAt = 0.0f;
        if (status >= 200 && status < 300) {
          const auto serverSessionStart = ReadJsonStringField(body, "sessionStartedAt");
          if (!serverSessionStart.empty()) worldChatSessionStartedAt = serverSessionStart;
          RenderWorldChatFeed(body);
          ProcessWorldChatAudioFeed(body);
        } else if (status == 401) {
          isPaired = false;
          worldChatPairingPromptVisible = false;
          if (worldChatPanel) worldChatPanel->get_gameObject()->SetActive(worldChatModuleEnabled);
          SetWorldChatText("DEVICE LINK REQUIRED\n\nThis Quest installation needs to be paired again before it can load chat. Open RiftPulse, choose GENERATE PAIRING CODE, and enter the code on app.riftpulse.me.");
        } else if (worldChatText) {
          const bool transportInterrupted = status < 0 ||
              requestDiagnostic.find("HTTPS transport failed") != std::string::npos ||
              requestDiagnostic.find("canceled or faulted") != std::string::npos;
          if (transportInterrupted) {
            // A canceled/faulted HTTPS task is transient. Keep the last good
            // chat feed visible and retry automatically; a manual reconnect
            // should not be needed to recover a single dropped request.
            worldChatNextPoll = UnityEngine::Time::get_realtimeSinceStartup() + 2.0f;
            return;
          }
          const auto detail = requestDiagnostic.empty()
              ? ("HTTP " + std::to_string(status))
              : requestDiagnostic;
          SetWorldChatText("RIFTPULSE  /  CHAT\n\nConnection paused (" + detail + "). Retrying...");
        }
      })) {
    worldChatRequestInFlight = false;
    worldChatRequestStartedAt = 0.0f;
    if (worldChatText && requestDiagnostic.find("Another HTTPS request is still being processed") == std::string::npos) {
      const auto detail = requestDiagnostic.empty() ? "Could not start the HTTPS request." : requestDiagnostic;
      SetWorldChatText("RIFTPULSE  /  CHAT\n\n" + detail + "\nRetrying...");
    }
  }
}

#include "bsr_panel.inc"

void RiftPulse::ChatPanelDriver::Update() {
  UpdateWorldAudioRuntime();
  InitializeWorldChatPlacementProfile();
  const bool gameplayProfile = IsRiftPulseGameplayScene();
  if (gameplayProfile != worldChatActiveGameplayProfile) {
    // Save the active menu/game pose to its own profile before changing paths.
    SaveWorldChatPlacement();
    SaveWorldChatSettings();
    worldChatActiveGameplayProfile = gameplayProfile;
    worldChatSettings = WorldChatPanelSettings{};
    worldChatSettingsLoaded = false;
    worldChatSettingsPoseCaptured = false;
    worldChatRotationSettingChanged = false;
    LoadWorldChatSettings();
    DestroyWorldChatPanel(false);
    worldChatNextPoll = 0.0f;
  }

  // Pump completed HTTPS callbacks directly from Unity's main thread. This is
  // the reliable fallback when SynchronizationContext.Post is not serviced.
  DispatchPendingHttpResponse(nullptr);
  // Keep the floating chat module visible while the RiftPulse dashboard is open.
  // Its world-space surface is translucent and can still be grabbed/repositioned.
  if (worldChatNeedsReposition) {
    DestroyWorldChatPanel(false);
    std::remove(WorldChatPlacementPath().c_str());
    worldChatNeedsReposition = false;
  }
  if (!worldChatPanel && !CreateWorldChatPanel()) return;
  // The dashboard may have hidden this persistent screen. Restore it when the
  // user leaves the RiftPulse ViewController, before resuming chat updates.
  if (worldChatPanel && worldChatPanel->get_gameObject())
    worldChatPanel->get_gameObject()->SetActive(worldChatModuleEnabled);

  const float now = UnityEngine::Time::get_realtimeSinceStartup();
  // Persist the user's headset-relative position regularly, even while the
  // device is not paired or the feed is temporarily unavailable.
  // Poll every frame for controller movement; persistence itself is throttled
  // and only runs after the world-space panel pose actually changes.
  SaveWorldChatPlacement();

  if (!isPaired) {
    if (worldChatPanel) worldChatPanel->get_gameObject()->SetActive(worldChatModuleEnabled);
    if (worldChatModuleEnabled && !worldChatPairingPromptVisible) {
      SetWorldChatText("DEVICE LINK REQUIRED\n\nThis Quest installation needs to be paired again before it can load chat. Open RiftPulse, choose GENERATE PAIRING CODE, and enter the code on app.riftpulse.me. Grab the white bar to move this panel.");
      worldChatPairingPromptVisible = true;
    }
    return;
  }
  worldChatPairingPromptVisible = false;
  if (worldChatRequestInFlight && worldChatRequestStartedAt > 0.0f &&
      now - worldChatRequestStartedAt > 70.0f) {
    RecoverStaleHttpRequest();
    worldChatRequestInFlight = false;
    worldChatRequestStartedAt = 0.0f;
    SetWorldChatText("Chat request timed out. Reconnecting...");
    worldChatNextPoll = now;
  }
  if (now >= worldChatNextPoll) {
    worldChatNextPoll = now + 3.0f;
    PollWorldChatPanel();
  }
}

void RiftPulse::RequestChatPanelReposition() {
  // Recenter the currently active menu/game profile at the tracking origin,
  // at comfortable height, with the visible panel face turned toward the player.
  LoadWorldChatSettings();
  worldChatSettings.x = 0.0f;
  worldChatSettings.y = 1.1f;
  worldChatSettings.z = 2.25f;
  worldChatSettings.rotationEuler = UnityEngine::Vector3(0.0f, 180.0f, 0.0f);
  worldChatSettings.rotationOffset = UnityEngine::Quaternion::get_identity();
  worldChatSettings.hasRotationOffset = false;
  worldChatSettingsPoseCaptured = false;
  worldChatHasSavedPanelPose = false;
  worldChatNextPlacementSave = 0.0f;
  SaveWorldChatSettings();
  worldChatNeedsReposition = true;
}

static UnityEngine::GameObject* worldChatDriverObject = nullptr;

static bool EnsureWorldChatDriver() {
  if (worldChatDriverObject) return true;
  auto* driverObject = UnityEngine::GameObject::New_ctor(StringW("RiftPulse World Chat Driver"));
  if (!driverObject) return false;
  auto* driver = driverObject->AddComponent<RiftPulse::ChatPanelDriver*>();
  if (!driver) {
    UnityEngine::Object::Destroy(driverObject);
    return false;
  }
  UnityEngine::Object::DontDestroyOnLoad(driverObject);
  worldChatDriverObject = driverObject;
  return true;
}

static void ShowWorldChatPanel() {
  try {
    // Defer optional custom-type registration and Unity object creation until
    // the user requests the panel; panel startup must not block menu startup.
    custom_types::Register::AutoRegister();
    if (!EnsureWorldChatDriver()) {
      SetStatus("Could not start the 3D chat panel. The RiftPulse menu is still available; check the mod log.");
      return;
    }
    RiftPulse::RequestChatPanelReposition();
    SetStatus("The movable 3D chat panel is appearing in front of you. Grab its top handle to move it.");
  } catch (...) {
    SetStatus("The 3D chat panel could not start. The RiftPulse menu remains available.");
  }
}

static void ChatPanelSettings_DidActivate(
    HMUI::ViewController* self, bool firstActivation, bool addedToHierarchy,
    bool screenSystemEnabling) {
  if (!firstActivation) return;
  LoadWorldChatSettings();
  auto camera = UnityEngine::Camera::get_main();
  if (camera && camera->get_transform()) {
    auto transform = camera->get_transform();
    worldChatSettingsCameraPosition = WorldChatAnchorPosition(transform);
    worldChatSettingsCameraRight = WorldChatHorizontalRight(transform);
    worldChatSettingsCameraUp = UnityEngine::Vector3(0.0f, 1.0f, 0.0f);
    worldChatSettingsCameraForward = WorldChatHorizontalForward(transform);
    worldChatSettingsCameraRotation = WorldChatHorizontalCameraRotation(transform);
    worldChatSettingsPoseCaptured = true;
  }

  // BSML's scrollable settings container is centered in the submenu. Keep the
  // five panel controls together here rather than scattering them on the mod page.
  auto* container = BSML::Lite::CreateScrollableSettingsContainer(self);
  auto* displayLabTitle = BSML::Lite::CreateText(container, "RIFTPULSE  /  DISPLAY LAB", 3.1f, {0.0f, 19.5f}, {52.0f, 3.8f});
  auto* displayLabSubtitle = BSML::Lite::CreateText(container, "POSITION  •  DISTANCE  •  SURFACE SIZE", 2.25f, {0.0f, 16.0f}, {52.0f, 2.8f});
  BSML::Lite::CreateSliderSetting(container, "LEFT / RIGHT  •  X", 0.05f,
      worldChatSettings.x, -5.0f, 5.0f,
      [](float value) { SetWorldChatPanelSetting(0, value); });
  BSML::Lite::CreateSliderSetting(container, "UP / DOWN  •  Y", 0.05f,
      worldChatSettings.y, -4.0f, 4.0f,
      [](float value) { SetWorldChatPanelSetting(1, value); });
  BSML::Lite::CreateSliderSetting(container, "DISTANCE  •  Z", 0.05f,
      worldChatSettings.z, 0.3f, 8.0f,
      [](float value) { SetWorldChatPanelSetting(2, value); });
  BSML::Lite::CreateSliderSetting(container, "SURFACE WIDTH", 2.0f,
      worldChatSettings.width, 60.0f, 240.0f,
      [](float value) { SetWorldChatPanelSetting(3, value); });
  BSML::Lite::CreateSliderSetting(container, "SURFACE HEIGHT", 2.0f,
      worldChatSettings.height, 40.0f, 180.0f,
      [](float value) { SetWorldChatPanelSetting(4, value); });
  BSML::Lite::CreateSliderSetting(container, "TEXT SIZE", 0.1f,
      worldChatSettings.textSize, 1.4f, 6.0f,
      [](float value) { SetWorldChatPanelSetting(5, value); });
  BSML::Lite::CreateSliderSetting(container, "INNER PADDING", 0.25f,
      worldChatSettings.padding, 0.0f, 10.0f,
      [](float value) { SetWorldChatPanelSetting(6, value); });
  BSML::Lite::CreateSliderSetting(container, "ROTATION  •  PITCH", 1.0f,
      worldChatSettings.rotationEuler.x, -180.0f, 180.0f,
      [](float value) { SetWorldChatPanelSetting(7, value); });
  BSML::Lite::CreateSliderSetting(container, "ROTATION  •  YAW", 1.0f,
      worldChatSettings.rotationEuler.y, 0.0f, 360.0f,
      [](float value) { SetWorldChatPanelSetting(8, value); });
  BSML::Lite::CreateSliderSetting(container, "ROTATION  •  ROLL", 1.0f,
      worldChatSettings.rotationEuler.z, -180.0f, 180.0f,
      [](float value) { SetWorldChatPanelSetting(9, value); });
  BSML::Lite::CreateUIButton(container, "NAME COLORS  /  PLATFORM ↔ CHATTER", "PracticeButton",
      UnityEngine::Vector2(0.0f, -19.0f), UnityEngine::Vector2(48.0f, 3.4f),
      []() {
        worldChatSettings.nameColorMode = worldChatSettings.nameColorMode == 0 ? 1 : 0;
        SaveWorldChatSettings();
        worldChatNextPoll = 0.0f;
      });
}

MOD_EXTERN_FUNC void late_load() noexcept {
  BSML::Init();
  BSML::LateInit();
  BSML::Register::RegisterMainMenuViewControllerMethod(
      "RiftPulse", "RiftPulse", "Connect Quest to RiftPulse",
      BuildRiftPulseMenu);
  // Start the non-visual BSR driver at game launch. It recreates the transient
  // RiftPulse Requests level pack and restores its ordered contents from history.
  try {
    custom_types::Register::AutoRegister();
    EnsureBsrPanelDriver();
    ResumePairing();
  } catch (...) {
    // Keep the main mod menu available if optional playlist startup cannot run.
  }
  // Panel settings now open from a button inside RiftPulse itself; no separate
  // extra mod-menu entry is registered for customization.
}
