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
#include "UnityEngine/Events/UnityAction.hpp"
#include "UnityEngine/UI/VerticalLayoutGroup.hpp"
#include "UnityEngine/UI/ScrollRect.hpp"
#include "UnityEngine/UI/Mask.hpp"
#include "UnityEngine/UI/HorizontalLayoutGroup.hpp"
#include "UnityEngine/UI/LayoutElement.hpp"
#include "TMPro/TextMeshProUGUI.hpp"
#include "TMPro/TextAlignmentOptions.hpp"
#include "TMPro/TMP_Settings.hpp"
#include "UnityEngine/Sprite.hpp"
#include "UnityEngine/Texture2D.hpp"
#include "UnityEngine/ImageConversion.hpp"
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
#include "TMPro/TMP_TextInfo.hpp"
#include "TMPro/TMP_CharacterInfo.hpp"
#include "TMPro/TMP_LineInfo.hpp"
#include "provider-icons-data.inc.hpp"
#include "riftpulse-playlist-cover-data.inc.hpp"
#include <regex>
#include <vector>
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
static constexpr const char* MOD_VERSION = "0.7.9";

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
static UnityEngine::UI::Button* audioButton = nullptr;
static HMUI::CurvedTextMeshPro* chatCardStatusLabel = nullptr;
static HMUI::CurvedTextMeshPro* bsrCardStatusLabel = nullptr;
static HMUI::CurvedTextMeshPro* audioCardStatusLabel = nullptr;
static UnityEngine::UI::Button* premiumRefreshButton = nullptr;
static UnityEngine::UI::Button* chatSettingsSwitchButton = nullptr;
static UnityEngine::UI::Button* bsrSettingsSwitchButton = nullptr;
static UnityEngine::UI::Button* audioSettingsSwitchButton = nullptr;
static HMUI::CurvedTextMeshPro* songQueueLabel = nullptr;
static UnityEngine::Transform* mainMenuRoot = nullptr;
static HMUI::ViewController* riftPulseMenuViewController = nullptr;
static BSML::ModalView* worldChatColorPickerModal = nullptr;
static UnityEngine::UI::Button* worldChatTwitchColorButton = nullptr;
static UnityEngine::UI::Button* worldChatTikTokColorButton = nullptr;
static UnityEngine::UI::Button* worldChatYouTubeColorButton = nullptr;
static TMPro::TextMeshProUGUI* bsrProfileLabelText = nullptr;
static bool bsrProfileSwitchingModal = false;
static UnityEngine::UI::VerticalLayoutGroup* CreateQuestVerticalLayout(
    UnityEngine::Component* parent, const std::string& name,
    float width, float height, float spacing,
    UnityEngine::Color surfaceColor, bool drawSurface, int padding);
static UnityEngine::UI::HorizontalLayoutGroup* CreateQuestHorizontalLayout(
    UnityEngine::Component* parent, const std::string& name,
    float width, float height, float spacing,
    UnityEngine::Color surfaceColor, bool drawSurface, int padding);
static HMUI::CurvedTextMeshPro* CreateQuestLayoutText(
    UnityEngine::Component* parent, StringW text, float fontSize,
    float width, float height, TMPro::TextAlignmentOptions alignment);
static UnityEngine::UI::Button* CreateQuestLayoutButton(
    UnityEngine::Component* parent, StringW text, float width, float height,
    std::function<void()> onClick, UnityEngine::Color tint);

// Keep dynamically-created UnityAction delegates strongly rooted until Beat Saber exits.
// Weak GameObject checks can release callbacks for still-live menu buttons during submenu creation.
static std::vector<uint32_t> questButtonActionRoots;
static UnityEngine::UI::Button* CreateQuestUIButton(
    const BSML::Lite::TransformWrapper& parent, StringW text,
    const std::string_view& buttonTemplate,
    UnityEngine::Vector2 position, UnityEngine::Vector2 size,
    std::function<void()> onClick) {
  auto* button = BSML::Lite::CreateUIButton(
      parent, text, buttonTemplate, position, size, std::function<void()>{});
  if (!button || !onClick) return button;
  auto* clickEvent = button->get_onClick();
  if (!clickEvent) return button;
  auto* clickAction =
      custom_types::MakeDelegate<UnityEngine::Events::UnityAction*>(onClick);
  if (!clickAction) return button;
  const auto actionHandle = il2cpp_functions::gchandle_new(
      reinterpret_cast<Il2CppObject*>(clickAction), false);
  if (!actionHandle) return button;
  questButtonActionRoots.push_back(actionHandle);
  clickEvent->AddListener(clickAction);
  return button;
}

static void ShowModuleSettingsPage();
static void DestroyQuestSettingsSubmenuPage();
static void CloseQuestSettingsSubmenu();
static UnityEngine::GameObject* BeginQuestSettingsSubmenu(const std::string& pageName, std::function<void()> onBack);
static void TryScheduleQuestPanelStartup();
static void ShowAudioSettingsPage();
static std::string bsrCommand = "!BSR";
static float bsrRequesterCooldownSeconds = 30.0f;
static float bsrQueueLimit = 10.0f;
static bool bsrRulesSavePending = false;
static float bsrRulesSaveAt = 0.0f;
static void ScheduleBsrSettingsSave() { bsrRulesSavePending = true; bsrRulesSaveAt = UnityEngine::Time::get_realtimeSinceStartup() + 0.65f; }
static std::vector<UnityEngine::GameObject*> mainMenuObjects;
static UnityEngine::GameObject* questSettingsPageRoot = nullptr;
static bool questSettingsPageActive = false;
static std::string questSettingsPageName;
static float questPanelStartupStartedAt = 0.0f;
static bool questPanelStartupScheduled = false;
static bool questPanelStartupCompleted = false;
static bool questModuleSettingsLoaded = false;
static float moduleSettingsRetryAt = 0.0f;

static std::string deviceId;
static std::string deviceCredential;
static std::string challengeId;
static std::string pairingCode;
static bool requestInFlight = false;
static bool pairingResumePending = false;
static std::string requestDiagnostic;
static bool isPaired = false;
static bool chatEnabled = true;
static bool bsrEnabled = true;
static bool audioEnabled = true;
static bool moduleInstalledChat = false;
static bool moduleInstalledBsr = false;
static bool moduleInstalledAudio = false;

// Optional Quest modules resolve this function through the loaded Core handle.
// Core remains the only menu/pairing plugin; an absent module is never rendered.
extern "C" __attribute__((visibility("default")))
bool RiftPulseCoreRegisterModule(const char* moduleId) noexcept {
  if (!moduleId) return false;
  if (std::strcmp(moduleId, "chat") == 0) moduleInstalledChat = true;
  else if (std::strcmp(moduleId, "bsr") == 0) moduleInstalledBsr = true;
  else if (std::strcmp(moduleId, "audio") == 0) moduleInstalledAudio = true;
  else return false;
  return true;
}
static bool pairingPollInFlight = false;
static float pairingNextPollAt = 0.0f;
static void ForceRefreshWorldAudioConfig();

struct WorldChatPanelSettings {
  float x = 0.0f;
  float y = 4.1f;
  float z = 3.5f;
  float width = 112.0f;
  float height = 100.0f;
  float textSize = 3.2f;
  float padding = 2.5f;
  int nameColorMode = 0;
  UnityEngine::Color twitchColor = UnityEngine::Color(0.66f, 0.28f, 1.0f, 1.0f);
  UnityEngine::Color tiktokColor = UnityEngine::Color(0.96f, 0.97f, 1.0f, 1.0f);
  UnityEngine::Color youtubeColor = UnityEngine::Color(1.0f, 0.20f, 0.20f, 1.0f);
  UnityEngine::Vector3 rotationEuler = UnityEngine::Vector3(0.0f, 0.0f, 0.0f);
  UnityEngine::Quaternion rotationOffset = UnityEngine::Quaternion(0.0f, 0.0f, 0.0f, 1.0f);
  bool hasRotationOffset = false;
};
static WorldChatPanelSettings worldChatSettings;
static bool worldChatSettingsLoaded = false;
static bool worldChatRotationSettingChanged = false;
static bool worldChatActiveGameplayProfile = false;
static bool worldChatProfileInitialized = false;
static bool worldChatProfileEditMode = false;
static bool worldChatProfileEditTarget = false;
static TMPro::TextMeshProUGUI* worldChatProfileLabelText = nullptr;
static float worldChatNextPoll = 0.0f;
// Snapshot headset pose when settings opens. Slider callbacks use this fixed frame,
// so turning the headset while adjusting values cannot drag the panel along.
static bool worldChatSettingsPoseCaptured = false;
static UnityEngine::UI::Button* worldChatSizeSmallButton = nullptr;
static UnityEngine::UI::Button* worldChatSizeNormalButton = nullptr;
static UnityEngine::UI::Button* worldChatSizeBigButton = nullptr;
static UnityEngine::Vector3 worldChatSettingsCameraPosition;
static UnityEngine::Vector3 worldChatSettingsCameraRight;
static UnityEngine::Vector3 worldChatSettingsCameraUp;
static UnityEngine::Vector3 worldChatSettingsCameraForward;
static UnityEngine::Quaternion worldChatSettingsCameraRotation = UnityEngine::Quaternion(0.0f, 0.0f, 0.0f, 1.0f);
static void LoadWorldChatSettings();
static void SaveWorldChatSettings();
static void SetWorldChatPanelSetting(int field, float value);
static void ShowChatPanelSettingsPage();
static void SelectWorldChatProfileForSettings(bool gameplay);
static void FinishWorldChatProfileEdit();
static void DestroyWorldChatPanel(bool savePlacement);
static void ApplyQuestDarkBackground(UnityEngine::GameObject* object, UnityEngine::Color color);

// Keep the panel at eye level regardless of HMD pitch. Z follows headset yaw,
// while Y is world vertical; looking down must never drive the panel into the floor.
static UnityEngine::Vector3 WorldChatHorizontalForward(UnityEngine::Transform* transform) {
  if (!transform) return UnityEngine::Vector3(0.0f, 0.0f, 1.0f);
  // Match PCVR: use the stable XR tracking-origin heading, not the live HMD
  // gaze direction. Quest can report a different camera yaw while recentering.
  auto origin = transform->get_root();
  UnityEngine::Transform* reference = transform;
  if (origin) reference = origin;
  auto forward = reference->get_forward();
  forward.y = 0.0f;
  float length = std::sqrt(forward.x * forward.x + forward.z * forward.z);
  if (length < 0.0001f && reference != transform) {
    forward = transform->get_forward();
    forward.y = 0.0f;
    length = std::sqrt(forward.x * forward.x + forward.z * forward.z);
  }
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
  if (heading) heading->set_text(StringW(text.find("PREMIUM") != std::string::npos ? "RIFTPULSE  /  PREMIUM" : "RIFTPULSE"));
}

static void RefreshPairingCodeLabel() {
  if (pairingCodeLabel)
    pairingCodeLabel->set_text(StringW(isPaired ? "CONNECTED" : (pairingCode.empty() ? "-----" : pairingCode)));
  if (codeButton)
    BSML::Lite::SetButtonText(codeButton, isPaired ? "DISCONNECT" : "GENERATE PAIRING CODE");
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

static std::string RiftPulseSharedDataFile(
    const std::string& sharedName, const std::vector<std::string>& legacyNames) {
  const auto target = RiftPulseDataFile(sharedName);
  if (target.empty()) return {};
  struct stat targetInfo{};
  if (stat(target.c_str(), &targetInfo) == 0) return target;
  std::string newestPath;
  time_t newestTime = 0;
  bool found = false;
  for (const auto& legacyName : legacyNames) {
    const auto candidate = RiftPulseDataFile(legacyName);
    struct stat info{};
    if (candidate.empty() || stat(candidate.c_str(), &info) != 0) continue;
    if (!found || info.st_mtime >= newestTime) {
      newestPath = candidate; newestTime = info.st_mtime; found = true;
    }
  }
  if (found && rename(newestPath.c_str(), target.c_str()) == 0)
    chmod(target.c_str(), S_IRUSR | S_IWUSR);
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



static std::string JsonModuleSettings(const std::string& json, const std::string& module) {
  const auto moduleMarker = "\"" + module + "\"";
  const auto modulePosition = json.find(moduleMarker);
  if (modulePosition == std::string::npos) return {};
  const auto settingsPosition = json.find("\"settings\"", modulePosition + moduleMarker.size());
  if (settingsPosition == std::string::npos) return {};
  const auto begin = json.find('{', settingsPosition);
  if (begin == std::string::npos) return {};
  const auto end = json.find('}', begin + 1);
  if (end == std::string::npos) return {};
  return json.substr(begin, end - begin + 1);
}

static void RefreshSongRequestQueue();
static UnityEngine::UI::HorizontalLayoutGroup* CreateQuestHorizontalLayout(
    UnityEngine::Component* parent, const std::string& name,
    float width, float height, float spacing,
    UnityEngine::Color surfaceColor, bool drawSurface, int padding);
static void ShowBsrSettingsPage();
static void ShowBsrQueuePanel();
static void SaveBsrSettings(bool closePage = true);
static void BeginBsrProfileEdit();
static void SelectBsrProfileForSettings(bool gameplay);
static void FinishBsrProfileEdit();
static void SwitchBsrPlacementProfileIfNeeded();
static const char* BsrProfileLabel();
static void LoadBsrPanelPose();
static float GetBsrPanelSetting(int field);
static void SetBsrPanelSetting(int field, float value);
static const char* BsrProfileLabel();

static void TintQuestModuleButton(UnityEngine::UI::Button* button, bool enabled) {
  if (!button) return;
  const auto tint = enabled
      ? UnityEngine::Color(0.94f, 0.30f, 0.36f, 0.98f)
      : UnityEngine::Color(0.28f, 0.30f, 0.34f, 0.88f);
  auto* imageView = button->GetComponent<HMUI::ImageView*>();
  if (imageView) {
    imageView->set_useScriptableObjectColors(false);
    imageView->set_gradient(false);
    imageView->set_color(tint);
    imageView->set_color0(tint);
    imageView->set_color1(tint);
  }
  auto* image = button->GetComponent<UnityEngine::UI::Image*>();
  if (image) image->set_color(tint);
}
static void RefreshModuleButtons() {
  // Keep the main-menu button labels stable. Rewriting BSML text during a
  // submenu transition can rebuild the label/raycast hierarchy and leave the
  // menu surface intercepting subsequent clicks on Quest.
  if (chatButton) {
    chatButton->set_interactable(true);
    TintQuestModuleButton(chatButton, chatEnabled && isPaired);
  }
  if (bsrButton) {
    bsrButton->set_interactable(true);
    TintQuestModuleButton(bsrButton, bsrEnabled && isPaired);
  }
  if (audioButton) {
    audioButton->set_interactable(true);
    TintQuestModuleButton(audioButton, audioEnabled && isPaired);
  }
  if (chatCardStatusLabel)
    chatCardStatusLabel->set_text(StringW(chatEnabled ? "ACTIVE" : "DISABLED"));
  if (bsrCardStatusLabel)
    bsrCardStatusLabel->set_text(StringW(bsrEnabled ? "ACTIVE" : "DISABLED"));
  if (audioCardStatusLabel)
    audioCardStatusLabel->set_text(StringW(audioEnabled ? "ACTIVE" : "DISABLED"));
  if (chatSettingsSwitchButton) {
    BSML::Lite::SetButtonText(chatSettingsSwitchButton, chatEnabled ? "ON" : "OFF");
    TintQuestModuleButton(chatSettingsSwitchButton, chatEnabled);
  }
  if (bsrSettingsSwitchButton) {
    BSML::Lite::SetButtonText(bsrSettingsSwitchButton, bsrEnabled ? "ON" : "OFF");
    TintQuestModuleButton(bsrSettingsSwitchButton, bsrEnabled);
  }
  if (audioSettingsSwitchButton) {
    BSML::Lite::SetButtonText(audioSettingsSwitchButton, audioEnabled ? "ON" : "OFF");
    TintQuestModuleButton(audioSettingsSwitchButton, audioEnabled);
  }
}


static void ScheduleModuleSettingsRetry() {
  moduleSettingsRetryAt = UnityEngine::Time::get_realtimeSinceStartup() + 30.0f;
  if (!questModuleSettingsLoaded) {
    // Keep safe defaults available while retrying the settings endpoint.
    questModuleSettingsLoaded = true;
    questPanelStartupScheduled = false;
    questPanelStartupCompleted = false;
    questPanelStartupStartedAt = 0.0f;
    RefreshModuleButtons();
  }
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
          ScheduleModuleSettingsRetry();
          const auto code = JsonString(body, "code");
          const auto message = JsonString(body, "message");
          SetStatus("Account linked. Module settings failed (HTTP " +
                    std::to_string(status) + "). " +
                    (message.empty() ? requestDiagnostic : code + ": " + message));
          return;
        }
        chatEnabled = JsonModuleEnabled(body, "chat", true);
        bsrEnabled = JsonModuleEnabled(body, "bsr-song-request", true);
        audioEnabled = JsonModuleEnabled(body, "tts-sound-alerts", true);
        const auto bsrSettings = JsonModuleSettings(body, "bsr-song-request");
        bsrCommand = JsonString(bsrSettings, "command");
        if (bsrCommand.empty()) bsrCommand = "!BSR";
        bsrRequesterCooldownSeconds = std::clamp(JsonNumber(bsrSettings, "requesterCooldownSeconds", 30.0f), 0.0f, 30.0f);
        bsrQueueLimit = std::clamp(JsonNumber(bsrSettings, "queueLimit", 10.0f), 1.0f, 10.0f);
        RefreshModuleButtons();
        moduleSettingsRetryAt = 0.0f;
        questModuleSettingsLoaded = true;
        questPanelStartupScheduled = false;
        questPanelStartupCompleted = false;
        questPanelStartupStartedAt = 0.0f;
        SetStatus("RIFTPULSE ACCOUNT LINKED\n\nCHAT AND BSR SETTINGS LOADED\n\nUse the module buttons to save changes.");
        RefreshSongRequestQueue();
      })) {
    requestInFlight = false;
    ScheduleModuleSettingsRetry();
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
          if (module == "tts-sound-alerts") audioEnabled = !enabled;
          RefreshModuleButtons();
          if (module == "tts-sound-alerts") ForceRefreshWorldAudioConfig();
          return;
        }
        SetStatus("Module setting saved to your RiftPulse account.");
        RefreshModuleButtons();
        if (module == "tts-sound-alerts") ForceRefreshWorldAudioConfig();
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

static void SaveBsrSettings(bool closePage) {
  RecoverStaleHttpRequest();
  if (!isPaired || requestInFlight) { if (!isPaired) SetStatus("Pair this headset to sync BSR request rules."); return; }
  std::string normalizedCommand;
  normalizedCommand.reserve(20);
  for (const unsigned char ch : bsrCommand) { if (std::isalnum(ch) || ch == '_' || ch == '-') { normalizedCommand.push_back(static_cast<char>(ch)); if (normalizedCommand.size() >= 19) break; } }
  if (normalizedCommand.empty()) bsrCommand = "!BSR"; else bsrCommand = "!" + normalizedCommand;
  const int cooldown = static_cast<int>(std::clamp(std::round(bsrRequesterCooldownSeconds), 0.0f, 30.0f));
  const int limit = static_cast<int>(std::clamp(std::round(bsrQueueLimit), 1.0f, 10.0f));
  const std::string body = "{\"settings\":{\"command\":\"" + bsrCommand + "\",\"requesterCooldownSeconds\":" + std::to_string(cooldown) + ",\"queueLimit\":" + std::to_string(limit) + "}}";
  requestInFlight = true;
  auto* request = CreateHttpRequest("PATCH", std::string(API_BASE) + "/device/settings/modules/bsr-song-request", body, deviceCredential);
  if (!request || !SendAsync(request, [closePage](int64_t status, const std::string& response) {
    requestInFlight = false;
    if (status < 200 || status >= 300) { SetStatus("BSR request rules could not be saved. Check the connection and try again."); return; }
    SetStatus("BSR command, cooldown, and queue size saved.");
    if (closePage) { FinishBsrProfileEdit(); CloseQuestSettingsSubmenu(); }
  })) { requestInFlight = false; SetStatus("Could not start the BSR settings save request."); }
}

static void ShowBsrSettingsPage() {
  if (!moduleInstalledBsr) { SetStatus("The Song Requests module is not installed."); return; }
  if (!mainMenuRoot) return;
  LoadBsrPanelPose();
  auto* container = BeginQuestSettingsSubmenu("bsr", []() {
    if (bsrRulesSavePending) bsrRulesSaveAt = UnityEngine::Time::get_realtimeSinceStartup();
    CloseQuestSettingsSubmenu();
  });
  if (!container) return;
  ApplyQuestDarkBackground(container, UnityEngine::Color(0.025f, 0.038f, 0.075f, 0.98f));
  BSML::Lite::CreateText(container, "RIFTPULSE  /  SONG REQUEST SETTINGS", 3.0f,
      {0.0f, 19.0f}, {52.0f, 3.8f});
  BSML::Lite::CreateText(container, "PANEL SIZE", 2.7f,
      {0.0f, 15.2f}, {52.0f, 3.0f});
  BSML::Lite::CreateSliderSetting(container, "WIDTH", 2.0f,
      GetBsrPanelSetting(3), 60.0f, 240.0f,
      [](float value) { SetBsrPanelSetting(3, value); });
  BSML::Lite::CreateSliderSetting(container, "HEIGHT", 2.0f,
      GetBsrPanelSetting(4), 40.0f, 180.0f,
      [](float value) { SetBsrPanelSetting(4, value); });
  BSML::Lite::CreateText(container, "REQUEST RULES", 2.7f,
      {0.0f, -1.0f}, {52.0f, 3.0f});
  BSML::Lite::CreateStringSetting(container, "CHAT COMMAND", StringW(bsrCommand),
      UnityEngine::Vector2(0.0f, -4.5f), [](StringW value) {
        bsrCommand = static_cast<std::string>(value);
        ScheduleBsrSettingsSave();
      });
  BSML::Lite::CreateSliderSetting(container, "REQUESTER COOLDOWN  /  SECONDS", 1.0f,
      bsrRequesterCooldownSeconds, 0.0f, 30.0f,
      [](float value) { bsrRequesterCooldownSeconds = std::clamp(value, 0.0f, 30.0f); ScheduleBsrSettingsSave(); });
  BSML::Lite::CreateSliderSetting(container, "MAX SONGS PER VIEWER", 1.0f,
      bsrQueueLimit, 1.0f, 10.0f,
      [](float value) { bsrQueueLimit = std::clamp(value, 1.0f, 10.0f); ScheduleBsrSettingsSave(); });
}

static void GeneratePairingCode();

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

static void ToggleAudioModule() {
  RecoverStaleHttpRequest();
  if (requestInFlight || !isPaired) return;
  audioEnabled = !audioEnabled;
  RefreshModuleButtons();
  SaveModuleSetting("tts-sound-alerts", audioEnabled);
  ForceRefreshWorldAudioConfig();
}

static void ShowModuleSettingsPage() {
  if (!mainMenuRoot) return;
  auto* container = BeginQuestSettingsSubmenu("modules", []() { CloseQuestSettingsSubmenu(); });
  if (!container) return;
  ApplyQuestDarkBackground(container, UnityEngine::Color(0.008f, 0.018f, 0.036f, 0.96f));
  const auto clear = UnityEngine::Color(0.0f, 0.0f, 0.0f, 0.0f);
  const auto cardBackground = UnityEngine::Color(0.008f, 0.018f, 0.036f, 0.66f);
  const auto enabledColor = UnityEngine::Color(0.13f, 0.48f, 0.29f, 1.0f);
  const auto disabledColor = UnityEngine::Color(0.55f, 0.17f, 0.20f, 1.0f);
  BSML::Lite::CreateText(container, "RIFTPULSE  /  MODULE SETTINGS", 3.6f,
      {0.0f, 19.0f}, {59.0f, 4.0f});
  BSML::Lite::CreateText(container,
      "Toggle a module without losing its saved floating-panel position.",
      2.3f, {0.0f, 14.5f}, {59.0f, 3.0f});
  auto* cards = CreateQuestHorizontalLayout(
      container->GetComponent<UnityEngine::RectTransform*>(),
      "RiftPulse Module Settings Cards", 60.0f, 31.0f, 1.0f, clear, false, 0);
  if (cards) {
    auto createModuleCard = [&](const std::string& title, const std::string& description,
        bool enabled, UnityEngine::UI::Button*& switchButton, std::function<void()> onToggle,
        const std::string& cardName) {
      auto* card = CreateQuestVerticalLayout(
          cards, cardName, 19.3f, 29.5f, 1.0f, cardBackground, true, 1);
      if (!card) return;
      auto* header = CreateQuestHorizontalLayout(
          card, cardName + " Header", 18.0f, 5.0f, 0.2f, clear, false, 0);
      if (header) {
        CreateQuestLayoutText(header, StringW(title), 2.65f, 10.0f, 4.5f,
            TMPro::TextAlignmentOptions::Left);
        switchButton = CreateQuestLayoutButton(
            header, enabled ? "ON" : "OFF", 7.0f, 4.2f, std::move(onToggle),
            enabled ? enabledColor : disabledColor);
      }
      CreateQuestLayoutText(card, StringW(description), 2.05f, 17.2f, 11.5f,
          TMPro::TextAlignmentOptions::Center);
      CreateQuestLayoutText(card, enabled ? "MODULE ACTIVE" : "MODULE DISABLED",
          1.8f, 17.2f, 3.0f, TMPro::TextAlignmentOptions::Center);
    };
    createModuleCard("CHAT",
        "Combined Twitch, TikTok, and YouTube chat in the floating chat panel.",
        chatEnabled, chatSettingsSwitchButton, []() { ToggleChat(); if (chatSettingsSwitchButton) { BSML::Lite::SetButtonText(chatSettingsSwitchButton, chatEnabled ? "ON" : "OFF"); TintQuestModuleButton(chatSettingsSwitchButton, chatEnabled); } },
        "RiftPulse Chat Module Card");
    createModuleCard("SONG REQUEST",
        "Viewer BSR requests, queue controls, and song downloads.",
        bsrEnabled, bsrSettingsSwitchButton, []() { ToggleBsr(); if (bsrSettingsSwitchButton) { BSML::Lite::SetButtonText(bsrSettingsSwitchButton, bsrEnabled ? "ON" : "OFF"); TintQuestModuleButton(bsrSettingsSwitchButton, bsrEnabled); } },
        "RiftPulse Song Request Module Card");
    createModuleCard("TTS / SOUND ALERTS",
        "Stream speech and event sounds using your saved account settings.",
        audioEnabled, audioSettingsSwitchButton, []() { ToggleAudioModule(); if (audioSettingsSwitchButton) { BSML::Lite::SetButtonText(audioSettingsSwitchButton, audioEnabled ? "ON" : "OFF"); TintQuestModuleButton(audioSettingsSwitchButton, audioEnabled); } },
        "RiftPulse Audio Module Card");
  }
  RefreshModuleButtons();
}

static void DisconnectDevice() {
  RecoverStaleHttpRequest();
  if (!isPaired || requestInFlight || deviceCredential.empty()) return;
  requestInFlight = true;
  auto* request = CreateHttpRequest(
      "POST", std::string(API_BASE) + "/device/disconnect", "{}", deviceCredential);
  if (!request || !SendAsync(request, [](int64_t status, const std::string& response) {
        requestInFlight = false;
        if (status < 200 || status >= 300) {
          const auto message = JsonString(response, "message");
          SetStatus("Disconnect failed (HTTP " + std::to_string(status) + "). " +
                    (message.empty() ? requestDiagnostic : message));
          return;
        }
        const auto identity = RiftPulseDataFile("riftpulse-device-identity.dat");
        if (!identity.empty()) unlink(identity.c_str());
        ClearPairingState();
        deviceId.clear();
        deviceCredential.clear();
        challengeId.clear();
        pairingCode.clear();
        isPaired = false;
        pairingPollInFlight = false;
        pairingNextPollAt = 0.0f;
        RefreshPairingCodeLabel();
        RefreshModuleButtons();
        if (codeButton) BSML::Lite::SetButtonText(codeButton, "GENERATE PAIRING CODE");
        SetStatus("Device disconnected. Generate a new code to pair again.");
      })) {
    requestInFlight = false;
    SetStatus("Could not start device disconnect. " + requestDiagnostic);
  }
}

static void PairingButtonClicked() {
  if (isPaired) {
    DisconnectDevice();
    return;
  }
  if (requestInFlight) {
    SetStatus("RiftPulse is finishing a device-link check. Try again in a moment.");
    return;
  }
  GeneratePairingCode();
}

static void UpdatePairingAutoPoll() {
  if (isPaired || challengeId.empty() || pairingPollInFlight) return;
  const float now = UnityEngine::Time::get_realtimeSinceStartup();
  if (now < pairingNextPollAt) return;
  if (requestInFlight) {
    pairingNextPollAt = now + 0.5f;
    return;
  }
  pairingPollInFlight = true;
  auto* request = CreateGetRequest(
      std::string(API_BASE) + "/pairing/challenges/" + challengeId);
  if (!request || !SendAsync(request, [](int64_t status, const std::string& body) {
        pairingPollInFlight = false;
        const float now = UnityEngine::Time::get_realtimeSinceStartup();
        if (status < 200 || status >= 300) {
          pairingNextPollAt = now + 5.0f;
          return;
        }
        const auto state = JsonString(body, "status");
        if (state == "claimed") {
          isPaired = true;
          pairingNextPollAt = 0.0f;
          SavePairingState(pairingCode, challengeId);
          RefreshPairingCodeLabel();
          RefreshModuleButtons();
          SetStatus("CONNECTED. Loading your RiftPulse modules...");
          LoadModuleSettings();
          ForceRefreshWorldAudioConfig();
        } else if (state == "expired" || state == "revoked") {
          pairingNextPollAt = 0.0f;
          challengeId.clear();
          pairingCode.clear();
          ClearPairingState();
          RefreshPairingCodeLabel();
          RefreshModuleButtons();
          SetStatus("Pairing code expired. Generate a new code to try again.");
        } else if (state == "pending") {
          pairingNextPollAt = now + 1.5f;
        } else {
          pairingNextPollAt = now + 5.0f;
        }
      })) {
    pairingPollInFlight = false;
    pairingNextPollAt = UnityEngine::Time::get_realtimeSinceStartup() + 5.0f;
  }
}

static void ResumePairing() {
  pairingResumePending = false;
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
          pairingNextPollAt = 0.0f;
          RefreshPairingCodeLabel();
          RefreshModuleButtons();
          if (checkButton) BSML::Lite::SetButtonText(checkButton, "ACCOUNT LINKED");
          SetStatus("ACCOUNT LINK CONFIRMED\n\nLoading your Chat and BSR settings...");
          LoadModuleSettings();
        } else {
          isPaired = false;
          pairingNextPollAt = UnityEngine::Time::get_realtimeSinceStartup() + 1.5f;
          if (checkButton) BSML::Lite::SetButtonText(checkButton, "AUTO CHECKING");
          SetStatus("PAIRING SESSION RESTORED\n\nWaiting for app.riftpulse.me to confirm this code...");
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
  if (requestInFlight) {
    SetStatus("RiftPulse is finishing the previous request. Try again in a moment.");
    return;
  }
  requestInFlight = true;
  SetStatus("Preparing a secure five-digit pairing code...");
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
        pairingNextPollAt = UnityEngine::Time::get_realtimeSinceStartup() + 1.5f;
        SetStatus("PAIRING CODE REGISTERED. Waiting for app.riftpulse.me to confirm...");
        if (checkButton) BSML::Lite::SetButtonText(checkButton, "AUTO CHECKING");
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
  if (!parent) return;
  auto* sprite = BSML::Utilities::ImageResources::GetWhitePixel();
  if (!sprite) sprite = BSML::Utilities::ImageResources::GetBlankSprite();
  if (!sprite) sprite = GetWorldChatWhiteSprite();
  if (!sprite) return;

  auto* image = BSML::Lite::CreateImage(parent, sprite, position, size);
  if (!image) return;
  auto* rect = image->GetComponent<UnityEngine::RectTransform*>();
  if (rect) {
    rect->set_anchorMin(UnityEngine::Vector2(0.5f, 0.5f));
    rect->set_anchorMax(UnityEngine::Vector2(0.5f, 0.5f));
    rect->set_pivot(UnityEngine::Vector2(0.5f, 0.5f));
    rect->set_anchoredPosition(position);
    rect->set_sizeDelta(size);
  }
  image->set_useScriptableObjectColors(false);
  image->set_gradient(false);
  image->set_color(color);
  image->set_color0(color);
  image->set_color1(color);
  image->set_raycastTarget(false);
  image->get_gameObject()->set_name(StringW(name));
  mainMenuObjects.push_back(image->get_gameObject());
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
  if (object && !questSettingsPageActive) mainMenuObjects.push_back(object);
}

static void DestroyQuestSettingsSubmenuPage() {
  if (!questSettingsPageRoot) return;
  auto* oldPage = questSettingsPageRoot;
  questSettingsPageRoot = nullptr;
  // Stop BSML ScrollViewContent::Update before deferred Unity destruction.
  // Otherwise the old scroll view can access a child index after the view is
  // torn down, throwing Transform child out of bounds on the next menu click.
  if (oldPage) oldPage->SetActive(false);
  UnityEngine::Object::Destroy(oldPage);
}

static void CloseQuestSettingsSubmenu() {
  if (!questSettingsPageActive && !questSettingsPageRoot) return;
  questSettingsPageActive = false;
  questSettingsPageName.clear();
  // These switches belong to the page being destroyed; clear them before RefreshModuleButtons.
  chatSettingsSwitchButton = nullptr;
  bsrSettingsSwitchButton = nullptr;
  audioSettingsSwitchButton = nullptr;
  DestroyQuestSettingsSubmenuPage();
  worldChatSettingsPoseCaptured = false;
  worldChatProfileLabelText = nullptr;
  worldChatSizeSmallButton = nullptr;
  worldChatSizeNormalButton = nullptr;
  worldChatSizeBigButton = nullptr;
  worldChatTwitchColorButton = nullptr;
  worldChatTikTokColorButton = nullptr;
  worldChatYouTubeColorButton = nullptr;
  bsrProfileLabelText = nullptr;
  for (auto* object : mainMenuObjects) {
    if (object && object->get_gameObject()) object->SetActive(true);
  }
  RefreshModuleButtons();
}

static UnityEngine::GameObject* BeginQuestSettingsSubmenu(
    const std::string& pageName, std::function<void()> onBack) {
  if (!mainMenuRoot || !riftPulseMenuViewController) return nullptr;
  if (questSettingsPageActive || questSettingsPageRoot) CloseQuestSettingsSubmenu();
  questSettingsPageName = pageName;
  questSettingsPageActive = true;
  for (auto* object : mainMenuObjects) {
    if (object && object->get_gameObject()) object->SetActive(false);
  }

  auto* pageSprite = BSML::Utilities::ImageResources::GetWhitePixel();
  if (!pageSprite) pageSprite = GetWorldChatWhiteSprite();
  auto* hostImage = pageSprite
      ? BSML::Lite::CreateImage(mainMenuRoot, pageSprite,
            UnityEngine::Vector2(0.0f, 0.0f), UnityEngine::Vector2(80.0f, 60.0f))
      : nullptr;
  if (!hostImage || !hostImage->get_gameObject()) {
    questSettingsPageActive = false;
    questSettingsPageName.clear();
    for (auto* object : mainMenuObjects) {
      if (object && object->get_gameObject()) object->SetActive(true);
    }
    return nullptr;
  }

  auto pageHost = hostImage->get_gameObject();
  auto* pageHostRaw = pageHost.unsafePtr();
  auto* hostRect = hostImage->GetComponent<UnityEngine::RectTransform*>();
  if (hostRect) {
    hostRect->set_anchorMin(UnityEngine::Vector2(0.0f, 0.0f));
    hostRect->set_anchorMax(UnityEngine::Vector2(1.0f, 1.0f));
    hostRect->set_pivot(UnityEngine::Vector2(0.5f, 0.5f));
    hostRect->set_offsetMin(UnityEngine::Vector2(0.0f, 0.0f));
    hostRect->set_offsetMax(UnityEngine::Vector2(0.0f, 0.0f));
  }
  hostImage->set_raycastTarget(false);
  hostImage->set_color(UnityEngine::Color(0.0f, 0.0f, 0.0f, 0.0f));

  auto* container = BSML::Lite::CreateScrollableSettingsContainer(pageHostRaw->get_transform());
  if (!container) {
    pageHostRaw->SetActive(false);
    UnityEngine::Object::Destroy(pageHostRaw);
    questSettingsPageActive = false;
    questSettingsPageName.clear();
    for (auto* object : mainMenuObjects) {
      if (object && object->get_gameObject()) object->SetActive(true);
    }
    return nullptr;
  }
  questSettingsPageRoot = pageHostRaw;
  pageHostRaw->SetActive(true);
  container->SetActive(true);
  ApplyQuestDarkBackground(container, UnityEngine::Color(0.008f, 0.018f, 0.036f, 0.97f));
  CreateQuestUIButton(container->get_transform(), "BACK", "PracticeButton",
      UnityEngine::Vector2(-22.0f, 23.0f), UnityEngine::Vector2(15.0f, 3.6f),
      [onBack]() {
        if (onBack) onBack();
        else CloseQuestSettingsSubmenu();
      });
  return container;
}

#include "menu-layout-port.inc"

static void DisableQuestViewControllerBackplate(HMUI::ViewController* viewController) {
  if (!viewController) return;
  auto rootObject = viewController->get_gameObject();
  if (!rootObject) return;
  // Some Beat Saber/BSML builds attach a default white surface to the root.
  // Disable both supported image types before first activation and on reuse.
  if (auto* imageView = rootObject->GetComponent<HMUI::ImageView*>())
    imageView->set_enabled(false);
  if (auto* image = rootObject->GetComponent<UnityEngine::UI::Image*>())
    image->set_enabled(false);
}

static void StartQuestMenuRuntime();

static void BuildRiftPulseMenu(HMUI::ViewController* viewController,
                               bool firstActivation,
                               bool addedToHierarchy,
                               bool screenSystemEnabling) {
  if (!viewController) return;
  riftPulseMenuViewController = viewController;
  mainMenuRoot = viewController->get_transform();
  DisableQuestViewControllerBackplate(viewController);
  if (questSettingsPageActive) CloseQuestSettingsSubmenu();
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
    pairingResumePending = true;
    StartQuestMenuRuntime();
    return;
  }

  // Preserve the native ViewController orientation. The root-level 180-degree
  // correction made the Quest menu appear from its back side.
  mainMenuObjects.clear();
  LoadWorldChatSettings();

  BuildRiftPulseMenuQuestLayout(root);
  pairingResumePending = true;
  StartQuestMenuRuntime();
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

  codeButton = CreateQuestUIButton(
      root, "GENERATE SECURE CODE", "PracticeButton",
      UnityEngine::Vector2({-15.0f, -10.0f}), UnityEngine::Vector2({25.5f, 4.0f}),
      []() { PairingButtonClicked(); });
  if (codeButton) TrackMainMenuObject(codeButton->get_gameObject());

  checkButton = CreateQuestUIButton(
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

  auto* customizePanelButton = CreateQuestUIButton(
      root, "OPEN CHAT DISPLAY LAB", "PracticeButton",
      UnityEngine::Vector2({15.0f, -4.5f}), UnityEngine::Vector2({25.5f, 3.4f}),
      []() { ShowChatPanelSettingsPage(); });
  if (customizePanelButton) TrackMainMenuObject(customizePanelButton->get_gameObject());

  chatButton = CreateQuestUIButton(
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

  bsrButton = CreateQuestUIButton(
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

  auto* configureDisplayButton = CreateQuestUIButton(
      root, "DISPLAY SETTINGS", "PracticeButton",
      UnityEngine::Vector2({15.0f, -23.7f}), UnityEngine::Vector2({24.0f, 3.2f}),
      []() { ShowChatPanelSettingsPage(); });
  if (configureDisplayButton) TrackMainMenuObject(configureDisplayButton->get_gameObject());

  auto* recenterDisplayButton = CreateQuestUIButton(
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
static TMPro::TextMeshProUGUI* worldChatTitleText = nullptr;
static TMPro::TextMeshProUGUI* worldChatHandleLabel = nullptr;
static UnityEngine::UI::Button* worldChatLockButton = nullptr;
static UnityEngine::UI::Image* worldChatLockBody = nullptr;
static UnityEngine::RectTransform* worldChatLockShackleRightRect = nullptr;
static UnityEngine::RectTransform* worldChatLockShackleTopRect = nullptr;
static UnityEngine::Sprite* worldChatWhiteSprite = nullptr;
static UnityEngine::RectTransform* worldChatPlatformMarkRects[6] = {};
static UnityEngine::RectTransform* worldChatSurfaceRect = nullptr;
static UnityEngine::Sprite* worldChatYoutubeSprite = nullptr;
static UnityEngine::Sprite* worldChatTiktokSprite = nullptr;
static UnityEngine::Sprite* worldChatTwitchSprite = nullptr;
static std::vector<HMUI::ImageView*> worldChatMessageProviderIcons;
static UnityEngine::RectTransform* worldChatHeaderRect = nullptr;
static UnityEngine::RectTransform* worldChatRailRect = nullptr;
static bool worldChatLocked = false;
static bool worldChatRequestInFlight = false;
static float worldChatRequestStartedAt = 0.0f;
static bool worldChatNeedsReposition = false;
static bool worldChatModuleEnabled = true;
static bool worldChatPanelRequested = false;
static float worldChatPanelReadyAt = 0.0f;
static bool worldChatPairingPromptVisible = false;
// worldChatNextPoll is declared with the other shared chat state above.
static float worldChatNextPlacementSave = 0.0f;
static bool worldChatHasSavedPanelPose = false;
static UnityEngine::Vector3 worldChatLastSavedPanelPosition;
static UnityEngine::Quaternion worldChatLastSavedPanelRotation = UnityEngine::Quaternion(0.0f, 0.0f, 0.0f, 1.0f);
// Save manual drags against the exact XR basis used to create this persistent
// screen. Beat Saber replaces Camera.main during scene transitions.
static UnityEngine::Vector3 worldChatPoseAnchor;
static UnityEngine::Vector3 worldChatPoseRight;
static UnityEngine::Vector3 worldChatPoseForward;
static UnityEngine::Quaternion worldChatPoseCameraRotation = UnityEngine::Quaternion(0.0f, 0.0f, 0.0f, 1.0f);
static bool worldChatPoseBasisCaptured = false;

static UnityEngine::Transform* questPanelStableCameraTransform = nullptr;
static int questPanelStableCameraFrames = 0;
static bool HasStableQuestPanelCamera() {
  auto camera = UnityEngine::Camera::get_main();
  UnityEngine::Transform* transform = nullptr;
  if (camera) transform = camera->get_transform();
  if (!camera || !transform) {
    questPanelStableCameraTransform = nullptr;
    questPanelStableCameraFrames = 0;
    return false;
  }
  if (transform != questPanelStableCameraTransform) {
    questPanelStableCameraTransform = transform;
    questPanelStableCameraFrames = 1;
    return false;
  }
  if (questPanelStableCameraFrames < 5) ++questPanelStableCameraFrames;
  return questPanelStableCameraFrames >= 5;
}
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
  return RiftPulseSharedDataFile("riftpulse-world-chat-position-shared-v7.dat", {
      "riftpulse-world-chat-position-game.dat",
      "riftpulse-world-chat-position-menu.dat",
      "riftpulse-world-chat-position.dat"});
}

static std::string WorldChatSettingsPath() {
  return RiftPulseSharedDataFile("riftpulse-world-chat-settings-shared-v7.dat", {
      "riftpulse-world-chat-settings-game.dat",
      "riftpulse-world-chat-settings-menu.dat",
      "riftpulse-world-chat-settings.dat"});
}

static UnityEngine::Vector3 WorldChatAnchorPosition(UnityEngine::Transform* cameraTransform) {
  if (!cameraTransform) return UnityEngine::Vector3(0.0f, 0.0f, 0.0f);
  // Match PCVR's calibrated XR-origin anchor. Some Quest camera rigs expose a
  // root at eye height (or another invalid tracking height); compensate so
  // lobby/game panel offsets resolve from a consistent floor-level origin.
  auto root = cameraTransform->get_root();
  auto anchor = root ? root->get_position() : cameraTransform->get_position();
  const auto cameraPosition = cameraTransform->get_position();
  const float trackedHeadHeight = cameraPosition.y - anchor.y;
  if (trackedHeadHeight < 0.75f || trackedHeadHeight > 2.35f) {
    float localHeadHeight = cameraTransform->get_localPosition().y;
    if (localHeadHeight < 0.75f || localHeadHeight > 2.35f)
      localHeadHeight = 1.6f;
    anchor.y = cameraPosition.y - localHeadHeight;
  }
  return anchor;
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
      worldChatSettings.width = 112.0f;
      worldChatSettings.height = 100.0f;
    }
    float rx = 0.0f, ry = 0.0f, rz = 0.0f, rw = 1.0f;
    int hasRotation = 0;
    int coordinateFrame = 0;
    if (input >> rx >> ry >> rz >> rw >> hasRotation >> coordinateFrame) {
      if (coordinateFrame == 6 || coordinateFrame == 5 || coordinateFrame == 4 || coordinateFrame == 3) {
        worldChatSettings.rotationOffset = UnityEngine::Quaternion(rx, ry, rz, rw);
        worldChatSettings.hasRotationOffset = hasRotation == 1;
        if (coordinateFrame == 3 && worldChatSettings.hasRotationOffset) {
          const auto faceCorrection = UnityEngine::Quaternion::Euler(0.0f, 180.0f, 0.0f);
          worldChatSettings.rotationOffset = UnityEngine::Quaternion::op_Multiply(
              UnityEngine::Quaternion::Inverse(faceCorrection), worldChatSettings.rotationOffset);
        }
   if (coordinateFrame == 4 || coordinateFrame == 5 || coordinateFrame == 6) {
          input >> worldChatSettings.textSize >> worldChatSettings.padding
                >> worldChatSettings.nameColorMode
                >> worldChatSettings.rotationEuler.x
                >> worldChatSettings.rotationEuler.y
                >> worldChatSettings.rotationEuler.z;
          if (coordinateFrame == 5 || coordinateFrame == 6) {
            input >> worldChatSettings.twitchColor.r >> worldChatSettings.twitchColor.g >> worldChatSettings.twitchColor.b
                  >> worldChatSettings.tiktokColor.r >> worldChatSettings.tiktokColor.g >> worldChatSettings.tiktokColor.b
                  >> worldChatSettings.youtubeColor.r >> worldChatSettings.youtubeColor.g >> worldChatSettings.youtubeColor.b;
          }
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
    if (coordinateFrame == 6 &&
        std::abs(worldChatSettings.rotationEuler.x - 325.0f) < 0.01f &&
        std::abs(worldChatSettings.rotationEuler.y) < 0.01f &&
        std::abs(worldChatSettings.rotationEuler.z) < 0.01f) {
      // Repair only the untouched backwards 0.7.7 panel pose.
      worldChatSettings.rotationEuler = UnityEngine::Vector3(0.0f, 0.0f, 0.0f);
      worldChatSettings.rotationOffset = UnityEngine::Quaternion::get_identity();
      worldChatSettings.hasRotationOffset = false;
      SaveWorldChatSettings();
    }
    if (coordinateFrame == 4 || coordinateFrame == 5 || coordinateFrame == 6) {
      worldChatSettings.textSize = std::clamp(worldChatSettings.textSize, 1.4f, 6.0f);
      worldChatSettings.padding = std::clamp(worldChatSettings.padding, 0.0f, 10.0f);
      worldChatSettings.nameColorMode = std::clamp(worldChatSettings.nameColorMode, 0, 1);
      worldChatSettings.rotationEuler.x = std::clamp(worldChatSettings.rotationEuler.x, -180.0f, 180.0f);
      worldChatSettings.rotationEuler.y = std::clamp(worldChatSettings.rotationEuler.y, 0.0f, 360.0f);
      worldChatSettings.rotationEuler.z = std::clamp(worldChatSettings.rotationEuler.z, -180.0f, 180.0f);
      worldChatSettings.twitchColor.r = std::clamp(worldChatSettings.twitchColor.r, 0.0f, 1.0f);
      worldChatSettings.twitchColor.g = std::clamp(worldChatSettings.twitchColor.g, 0.0f, 1.0f);
      worldChatSettings.twitchColor.b = std::clamp(worldChatSettings.twitchColor.b, 0.0f, 1.0f);
      worldChatSettings.tiktokColor.r = std::clamp(worldChatSettings.tiktokColor.r, 0.0f, 1.0f);
      worldChatSettings.tiktokColor.g = std::clamp(worldChatSettings.tiktokColor.g, 0.0f, 1.0f);
      worldChatSettings.tiktokColor.b = std::clamp(worldChatSettings.tiktokColor.b, 0.0f, 1.0f);
      worldChatSettings.youtubeColor.r = std::clamp(worldChatSettings.youtubeColor.r, 0.0f, 1.0f);
      worldChatSettings.youtubeColor.g = std::clamp(worldChatSettings.youtubeColor.g, 0.0f, 1.0f);
      worldChatSettings.youtubeColor.b = std::clamp(worldChatSettings.youtubeColor.b, 0.0f, 1.0f);
    }
    if (coordinateFrame == 6 && !worldChatSettings.hasRotationOffset && 
        std::abs(worldChatSettings.rotationEuler.x) < 0.01f && 
        std::abs(worldChatSettings.rotationEuler.y - 180.0f) < 0.01f && 
        std::abs(worldChatSettings.rotationEuler.z) < 0.01f) {
      // 0.7.8 used the wrong yaw for the Quest FloatingScreen front face.
      // Correct only the untouched default; retain user-dragged rotations.
      worldChatSettings.rotationEuler = UnityEngine::Vector3(0.0f, 0.0f, 0.0f);
      worldChatSettings.rotationOffset = UnityEngine::Quaternion::get_identity();
      worldChatSettings.hasRotationOffset = false;
      SaveWorldChatSettings();
    }
    // 0.7.6 stores offsets in the XR tracking-origin frame, matching PCVR.
    // Older Quest builds stored them against the live HMD heading. Reset only
    // those legacy coordinates once, preserving dimensions, text, and colors.
    if (coordinateFrame != 6) {
      worldChatSettings.x = 0.0f;
      worldChatSettings.y = 4.1f;
      worldChatSettings.z = 3.5f;
      worldChatSettings.rotationEuler = UnityEngine::Vector3(0.0f, 0.0f, 0.0f);
      worldChatSettings.rotationOffset = UnityEngine::Quaternion::get_identity();
      worldChatSettings.hasRotationOffset = false;
      SaveWorldChatSettings();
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
  
  if (std::abs(worldChatSettings.x) < 0.0001f &&
      std::abs(worldChatSettings.y - 1.1f) < 0.0001f &&
      std::abs(worldChatSettings.z - 2.25f) < 0.0001f) {
    worldChatSettings.x = 0.0f; worldChatSettings.y = 4.1f; worldChatSettings.z = 3.5f;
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
           << (worldChatSettings.hasRotationOffset ? 1 : 0) << " 6 "
           << worldChatSettings.textSize << " " << worldChatSettings.padding << " "
           << worldChatSettings.nameColorMode << " "
           << worldChatSettings.rotationEuler.x << " " << worldChatSettings.rotationEuler.y << " "
           << worldChatSettings.rotationEuler.z << " "
           << worldChatSettings.twitchColor.r << " " << worldChatSettings.twitchColor.g << " " << worldChatSettings.twitchColor.b << " "
           << worldChatSettings.tiktokColor.r << " " << worldChatSettings.tiktokColor.g << " " << worldChatSettings.tiktokColor.b << " "
           << worldChatSettings.youtubeColor.r << " " << worldChatSettings.youtubeColor.g << " " << worldChatSettings.youtubeColor.b << "\n";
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
  // Use the origin/yaw captured when this FloatingScreen was created. The
  // current camera may belong to a different lobby/game scene by now.
  if (!worldChatPoseBasisCaptured) return;
  const auto cameraPosition = worldChatPoseAnchor;
  const auto right = worldChatPoseRight;
  const auto forward = worldChatPoseForward;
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
  SaveWorldChatRotationOffset(rotation, worldChatPoseCameraRotation);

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
  const bool hasFont = worldChatText->get_font() != nullptr;
  auto textObject = worldChatText->get_gameObject();
  if (textObject) textObject->SetActive(hasFont);
  worldChatText->set_enabled(hasFont);
  if (worldChatPanel) worldChatPanel->get_gameObject()->SetActive(worldChatModuleEnabled);
  worldChatText->set_text(StringW(value));
}

static UnityEngine::Sprite* GetWorldChatProviderSprite(const std::string& provider) {
  UnityEngine::Sprite** cached = provider == "youtube" ? &worldChatYoutubeSprite
      : provider == "tiktok" ? &worldChatTiktokSprite
      : provider == "twitch" ? &worldChatTwitchSprite : nullptr;
  if (!cached) return nullptr;
  if (*cached) return *cached;
  std::vector<uint8_t> bytes;
  if (provider == "youtube") bytes.assign(kRiftPulseYoutubePng, kRiftPulseYoutubePng + kRiftPulseYoutubePngSize);
  else if (provider == "tiktok") bytes.assign(kRiftPulseTiktokPng, kRiftPulseTiktokPng + kRiftPulseTiktokPngSize);
  else if (provider == "twitch") bytes.assign(kRiftPulseTwitchPng, kRiftPulseTwitchPng + kRiftPulseTwitchPngSize);
  if (bytes.empty()) return nullptr;
  *cached = BSML::Lite::VectorToSprite(bytes);
  return *cached;
}

static int32_t WorldChatUtf16Length(const std::string& value) {
  int32_t length = 0;
  for (size_t index = 0; index < value.size();) {
    const auto lead = static_cast<unsigned char>(value[index]);
    size_t byteCount = 1;
    int32_t utf16Units = 1;
    if ((lead & 0xF8u) == 0xF0u) {
      byteCount = 4;
      utf16Units = 2;
    } else if ((lead & 0xF0u) == 0xE0u) {
      byteCount = 3;
    } else if ((lead & 0xE0u) == 0xC0u) {
      byteCount = 2;
    }
    length += utf16Units;
    index += std::min(byteCount, value.size() - index);
  }
  return length;
}

struct WorldChatMessageIconRange {
  std::string provider;
  int32_t startCharacter;
  int32_t endCharacter;
};

static void ClearWorldChatMessageProviderIcons() {
  for (auto* image : worldChatMessageProviderIcons)
    if (image) UnityEngine::Object::Destroy(image->get_gameObject());
  worldChatMessageProviderIcons.clear();
}

static void CreateWorldChatMessageProviderIcon(UnityEngine::RectTransform* parent,
                                                const std::string& provider,
                                                float y) {
  if (!parent) return;
  auto* sprite = GetWorldChatProviderSprite(provider);
  if (!sprite) return;
  constexpr float gutter = 4.0f;
  constexpr float iconSize = 3.2f;
  const float feedWidth = std::max(24.0f, worldChatSettings.width
      - worldChatSettings.padding * 2.0f - gutter);
  const float feedX = worldChatSettings.padding + gutter * 0.5f;
  const float feedLeft = feedX - feedWidth * 0.5f;
  const float iconX = feedLeft - iconSize * 0.5f - 0.35f;
  auto* imageView = BSML::Lite::CreateImage(parent, sprite,
      UnityEngine::Vector2(iconX, y), UnityEngine::Vector2(iconSize, iconSize));
  if (!imageView) return;
  imageView->set_useScriptableObjectColors(false);
  imageView->set_gradient(false);
  imageView->set_color(UnityEngine::Color(1.0f, 1.0f, 1.0f, 1.0f));
  imageView->set_raycastTarget(false);
  worldChatMessageProviderIcons.push_back(imageView);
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
  auto* imageView = object->GetComponent<HMUI::ImageView*>();
  if (imageView) {
    imageView->set_useScriptableObjectColors(false);
    imageView->set_gradient(false);
    imageView->set_color(color);
    imageView->set_color0(color);
    imageView->set_color1(color);
    imageView->set_enabled(true);
    return;
  }
  auto* image = object->GetComponent<UnityEngine::UI::Image*>();
  if (image) {
    image->set_color(color);
    image->set_enabled(true);
  }
}

// FloatingScreen prefabs contain their own image-backed face. Re-tint those
// prefab graphics before RiftPulse adds its own foreground surfaces.
static void ApplyQuestPrefabBackground(
    UnityEngine::Transform* root, UnityEngine::Color color) {
  if (!root) return;
  auto* imageView = root->GetComponent<HMUI::ImageView*>();
  if (imageView) {
    imageView->set_useScriptableObjectColors(false);
    imageView->set_gradient(false);
    imageView->set_color(color);
    imageView->set_color0(color);
    imageView->set_color1(color);
    imageView->set_enabled(true);
  } else {
    auto* image = root->GetComponent<UnityEngine::UI::Image*>();
    if (image) {
      image->set_color(color);
      image->set_enabled(true);
    }
  }
  const int32_t childCount = root->get_childCount();
  for (int32_t index = 0; index < childCount; ++index)
    ApplyQuestPrefabBackground(root->GetChild(index), color);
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
    worldChatText->set_fontStyle(TMPro::FontStyles::Normal);
    worldChatText->set_fontSize(worldChatSettings.textSize);
  }
  if (worldChatSurfaceRect) {
    worldChatSurfaceRect->set_sizeDelta(UnityEngine::Vector2(
        worldChatSettings.width, worldChatSettings.height));
  }
  if (worldChatHeaderRect) {
    worldChatHeaderRect->set_sizeDelta(UnityEngine::Vector2(
        std::max(1.0f, worldChatSettings.width), 6.0f));
    worldChatHeaderRect->set_anchoredPosition(UnityEngine::Vector2(
        0.0f, worldChatSettings.height * 0.5f - 3.0f));
  }
  if (worldChatTitleText) {
    auto* titleRect = worldChatTitleText->GetComponent<UnityEngine::RectTransform*>();
    if (titleRect) {
      titleRect->set_anchoredPosition(UnityEngine::Vector2(0.0f, worldChatSettings.height * 0.5f - 3.0f));
      titleRect->set_sizeDelta(UnityEngine::Vector2(std::max(24.0f, worldChatSettings.width - 8.0f), 5.4f));
    }
    worldChatTitleText->set_text(StringW("RiftPulse"));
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
      rect->set_anchoredPosition(UnityEngine::Vector2(worldChatSettings.padding + 2.0f, -6.0f));
      rect->set_sizeDelta(UnityEngine::Vector2(
          std::max(24.0f, worldChatSettings.width - worldChatSettings.padding * 2.0f - 4.0f),
          std::max(18.0f, worldChatSettings.height - 16.0f - worldChatSettings.padding * 2.0f)));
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

static void TintWorldChatSizeButton(UnityEngine::UI::Button* button, UnityEngine::Color tint) {
  if (!button) return;
  auto* imageView = button->GetComponent<HMUI::ImageView*>();
  if (!imageView) return;
  imageView->set_useScriptableObjectColors(false);
  imageView->set_gradient(false);
  imageView->set_color(tint);
  imageView->set_color0(tint);
  imageView->set_color1(tint);
}

static void RefreshWorldChatSizeButtons() {
  const auto active = UnityEngine::Color(0.95f, 0.16f, 0.25f, 1.0f);
  const auto inactive = UnityEngine::Color(0.13f, 0.16f, 0.22f, 1.0f);
  TintWorldChatSizeButton(worldChatSizeSmallButton,
      std::abs(worldChatSettings.textSize - 2.3f) < 0.05f ? active : inactive);
  TintWorldChatSizeButton(worldChatSizeNormalButton,
      std::abs(worldChatSettings.textSize - 3.2f) < 0.05f ? active : inactive);
  TintWorldChatSizeButton(worldChatSizeBigButton,
      std::abs(worldChatSettings.textSize - 4.5f) < 0.05f ? active : inactive);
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
    case 10: worldChatSettings.twitchColor.r = std::clamp(value, 0.0f, 1.0f); break;
    case 11: worldChatSettings.twitchColor.g = std::clamp(value, 0.0f, 1.0f); break;
    case 12: worldChatSettings.twitchColor.b = std::clamp(value, 0.0f, 1.0f); break;
    case 13: worldChatSettings.tiktokColor.r = std::clamp(value, 0.0f, 1.0f); break;
    case 14: worldChatSettings.tiktokColor.g = std::clamp(value, 0.0f, 1.0f); break;
    case 15: worldChatSettings.tiktokColor.b = std::clamp(value, 0.0f, 1.0f); break;
    case 16: worldChatSettings.youtubeColor.r = std::clamp(value, 0.0f, 1.0f); break;
    case 17: worldChatSettings.youtubeColor.g = std::clamp(value, 0.0f, 1.0f); break;
    case 18: worldChatSettings.youtubeColor.b = std::clamp(value, 0.0f, 1.0f); break;
    default: return;
  }
  if (field >= 10 && field <= 18) worldChatNextPoll = 0.0f;
  SaveWorldChatSettings();
  if (worldChatPanel) ApplyWorldChatSettingsToPanel();
}

static UnityEngine::Color WorldChatHsvColor(float hue, float saturation, float value) {
  hue = std::fmod(std::max(0.0f, hue), 1.0f) * 6.0f;
  saturation = std::clamp(saturation, 0.0f, 1.0f);
  value = std::clamp(value, 0.0f, 1.0f);
  const float chroma = value * saturation;
  const float x = chroma * (1.0f - std::fabs(std::fmod(hue, 2.0f) - 1.0f));
  const float m = value - chroma;
  float r = 0.0f, g = 0.0f, b = 0.0f;
  if (hue < 1.0f) { r = chroma; g = x; }
  else if (hue < 2.0f) { r = x; g = chroma; }
  else if (hue < 3.0f) { g = chroma; b = x; }
  else if (hue < 4.0f) { g = x; b = chroma; }
  else if (hue < 5.0f) { r = x; b = chroma; }
  else { r = chroma; b = x; }
  return UnityEngine::Color(r + m, g + m, b + m, 1.0f);
}

static void TintWorldChatColorButton(UnityEngine::UI::Button* button,
                                     UnityEngine::Color color) {
  if (!button) return;
  auto* imageView = button->GetComponent<HMUI::ImageView*>();
  if (imageView) {
    imageView->set_useScriptableObjectColors(false);
    imageView->set_gradient(false);
    imageView->set_color(color);
    imageView->set_color0(color);
    imageView->set_color1(color);
  }
  auto* image = button->GetComponent<UnityEngine::UI::Image*>();
  if (image) image->set_color(color);
}

static void SetWorldChatProviderColor(int provider, UnityEngine::Color color) {
  color.a = 1.0f;
  if (provider == 0) {
    worldChatSettings.twitchColor = color;
    TintWorldChatColorButton(worldChatTwitchColorButton, color);
  } else if (provider == 1) {
    worldChatSettings.tiktokColor = color;
    TintWorldChatColorButton(worldChatTikTokColorButton, color);
  } else if (provider == 2) {
    worldChatSettings.youtubeColor = color;
    TintWorldChatColorButton(worldChatYouTubeColorButton, color);
  }
  SaveWorldChatSettings();
  worldChatNextPoll = 0.0f;
}

static void ShowWorldChatColorPicker(int provider) {
  if (!mainMenuRoot) return;
  if (worldChatColorPickerModal) {
    UnityEngine::Object::Destroy(worldChatColorPickerModal->get_gameObject());
    worldChatColorPickerModal = nullptr;
  }
  const std::string providerName = provider == 0 ? "TWITCH" : provider == 1 ? "TIKTOK" : "YOUTUBE";
  worldChatColorPickerModal = BSML::Lite::CreateModal(
      mainMenuRoot, UnityEngine::Vector2(0.0f, 0.0f), UnityEngine::Vector2(58.0f, 48.0f),
      []() {}, true);
  if (!worldChatColorPickerModal) return;
  ApplyQuestDarkBackground(worldChatColorPickerModal->get_gameObject(),
      UnityEngine::Color(0.018f, 0.028f, 0.060f, 0.98f));
  auto* container = BSML::Lite::CreateScrollableModalContainer(worldChatColorPickerModal);
  if (!container) {
    worldChatColorPickerModal->Hide();
    worldChatColorPickerModal = nullptr;
    return;
  }
  ApplyQuestDarkBackground(container,
      UnityEngine::Color(0.025f, 0.038f, 0.075f, 0.98f));
  BSML::Lite::CreateText(container, providerName + "  /  COLOR WHEEL", 3.0f,
      {0.0f, 19.0f}, {52.0f, 3.5f});
  BSML::Lite::CreateText(container, "Choose a hue and shade. Your chat feed updates live.", 2.05f,
      {0.0f, 16.1f}, {52.0f, 2.8f});

  const float radii[3] = {14.5f, 9.7f, 4.9f};
  const float saturations[3] = {1.0f, 0.72f, 0.42f};
  const float values[3] = {1.0f, 1.0f, 1.0f};
  for (int ring = 0; ring < 3; ++ring) {
    for (int index = 0; index < 12; ++index) {
      const float hue = static_cast<float>(index) / 12.0f;
      const float angle = hue * 6.28318530718f - 1.57079632679f;
      const float x = std::cos(angle) * radii[ring];
      const float y = std::sin(angle) * radii[ring];
      const auto color = WorldChatHsvColor(hue, saturations[ring], values[ring]);
      auto* swatch = CreateQuestUIButton(container->get_transform(), "●",
          "PracticeButton", UnityEngine::Vector2(x, y + 0.3f),
          UnityEngine::Vector2(4.1f, 4.1f),
          [provider, color]() {
            SetWorldChatProviderColor(provider, color);
            if (worldChatColorPickerModal) worldChatColorPickerModal->Hide();
          });
      TintWorldChatColorButton(swatch, color);
    }
  }
  CreateQuestUIButton(container->get_transform(), "CANCEL",
      "PracticeButton", UnityEngine::Vector2(0.0f, -19.0f),
      UnityEngine::Vector2(32.0f, 3.2f), []() {
        if (worldChatColorPickerModal) worldChatColorPickerModal->Hide();
      });
  worldChatColorPickerModal->Show();
}

static void FinishWorldChatProfileEdit() {
  worldChatSettingsPoseCaptured = false;
  worldChatProfileLabelText = nullptr;
  if (!worldChatProfileEditMode) return;
  SaveWorldChatPlacement();
  SaveWorldChatSettings();
  worldChatProfileEditMode = false;
  const bool actualGameplay = IsRiftPulseGameplayScene();
  if (actualGameplay != worldChatActiveGameplayProfile) {
    worldChatActiveGameplayProfile = actualGameplay;
    worldChatSettings = WorldChatPanelSettings{};
    worldChatSettingsLoaded = false;
    LoadWorldChatSettings();
    DestroyWorldChatPanel(false);
    worldChatNextPoll = 0.0f;
  }
}

static void SelectWorldChatProfileForSettings(bool gameplay) {
  InitializeWorldChatPlacementProfile();
  SaveWorldChatPlacement();
  SaveWorldChatSettings();
  worldChatProfileEditMode = true;
  worldChatProfileEditTarget = gameplay;
  if (worldChatActiveGameplayProfile != gameplay) {
    worldChatActiveGameplayProfile = gameplay;
    worldChatSettings = WorldChatPanelSettings{};
    worldChatSettingsLoaded = false;
    LoadWorldChatSettings();
    DestroyWorldChatPanel(false);
    worldChatNextPoll = 0.0f;
  }
  DestroyQuestSettingsSubmenuPage();
  worldChatProfileLabelText = nullptr;
  ShowChatPanelSettingsPage();
}
static void ShowChatPanelSettingsPage() {
  if (!moduleInstalledChat) { SetStatus("The Live Chat module is not installed."); return; }
  if (!mainMenuRoot) return;
  LoadWorldChatSettings();
  auto* container = BeginQuestSettingsSubmenu("chat", []() {
    worldChatSettingsPoseCaptured = false;
    CloseQuestSettingsSubmenu();
  });
  if (!container) return;
  ApplyQuestDarkBackground(container, UnityEngine::Color(0.025f, 0.038f, 0.075f, 0.98f));
  BSML::Lite::CreateText(container, "RIFTPULSE  /  CHAT PANEL SETTINGS", 3.3f,
      {0.0f, 19.0f}, {52.0f, 3.8f});
  BSML::Lite::CreateText(container, "PANEL SIZE", 2.7f,
      {0.0f, 15.2f}, {52.0f, 3.0f});
  BSML::Lite::CreateSliderSetting(container, "WIDTH", 2.0f,
      worldChatSettings.width, 60.0f, 240.0f,
      [](float value) { SetWorldChatPanelSetting(3, value); });
  BSML::Lite::CreateSliderSetting(container, "HEIGHT", 2.0f,
      worldChatSettings.height, 40.0f, 180.0f,
      [](float value) { SetWorldChatPanelSetting(4, value); });
  BSML::Lite::CreateSliderSetting(container, "TEXT SIZE", 0.1f,
      worldChatSettings.textSize, 1.4f, 6.0f,
      [](float value) { SetWorldChatPanelSetting(5, value); });
}

static TMPro::TMP_FontAsset* worldPanelFontAsset = nullptr;
static TMPro::TMP_FontAsset* ResolveWorldChatFont() {
  if (worldPanelFontAsset) return worldPanelFontAsset;
  if (heading && heading->get_font()) {
    worldPanelFontAsset = heading->get_font();
    return worldPanelFontAsset;
  }

  auto curvedTexts = UnityEngine::Resources::FindObjectsOfTypeAll<HMUI::CurvedTextMeshPro*>();
  for (auto* candidate : curvedTexts) {
    if (candidate && candidate->get_font()) {
      worldPanelFontAsset = candidate->get_font();
      return worldPanelFontAsset;
    }
  }
  auto uiTexts = UnityEngine::Resources::FindObjectsOfTypeAll<TMPro::TextMeshProUGUI*>();
  for (auto* candidate : uiTexts) {
    if (candidate && candidate->get_font()) {
      worldPanelFontAsset = candidate->get_font();
      return worldPanelFontAsset;
    }
  }

  auto fonts = UnityEngine::Resources::FindObjectsOfTypeAll<TMPro::TMP_FontAsset*>();
  TMPro::TMP_FontAsset* fallback = nullptr;
  for (auto* font : fonts) {
    if (!font) continue;
    if (!fallback) fallback = font;
    const auto name = static_cast<std::string>(font->get_name());
    if (name.find("Roboto") != std::string::npos ||
        name.find("Noto Sans") != std::string::npos ||
        name.find("Liberation") != std::string::npos ||
        name.find("Arial") != std::string::npos ||
        name.find("Teko") != std::string::npos) {
      worldPanelFontAsset = font;
      return worldPanelFontAsset;
    }
  }
  if (fallback) {
    worldPanelFontAsset = fallback;
    return worldPanelFontAsset;
  }
  auto defaultFont = TMPro::TMP_Settings::get_defaultFontAsset();
  if (defaultFont) worldPanelFontAsset = defaultFont.unsafePtr();
  return worldPanelFontAsset;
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
  textObject->SetActive(false);
  auto* rect = textObject->GetComponent<UnityEngine::RectTransform*>();
  auto* text = textObject->GetComponent<TMPro::TextMeshProUGUI*>();
  if (!rect || !text) {
    UnityEngine::Object::Destroy(textObject);
    return nullptr;
  }
  text->set_enabled(false);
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
  if (fontAsset) {
    text->set_enabled(true);
    textObject->SetActive(true);
  }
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
  worldChatTitleText = nullptr;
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
  worldChatPoseBasisCaptured = false;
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
  if (!HasStableQuestPanelCamera()) return false;
  LoadWorldChatSettings();
  auto camera = UnityEngine::Camera::get_main();
  if (!camera || !camera->get_transform()) return false;
  auto cameraTransform = camera->get_transform();
  const auto cameraPosition = WorldChatAnchorPosition(cameraTransform);
  const auto forward = WorldChatHorizontalForward(cameraTransform);
  const auto right = WorldChatHorizontalRight(cameraTransform);
  worldChatPoseAnchor = cameraPosition;
  worldChatPoseRight = right;
  worldChatPoseForward = forward;
  worldChatPoseCameraRotation = WorldChatHorizontalCameraRotation(cameraTransform);
  worldChatPoseBasisCaptured = true;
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
  const auto chatPanelColor = UnityEngine::Color(0.018f, 0.028f, 0.060f, 0.96f);
  ApplyQuestDarkBackground(worldChatPanel->get_gameObject(), chatPanelColor);
  ApplyQuestPrefabBackground(worldChatPanel->get_transform(), chatPanelColor);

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
  auto* chatHeader = CreateWorldChatLockPart(root, "RiftPulse Quest Chat Black Header",
      UnityEngine::Vector2(worldChatSettings.width, 6.0f),
      UnityEngine::Vector2(0.0f, worldChatSettings.height * 0.5f - 3.0f));
  if (chatHeader) {
    chatHeader->set_color(UnityEngine::Color(0.0f, 0.0f, 0.0f, 0.75f));
    worldChatHeaderRect = chatHeader->GetComponent<UnityEngine::RectTransform*>();
  }
  worldChatTitleText = CreateWorldChatText(
      "RiftPulse Quest Chat Title", 0.0f, worldChatSettings.height * 0.5f - 3.0f,
      std::max(24.0f, worldChatSettings.width - 8.0f), 5.4f, 3.2f,
      TMPro::TextAlignmentOptions::Center);
  if (worldChatTitleText) {
    worldChatTitleText->set_text(StringW("RiftPulse"));
    worldChatTitleText->set_fontStyle(TMPro::FontStyles::Bold);
    worldChatTitleText->set_color(UnityEngine::Color(1.0f, 1.0f, 1.0f, 1.0f));
  }

  // The feed starts below the single-line brand bar. Provider logos remain
  // separate images in the left gutter of each message row.
  constexpr float providerIconGutter = 4.0f;
  worldChatText = CreateWorldChatText(
      "RiftPulse Quest Chat Feed", worldChatSettings.padding + providerIconGutter * 0.5f, -6.0f,
      std::max(24.0f, worldChatSettings.width - worldChatSettings.padding * 2.0f - providerIconGutter),
      std::max(18.0f, worldChatSettings.height - 16.0f - worldChatSettings.padding * 2.0f),
      worldChatSettings.textSize, TMPro::TextAlignmentOptions::BottomLeft);
  worldChatHandleLabel = nullptr;
  if (!worldChatText || !worldChatTitleText) {
    DestroyWorldChatPanel(true);
    return false;
  }
  worldChatText->set_fontStyle(TMPro::FontStyles::Normal);
  worldChatText->set_fontSize(worldChatSettings.textSize);
  worldChatText->set_text(StringW("Waiting for your stream messages..."));
  // No headset/PC artwork or extra module label; the native FloatingScreen
  // grab handle is retained for repositioning.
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
  const auto color = provider == "twitch" ? "#A78BFA" : provider == "youtube" ? "#FF5D68" : provider == "tiktok" ? "#E7EDF5" : "#94A3B8";
  // Platform glyphs are encoded as UTF-8 escapes for source portability.
  const auto mark = provider == "twitch" ? "\xE2\x96\xA3" : provider == "youtube" ? "\xE2\x96\xB6" : provider == "tiktok" ? "\xE2\x99\xAB" : "\xE2\x80\xA2";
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

static std::string WorldChatColorHex(UnityEngine::Color color) {
  static constexpr char digits[] = "0123456789ABCDEF";
  const auto channel = [](float value) {
    return std::clamp(static_cast<int>(std::round(value * 255.0f)), 0, 255);
  };
  const int values[3] = {channel(color.r), channel(color.g), channel(color.b)};
  std::string result = "#000000";
  for (int i = 0; i < 3; ++i) {
    result[1 + i * 2] = digits[(values[i] >> 4) & 0xF];
    result[2 + i * 2] = digits[values[i] & 0xF];
  }
  return result;
}

static std::string FormatWorldChatEntry(const std::string& provider, const std::string& eventKind, const std::string& sender, const std::string& message, bool moderator) {
  const auto safeSender = EscapeChatRichText(sender, 28);
  const auto safeMessage = EscapeChatRichText(message, 4096);
  const std::string moderatorBadge = moderator
      ? "<mark=#D6B45D><color=#111111><b> MOD </b></color></mark> "
      : "";
  const auto nameColor = worldChatSettings.nameColorMode == 1
      ? WorldChatChatterColor(sender)
      : (provider == "twitch" ? WorldChatColorHex(worldChatSettings.twitchColor) : provider == "youtube" ? WorldChatColorHex(worldChatSettings.youtubeColor) : provider == "tiktok" ? WorldChatColorHex(worldChatSettings.tiktokColor) : "#E1E8F3");
  if (eventKind.empty())
    return moderatorBadge + "<color=" + nameColor + "><b>" + safeSender + ":</b></color> <b>" + safeMessage + "</b>\n";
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
  const std::string accent = "#788BAA";
  return moderatorBadge + "<mark=" + accent + "><color=#FFFFFF><b> " + label + " </b></color></mark> "
      + "<color=" + nameColor + "><b>" + safeSender + ":</b></color> <color=#F4F6FA><b>" + safeMessage + "</b></color>\n";
}
static void RenderWorldChatFeed(const std::string& response) {
  // Some API responses omit chatEnabled. In that case use the module setting
  // already loaded from /device/settings/modules instead of treating absence
  // as false and hiding the title, logo, and feed together.
  const std::regex enabledRegex("\"chatEnabled\"\\s*:\\s*(true|false)");
  std::smatch enabledMatch;
  const bool hasEnabledField = std::regex_search(response, enabledMatch, enabledRegex);
  worldChatModuleEnabled = hasEnabledField
      ? enabledMatch[1].str() == "true" : chatEnabled;
  if (worldChatPanel)
    worldChatPanel->get_gameObject()->SetActive(worldChatModuleEnabled);
  if (!worldChatModuleEnabled) return;

  std::string totalViewers = "-";
  std::smatch viewerMatch;
  const std::regex viewerRegex("\"total\"\\s*:\\s*(null|[0-9]+)");
  if (std::regex_search(response, viewerMatch, viewerRegex) && viewerMatch.size() > 1
      && viewerMatch[1].str() != "null") {
    totalViewers = viewerMatch[1].str();
  }

  std::string output;
  std::vector<WorldChatMessageIconRange> messageIconRanges;

  ClearWorldChatMessageProviderIcons();
  const auto messagesStart = response.find("\"messages\"");
  const auto arrayStart = messagesStart == std::string::npos ? std::string::npos : response.find('[', messagesStart);
  const auto arrayEnd = FindMatchingJsonArrayEnd(response, arrayStart);
  if (arrayStart != std::string::npos && arrayEnd != std::string::npos) {
    constexpr float providerIconGutter = 4.0f;
    const auto innerWidth = std::max(24.0f, worldChatSettings.width - worldChatSettings.padding * 2.0f - providerIconGutter);
    const auto charsPerMessageLine = std::max(22.0f, innerWidth * 0.70f / std::max(1.0f, worldChatSettings.textSize / 2.55f));
    struct ChatRenderEntry { std::string receivedAt; std::string provider; std::string text; size_t lines; };
    size_t linesBelow = 0;
    size_t cursor = arrayStart + 1;
    std::vector<ChatRenderEntry> chatEntries;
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
      const std::regex moderatorRegex("\\\"moderator\\\"\\s*:\\s*true");
      const bool moderator = std::regex_search(object, moderatorRegex);
      const auto estimatedCharacters = sender.size() + message.size() + eventKind.size() + 12 + (moderator ? 5 : 0);
      const auto estimatedLines = static_cast<size_t>(std::max(1.0, std::ceil(static_cast<double>(estimatedCharacters) / charsPerMessageLine)));
      chatEntries.push_back({receivedAt, provider, FormatWorldChatEntry(provider, eventKind, sender, message, moderator), estimatedLines});
    }
    std::stable_sort(chatEntries.begin(), chatEntries.end(),
        [](const auto& left, const auto& right) { return left.receivedAt < right.receivedAt; });
    const float innerHeight = std::max(1.0f,
        worldChatSettings.height - 16.0f - worldChatSettings.padding * 2.0f);
    const float lineHeight = std::max(1.25f, worldChatSettings.textSize * 1.1f);
    const size_t availableLines = static_cast<size_t>(
        std::max(1.0f, std::floor(innerHeight / lineHeight)));
    size_t totalLines = 0;
    for (const auto& entry : chatEntries) totalLines += entry.lines;
    // Keep at most ten complete messages/events, then trim the oldest
    // entries until their wrapped lines fit the visible feed height.
    while (chatEntries.size() > 10) {
      totalLines -= chatEntries.front().lines;
      chatEntries.erase(chatEntries.begin());
    }
    while (chatEntries.size() > 1 && totalLines > availableLines) {
      totalLines -= chatEntries.front().lines;
      chatEntries.erase(chatEntries.begin());
    }
    // Keep chronological order so the newest message remains at the bottom.
    int32_t sourceCharacterOffset = 0;
    for (const auto& entry : chatEntries) {
      const int32_t startCharacter = sourceCharacterOffset;
      sourceCharacterOffset += WorldChatUtf16Length(entry.text);
      messageIconRanges.push_back({entry.provider, startCharacter, sourceCharacterOffset});
      output += entry.text;
    }
    if (chatEntries.empty()) {
      output += "No messages yet. Your chat will appear here.\n";
    }
  }
  if (output.empty())
    output = "No messages yet. Your chat will appear here.\n";
  SetWorldChatText(output);

  // Measure the completed feed before positioning logos. TMP supplies the exact
  // source-character-to-line mapping and the rendered line bounds.
  if (worldChatText && worldChatPanel && !messageIconRanges.empty()) {
    worldChatText->ForceMeshUpdate(true, false);
    auto* textInfo = worldChatText->get_textInfo();
    auto* feedRect = worldChatText->GetComponent<UnityEngine::RectTransform*>();
    auto* root = worldChatPanel->get_rectTransform();
    if (textInfo && feedRect && root && textInfo->characterCount > 0 && textInfo->lineCount > 0) {
      const float feedOffsetY = feedRect->get_anchoredPosition().y;
      for (const auto& range : messageIconRanges) {
        int32_t lineIndex = -1;
        for (int32_t characterIndex = 0; characterIndex < textInfo->characterCount; ++characterIndex) {
          const auto character = textInfo->characterInfo[characterIndex];
          if (character.index < range.startCharacter) continue;
          if (character.index >= range.endCharacter) break;
          lineIndex = character.lineNumber;
          break;
        }
        if (lineIndex < 0 || lineIndex >= textInfo->lineCount) continue;
        const auto line = textInfo->lineInfo[lineIndex];
        const float iconCenterY = feedOffsetY + (line.ascender + line.descender) * 0.5f;
        CreateWorldChatMessageProviderIcon(root, range.provider, iconCenterY);
      }
    }
  }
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
          if (worldChatPanelRequested) RenderWorldChatFeed(body);
          if (moduleInstalledAudio && audioEnabled) ProcessWorldChatAudioFeed(body);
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

static void UpdateWorldChatRuntime();
#include "bsr_panel.inc"

static void TryScheduleQuestPanelStartup() {
  if (!isPaired || !questModuleSettingsLoaded || !worldBsrDriverObject) return;

  const float now = UnityEngine::Time::get_realtimeSinceStartup();
  if (!questPanelStartupScheduled) {
    questPanelStartupScheduled = true;
    // Let the Quest XR camera, menu scene, and FloatingScreen prefab finish
    // initializing before either persistent panel is allocated.
    questPanelStartupStartedAt = now + 2.5f;
    return;
  }
  if (now < questPanelStartupStartedAt) return;
  if (!HasStableQuestPanelCamera()) return;

  // Optional module DSOs can register after Core and account settings. Retry
  // each panel independently so a late BSR registration is not lost merely
  // because the Chat panel already completed startup.
  if (moduleInstalledChat && chatEnabled && !worldChatPanelRequested) {
    worldChatPanelRequested = true;
    worldChatPanelReadyAt = now + 0.75f;
    worldChatNextPoll = now;
  }
  if (moduleInstalledBsr && bsrEnabled && !worldBsrPanelRequested) {
    worldBsrShowingHistory = false;
    worldBsrPanelRequested = true;
    worldBsrPanelReadyAt = now + 1.5f;
    worldBsrNextPoll = now;
  }
  questPanelStartupCompleted =
      (moduleInstalledChat && (!chatEnabled || worldChatPanelRequested)) &&
      (moduleInstalledBsr && (!bsrEnabled || worldBsrPanelRequested));
  questPanelStartupStartedAt = now;
}

void RiftPulse::ChatPanelDriver::Update() {
  // The persistent BSR driver owns the shared chat/audio update loop.
}
static void UpdateWorldChatRuntime() {
  if (!moduleInstalledChat && !moduleInstalledAudio) return;
  if (moduleInstalledAudio && audioEnabled) UpdateWorldAudioRuntime();
  const float now = UnityEngine::Time::get_realtimeSinceStartup();

  // Keep the device feed alive for independent TTS/sound alerts even when the
  // player has never opened the optional floating Chat surface.
  if (!moduleInstalledChat) worldChatPanelRequested = false;
  if (!worldChatPanelRequested) {
    if (!isPaired || !moduleInstalledAudio || !audioEnabled) return;
    if (worldChatRequestInFlight && worldChatRequestStartedAt > 0.0f &&
        now - worldChatRequestStartedAt > 70.0f) {
      RecoverStaleHttpRequest();
      worldChatRequestInFlight = false;
      worldChatRequestStartedAt = 0.0f;
      worldChatNextPoll = now;
    }
    if (now >= worldChatNextPoll) {
      worldChatNextPoll = now + 3.0f;
      PollWorldChatPanel();
    }
    return;
  }

  // One shared headset-relative Chat placement persists across lobby/gameplay.
  // Keep the FloatingScreen alive; do not reset its settings on scene changes.
  if (worldChatNeedsReposition) {
    DestroyWorldChatPanel(false);
    std::remove(WorldChatPlacementPath().c_str());
    worldChatNeedsReposition = false;
  }
  // Allow Beat Saber to finish replacing its camera and XR origin before the
  // detached world-space Chat hierarchy is allocated for the new scene.
  if (!worldChatPanel && now < worldChatPanelReadyAt) return;
  if (!worldChatPanel && !CreateWorldChatPanel()) return;
  if (worldChatPanel && worldChatPanel->get_gameObject())
    worldChatPanel->get_gameObject()->SetActive(worldChatModuleEnabled);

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
  worldChatSettings.y = 4.1f;
  worldChatSettings.z = 3.5f;
  worldChatSettings.rotationEuler = UnityEngine::Vector3(0.0f, 0.0f, 0.0f);
  worldChatSettings.rotationOffset = UnityEngine::Quaternion::get_identity();
  worldChatSettings.hasRotationOffset = false;
  worldChatSettingsPoseCaptured = false;
  worldChatPanelReadyAt = 0.0f;
  worldChatNextPoll = 0.0f;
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
  if (!moduleInstalledChat) { SetStatus("The Live Chat module is not installed."); return; }
  if (!moduleInstalledChat || !chatEnabled) {
    SetStatus("Install and enable the RiftPulse Chat module to open the floating Chat panel.");
    return;
  }
  worldChatPanelRequested = true;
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
  const bool editingGameplayProfile = worldChatProfileEditMode ? worldChatProfileEditTarget : worldChatActiveGameplayProfile;
  const auto profileLabel = editingGameplayProfile ? "EDITING: IN-GAME PROFILE" : "EDITING: LOBBY PROFILE";
  worldChatProfileLabelText = BSML::Lite::CreateText(container, profileLabel, 2.35f,
      {0.0f, 12.7f}, {52.0f, 2.6f});
  CreateQuestUIButton(container->get_transform(), "EDIT LOBBY", "PracticeButton",
      UnityEngine::Vector2(-13.0f, 9.5f), UnityEngine::Vector2(23.0f, 3.0f),
      []() { SelectWorldChatProfileForSettings(false); });
  CreateQuestUIButton(container->get_transform(), "EDIT IN-GAME", "PracticeButton",
      UnityEngine::Vector2(13.0f, 9.5f), UnityEngine::Vector2(23.0f, 3.0f),
      []() { SelectWorldChatProfileForSettings(true); });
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
  BSML::Lite::CreateText(container, "CHAT TEXT SIZE", 2.5f,
      {0.0f, -10.5f}, {50.0f, 3.0f});
  worldChatSizeSmallButton = CreateQuestUIButton(container->get_transform(), "SMALL",
      "PracticeButton", UnityEngine::Vector2(-16.0f, -14.0f), UnityEngine::Vector2(14.0f, 3.8f),
      []() { SetWorldChatPanelSetting(5, 2.3f); RefreshWorldChatSizeButtons(); });
  worldChatSizeNormalButton = CreateQuestUIButton(container->get_transform(), "NORMAL",
      "PracticeButton", UnityEngine::Vector2(0.0f, -14.0f), UnityEngine::Vector2(14.0f, 3.8f),
      []() { SetWorldChatPanelSetting(5, 3.2f); RefreshWorldChatSizeButtons(); });
  worldChatSizeBigButton = CreateQuestUIButton(container->get_transform(), "BIG",
      "PracticeButton", UnityEngine::Vector2(16.0f, -14.0f), UnityEngine::Vector2(14.0f, 3.8f),
      []() { SetWorldChatPanelSetting(5, 4.5f); RefreshWorldChatSizeButtons(); });
  RefreshWorldChatSizeButtons();
  BSML::Lite::CreateText(container, "PLATFORM COLORS  /  OPEN A PICKER", 2.5f,
      {0.0f, -18.0f}, {50.0f, 3.0f});
  worldChatTwitchColorButton = CreateQuestUIButton(container->get_transform(),
      "TWITCH", "PracticeButton", UnityEngine::Vector2(-16.0f, -21.5f),
      UnityEngine::Vector2(15.0f, 4.0f), []() { ShowWorldChatColorPicker(0); });
  worldChatTikTokColorButton = CreateQuestUIButton(container->get_transform(),
      "TIKTOK", "PracticeButton", UnityEngine::Vector2(0.0f, -21.5f),
      UnityEngine::Vector2(15.0f, 4.0f), []() { ShowWorldChatColorPicker(1); });
  worldChatYouTubeColorButton = CreateQuestUIButton(container->get_transform(),
      "YOUTUBE", "PracticeButton", UnityEngine::Vector2(16.0f, -21.5f),
      UnityEngine::Vector2(15.0f, 4.0f), []() { ShowWorldChatColorPicker(2); });
  TintWorldChatColorButton(worldChatTwitchColorButton, worldChatSettings.twitchColor);
  TintWorldChatColorButton(worldChatTikTokColorButton, worldChatSettings.tiktokColor);
  TintWorldChatColorButton(worldChatYouTubeColorButton, worldChatSettings.youtubeColor);
  CreateQuestUIButton(container, "NAME COLORS  /  NEUTRAL ↔ CHATTER", "PracticeButton",
      UnityEngine::Vector2(0.0f, -27.5f), UnityEngine::Vector2(48.0f, 3.4f),
      []() {
        worldChatSettings.nameColorMode = worldChatSettings.nameColorMode == 0 ? 1 : 0;
        SaveWorldChatSettings();
        worldChatNextPoll = 0.0f;
      });
}

static UnityEngine::Events::UnityAction* deferredQuestStartupAction = nullptr;
static uint32_t deferredQuestStartupActionHandle = 0;
static int deferredQuestStartupStableFrames = 0;
static bool deferredQuestStartupComplete = false;

// Scotland2 late_load can run before Unity has a live scene and XR camera.
// Delay persistent driver creation until Unity is actively rendering safely.
static void RunDeferredQuestStartup() {
  if (deferredQuestStartupComplete) return;
  try {
    if (!UnityEngine::Application::get_isPlaying()) return;
    if (UnityEngine::SceneManagement::SceneManager::get_sceneCount() <= 0) return;
    auto camera = UnityEngine::Camera::get_main();
    if (!camera || !camera->get_transform()) return;
    if (++deferredQuestStartupStableFrames < 4) return;
    pairingResumePending = true;
    StartQuestMenuRuntime();
    if (!worldBsrDriverObject) {
      // Keep the render callback registered and retry on the next frame.
      questMenuRuntimeStarted = false;
      deferredQuestStartupStableFrames = 0;
      return;
    }
    deferredQuestStartupComplete = true;
    auto* callback = deferredQuestStartupAction;
    deferredQuestStartupAction = nullptr;
    if (callback) UnityEngine::Application::remove_onBeforeRender(callback);
    if (deferredQuestStartupActionHandle) {
      il2cpp_functions::gchandle_free(deferredQuestStartupActionHandle);
      deferredQuestStartupActionHandle = 0;
    }
  } catch (...) {
    // Retry on a later render; never let initialization exceptions escape.
    deferredQuestStartupStableFrames = 0;
  }
}

static void ScheduleDeferredQuestStartup() {
  if (deferredQuestStartupAction || deferredQuestStartupComplete) return;
  try {
    deferredQuestStartupAction =
        custom_types::MakeDelegate<UnityEngine::Events::UnityAction*>(
            std::function<void()>([]() { RunDeferredQuestStartup(); }));
    if (deferredQuestStartupAction) {
      deferredQuestStartupActionHandle = il2cpp_functions::gchandle_new(
          reinterpret_cast<Il2CppObject*>(deferredQuestStartupAction), false);
      if (deferredQuestStartupActionHandle)
        UnityEngine::Application::add_onBeforeRender(deferredQuestStartupAction);
      else
        deferredQuestStartupAction = nullptr;
    }
  } catch (...) {
    deferredQuestStartupAction = nullptr;
  }
}
MOD_EXTERN_FUNC void late_load() noexcept {
  (void)custom_types::DelegateWrapperStatic<void>::__registration_instance_DelegateWrapperStatic.name();
  custom_types::Register::AutoRegister();
  BSML::Init();
  BSML::LateInit();
  BSML::Register::RegisterMainMenuViewControllerMethod("RiftPulse", "RiftPulse", "Connect Quest to RiftPulse", BuildRiftPulseMenu);
  // Wait for a live Unity scene and XR camera before creating the persistent driver.
  ScheduleDeferredQuestStartup();
}
