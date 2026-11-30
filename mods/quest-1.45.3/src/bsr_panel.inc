#include "UnityEngine/SceneManagement/Scene.hpp"
#include "UnityEngine/SceneManagement/SceneManager.hpp"

// RiftPulse Quest standalone BSR queue and importer.
struct BsrQueueRequest {
  std::string id;
  std::string key;
  std::string song;
  std::string requester;
  std::string provider;
  std::string status;
  std::string createdAt;
  bool alreadyInstalled = false;
};

struct BsrInstallResult {
  bool success = false;
  std::string installedPath;
  std::string error;
};
static std::future<BsrInstallResult> pendingBsrInstallTask;
static bool pendingBsrInstallTaskActive = false;
static BsrQueueRequest pendingBsrInstallRequest;

static void RefreshBsrQueuePanel();
static void ApproveBsrPanelRequest();
static void RejectBsrPanelRequest();
static void HandleAlreadyInstalledBsrRequest(const BsrQueueRequest& item);
static void BeginBsrLibraryRefresh(const BsrQueueRequest& item);
static void PollBsrLibraryRefresh();
static SongCore::SongLoader::CustomBeatmapLevel* FindInstalledBsrSong(const std::string& key, const std::string& songName);
static BSML::FloatingScreen* worldBsrPanel = nullptr;
static TMPro::TextMeshProUGUI* worldBsrHeader = nullptr;
static TMPro::TextMeshProUGUI* worldBsrDetail = nullptr;
static TMPro::TextMeshProUGUI* worldBsrStatus = nullptr;
static TMPro::TextMeshProUGUI* worldBsrHandleLabel = nullptr;
static UnityEngine::RectTransform* worldBsrSurfaceRect = nullptr;
static UnityEngine::RectTransform* worldBsrRoot = nullptr;
static UnityEngine::UI::Button* worldBsrRefresh = nullptr;
static UnityEngine::UI::Button* worldBsrPrevious = nullptr;
static UnityEngine::UI::Button* worldBsrNext = nullptr;
static UnityEngine::UI::Button* worldBsrYes = nullptr;
static UnityEngine::UI::Button* worldBsrNo = nullptr;
static UnityEngine::UI::Button* worldBsrQueueTab = nullptr;
static UnityEngine::UI::Button* worldBsrHistoryTab = nullptr;
static std::vector<UnityEngine::UI::Button*> worldBsrRows;
static std::vector<BsrQueueRequest> worldBsrRequests;
static std::vector<BsrQueueRequest> worldBsrHistoryRequests;
static bool worldBsrShowingHistory = false;
static int worldBsrSelectedIndex = -1;
static int worldBsrPage = 0;
static float worldBsrNextPoll = 0.0f;
static float worldBsrActionStartedAt = 0.0f;
static float worldBsrNextPlacementSave = 0.0f;
static bool worldBsrPollInFlight = false;
static bool worldBsrActionInFlight = false;
static bool worldBsrPanelRequested = false;
static UnityEngine::GameObject* worldBsrDriverObject = nullptr;
static std::shared_future<void> pendingBsrSongRefresh;
static bool pendingBsrLibraryRefresh = false;
static BsrQueueRequest pendingBsrLibraryRequest;
static float pendingBsrLibraryRefreshStartedAt = 0.0f;
static bool pendingBsrLibraryWarningShown = false;
static SongCore::SongLoader::CustomLevelPack* worldBsrRequestsPack = nullptr;
static std::vector<SongCore::SongLoader::CustomBeatmapLevel*> worldBsrPlaylistLevels;
static std::vector<BsrQueueRequest> worldBsrPlaylistRequests;
static bool worldBsrPlaylistPackCreated = false;
static std::vector<SongCore::SongLoader::CustomBeatmapLevel*> cachedBsrInstalledLevels;
static float cachedBsrInstalledLevelsAt = -1000.0f;
static bool cachedBsrInstalledLevelsInitialized = false;
static std::string worldBsrAutoHandlingId;
static std::vector<std::string> worldBsrAutoHandledIds;

struct BsrPanelPose {
  float x = 0.0f;
  float y = 1.1f;
  float z = 2.25f;
  UnityEngine::Quaternion rotationOffset = UnityEngine::Quaternion(0.0f, 0.0f, 0.0f, 1.0f);
  bool hasRotationOffset = false;
  float width = 142.0f;
  float height = 86.0f;
  UnityEngine::Vector3 rotationEuler = UnityEngine::Vector3(0.0f, 180.0f, 0.0f);
};
static BsrPanelPose worldBsrPose;
static bool worldBsrActiveGameplayProfile = false;
static bool worldBsrProfileInitialized = false;
static UnityEngine::Vector3 worldBsrLastSavedPosition;
static UnityEngine::Quaternion worldBsrLastSavedRotation = UnityEngine::Quaternion(0.0f, 0.0f, 0.0f, 1.0f);
static bool worldBsrHasSavedPose = false;
static bool worldBsrPoseMigratedFromV7 = false;
static bool worldBsrPoseMigratedFromV6 = false;
static bool worldBsrPoseMigratedFromV5 = false;

static std::string BsrPanelPosePath() {
  const auto name = worldBsrActiveGameplayProfile
      ? "riftpulse-bsr-panel-pose-game-v8.dat"
      : "riftpulse-bsr-panel-pose-menu-v8.dat";
  const auto path = RiftPulseDataFile(name);
  std::ifstream current(path, std::ios::binary);
  if (!current.good()) {
    current.close();
    const auto legacyV7Name = worldBsrActiveGameplayProfile
        ? "riftpulse-bsr-panel-pose-game-v7.dat"
        : "riftpulse-bsr-panel-pose-menu-v7.dat";
    const auto legacyV7 = RiftPulseDataFile(legacyV7Name);
    std::ifstream previousV7(legacyV7, std::ios::binary);
    if (previousV7.good()) {
      previousV7.close();
      if (rename(legacyV7.c_str(), path.c_str()) == 0)
        worldBsrPoseMigratedFromV7 = true;
    } else {
      const auto legacyV6Name = worldBsrActiveGameplayProfile
          ? "riftpulse-bsr-panel-pose-game-v6.dat"
          : "riftpulse-bsr-panel-pose-menu-v6.dat";
      const auto legacyV6 = RiftPulseDataFile(legacyV6Name);
      std::ifstream previousV6(legacyV6, std::ios::binary);
      if (previousV6.good()) {
        previousV6.close();
        if (rename(legacyV6.c_str(), path.c_str()) == 0)
          worldBsrPoseMigratedFromV6 = true;
      } else if (!worldBsrActiveGameplayProfile) {
        const auto legacyV5 = RiftPulseDataFile("riftpulse-bsr-panel-pose-v5.dat");
        std::ifstream previousV5(legacyV5, std::ios::binary);
        if (previousV5.good()) {
          previousV5.close();
          if (rename(legacyV5.c_str(), path.c_str()) == 0)
            worldBsrPoseMigratedFromV5 = true;
        }
      }
    }
  }
  return path;
}
static void WriteBsrPanelPoseToDisk() {
  const auto path = BsrPanelPosePath();
  if (path.empty()) return;
  const auto temporaryPath = path + ".tmp";
  {
    std::ofstream output(temporaryPath, std::ios::binary | std::ios::trunc);
    if (!output) return;
    output << worldBsrPose.x << " " << worldBsrPose.y << " " << worldBsrPose.z << " "
        << worldBsrPose.rotationOffset.x << " " << worldBsrPose.rotationOffset.y << " "
        << worldBsrPose.rotationOffset.z << " " << worldBsrPose.rotationOffset.w << " "
        << (worldBsrPose.hasRotationOffset ? 1 : 0) << " "
        << worldBsrPose.width << " " << worldBsrPose.height << " "
        << worldBsrPose.rotationEuler.x << " " << worldBsrPose.rotationEuler.y << " "
        << worldBsrPose.rotationEuler.z << std::endl;
    output.flush();
    if (!output.good()) { unlink(temporaryPath.c_str()); return; }
  }
  chmod(temporaryPath.c_str(), S_IRUSR | S_IWUSR);
  if (rename(temporaryPath.c_str(), path.c_str()) == 0)
    chmod(path.c_str(), S_IRUSR | S_IWUSR);
  else unlink(temporaryPath.c_str());
}

static void LoadBsrPanelPose() {
  const auto path = BsrPanelPosePath();
  if (path.empty()) return;
  std::ifstream input(path);
  float x = 0.0f, y = 1.1f, z = 2.25f;
  float qx = 0.0f, qy = 0.0f, qz = 0.0f, qw = 1.0f;
  int hasRotation = 0;
  float width = 142.0f;
  float height = 86.0f;
  if (!(input >> x >> y >> z >> qx >> qy >> qz >> qw >> hasRotation)) return;
  if (!(input >> width >> height)) { width = 142.0f; height = 86.0f; }
  float rotationX = 0.0f, rotationY = 180.0f, rotationZ = 0.0f;
  const bool hasEulerSettings = static_cast<bool>(input >> rotationX >> rotationY >> rotationZ);
  worldBsrPose.rotationEuler = UnityEngine::Vector3(
      std::clamp(rotationX, -180.0f, 180.0f),
      std::clamp(rotationY, 0.0f, 360.0f),
      std::clamp(rotationZ, -180.0f, 180.0f));
  worldBsrPose.x = std::clamp(x, -5.0f, 5.0f);
  worldBsrPose.y = std::clamp(y, -4.0f, 4.0f);
  worldBsrPose.z = std::clamp(z, 0.3f, 8.0f);
  worldBsrPose.rotationOffset = UnityEngine::Quaternion(qx, qy, qz, qw);
  worldBsrPose.hasRotationOffset = hasRotation != 0;
  // Older v5 files stored drag offsets relative to camera yaw alone.
  // Convert those offsets to the 180-degree front-facing base frame.
  if (!hasEulerSettings && worldBsrPose.hasRotationOffset) {
    const auto oldFacingCorrection = UnityEngine::Quaternion::Euler(0.0f, 180.0f, 0.0f);
    worldBsrPose.rotationOffset = UnityEngine::Quaternion::op_Multiply(
        UnityEngine::Quaternion::Inverse(oldFacingCorrection), worldBsrPose.rotationOffset);
  }

  const bool migratedPose = worldBsrPoseMigratedFromV7 ||
      worldBsrPoseMigratedFromV6 || worldBsrPoseMigratedFromV5;
  const bool identityRotationOffset =
      std::abs(qx) < 0.001f && std::abs(qy) < 0.001f &&
      std::abs(qz) < 0.001f && std::abs(std::abs(qw) - 1.0f) < 0.001f;
  const bool oldBackwardsBaseYaw =
      std::abs(worldBsrPose.rotationEuler.y) < 0.5f ||
      std::abs(worldBsrPose.rotationEuler.y - 360.0f) < 0.5f;
  if ((worldBsrPoseMigratedFromV7 || worldBsrPoseMigratedFromV6) &&
      oldBackwardsBaseYaw &&
      (!worldBsrPose.hasRotationOffset || identityRotationOffset)) {
    worldBsrPose.rotationEuler.y = 180.0f;
    worldBsrPose.rotationOffset = UnityEngine::Quaternion(0.0f, 0.0f, 0.0f, 1.0f);
    worldBsrPose.hasRotationOffset = false;
  }
  worldBsrPose.width = std::clamp(width, 60.0f, 240.0f);
  worldBsrPose.height = std::clamp(height, 40.0f, 180.0f);
  worldBsrPoseMigratedFromV7 = false;
  worldBsrPoseMigratedFromV6 = false;
  worldBsrPoseMigratedFromV5 = false;
  if (migratedPose) WriteBsrPanelPoseToDisk();
  if (std::abs(worldBsrPose.x) < 0.0001f &&
      std::abs(worldBsrPose.y - 0.4f) < 0.0001f &&
      std::abs(worldBsrPose.z - 2.15f) < 0.0001f) {
    worldBsrPose.y = 1.1f;
    worldBsrPose.z = 2.25f;
    worldBsrPose.hasRotationOffset = false;
    WriteBsrPanelPoseToDisk();
  }
}

static bool IsBsrGameplayScene() {
  try {
    const auto activeScene = UnityEngine::SceneManagement::SceneManager::GetActiveScene();
    const auto name = static_cast<std::string>(
        UnityEngine::SceneManagement::Scene::GetNameInternal(activeScene.m_Handle));
    return name.find("GameCore") != std::string::npos ||
           name.find("Gameplay") != std::string::npos;
  } catch (...) { return false; }
}

static void SwitchBsrPlacementProfileIfNeeded() {
  const bool gameplay = IsBsrGameplayScene();
  if (!worldBsrProfileInitialized) {
    worldBsrActiveGameplayProfile = gameplay;
    worldBsrProfileInitialized = true;
    return;
  }
  if (gameplay == worldBsrActiveGameplayProfile) return;

  // Capture the live screen into the old profile before changing the path.
  if (worldBsrPanel && worldBsrPanel->get_transform()) {
    const auto position = worldBsrPanel->get_ScreenPosition();
    const auto rotation = worldBsrPanel->get_ScreenRotation();
    auto camera = UnityEngine::Camera::get_main();
    if (camera && camera->get_transform()) {
      auto transform = camera->get_transform();
      const auto origin = WorldChatAnchorPosition(transform);
      const auto right = WorldChatHorizontalRight(transform);
      const auto forward = WorldChatHorizontalForward(transform);
      worldBsrPose.x = std::clamp((position.x-origin.x)*right.x+(position.z-origin.z)*right.z,-5.0f,5.0f);
      worldBsrPose.y = std::clamp(position.y-origin.y,-4.0f,4.0f);
      worldBsrPose.z = std::clamp((position.x-origin.x)*forward.x+(position.z-origin.z)*forward.z,0.3f,8.0f);
      const auto base = UnityEngine::Quaternion::op_Multiply(
          WorldChatHorizontalCameraRotation(transform), UnityEngine::Quaternion::Euler(worldBsrPose.rotationEuler));
      worldBsrPose.rotationOffset = UnityEngine::Quaternion::op_Multiply(
          UnityEngine::Quaternion::Inverse(base), rotation);
      worldBsrPose.hasRotationOffset = true;
    }
  }
  WriteBsrPanelPoseToDisk();
  worldBsrActiveGameplayProfile = gameplay;
  worldBsrPose = BsrPanelPose{};
  LoadBsrPanelPose();
  if (worldBsrPanel && worldBsrPanel->get_gameObject())
    UnityEngine::Object::Destroy(worldBsrPanel->get_gameObject());
  worldBsrPanel = nullptr;
  worldBsrHeader = nullptr;
  worldBsrDetail = nullptr;
  worldBsrStatus = nullptr;
  worldBsrRoot = nullptr;
  worldBsrSurfaceRect = nullptr;
  worldBsrRows.clear();
  worldBsrHasSavedPose = false;
  worldBsrNextPoll = 0.0f;
}

static void SaveBsrPanelPose() {
  SwitchBsrPlacementProfileIfNeeded();
  if (!worldBsrPanel) { WriteBsrPanelPoseToDisk(); return; }
  const auto position = worldBsrPanel->get_ScreenPosition();
  const auto rotation = worldBsrPanel->get_ScreenRotation();
  if (!worldBsrHasSavedPose) {
    worldBsrLastSavedPosition = position;
    worldBsrLastSavedRotation = rotation;
    worldBsrHasSavedPose = true;
    return;
  }
  const float dx = position.x - worldBsrLastSavedPosition.x;
  const float dy = position.y - worldBsrLastSavedPosition.y;
  const float dz = position.z - worldBsrLastSavedPosition.z;
  const bool positionChanged = (dx * dx + dy * dy + dz * dz) >= 0.000025f;
  float dot = rotation.x * worldBsrLastSavedRotation.x +
      rotation.y * worldBsrLastSavedRotation.y +
      rotation.z * worldBsrLastSavedRotation.z +
      rotation.w * worldBsrLastSavedRotation.w;
  if (dot < 0.0f) dot = -dot;
  const bool rotationChanged = (1.0f - dot) >= 0.00002f;
  if (!positionChanged && !rotationChanged) return;
  const float now = UnityEngine::Time::get_realtimeSinceStartup();
  if (now < worldBsrNextPlacementSave) return;
  auto camera = UnityEngine::Camera::get_main();
  if (!camera || !camera->get_transform()) return;
  auto cameraTransform = camera->get_transform();
  const auto cameraPosition = WorldChatAnchorPosition(cameraTransform);
  const auto right = WorldChatHorizontalRight(cameraTransform);
  const auto forward = WorldChatHorizontalForward(cameraTransform);
  worldBsrPose.x = std::clamp((position.x - cameraPosition.x) * right.x +
      (position.z - cameraPosition.z) * right.z, -5.0f, 5.0f);
  worldBsrPose.y = std::clamp(position.y - cameraPosition.y, -4.0f, 4.0f);
  worldBsrPose.z = std::clamp((position.x - cameraPosition.x) * forward.x +
      (position.z - cameraPosition.z) * forward.z, 0.3f, 8.0f);
  const auto configuredRotation = UnityEngine::Quaternion::Euler(worldBsrPose.rotationEuler);
  const auto baseRotation = UnityEngine::Quaternion::op_Multiply(
      WorldChatHorizontalCameraRotation(cameraTransform), configuredRotation);
  worldBsrPose.rotationOffset = UnityEngine::Quaternion::op_Multiply(
      UnityEngine::Quaternion::Inverse(baseRotation), rotation);
  worldBsrPose.hasRotationOffset = true;
  const auto path = BsrPanelPosePath();
  const auto temporaryPath = path + ".tmp";
  {
    std::ofstream output(temporaryPath, std::ios::binary | std::ios::trunc);
    if (output) {
      output << worldBsrPose.x << " " << worldBsrPose.y << " " << worldBsrPose.z << " "
          << worldBsrPose.rotationOffset.x << " " << worldBsrPose.rotationOffset.y << " "
          << worldBsrPose.rotationOffset.z << " " << worldBsrPose.rotationOffset.w << " "
          << (worldBsrPose.hasRotationOffset ? 1 : 0) << " "
          << worldBsrPose.width << " " << worldBsrPose.height << " "
          << worldBsrPose.rotationEuler.x << " " << worldBsrPose.rotationEuler.y << " "
          << worldBsrPose.rotationEuler.z << std::endl;
      output.flush();
      if (output.good()) {
        chmod(temporaryPath.c_str(), S_IRUSR | S_IWUSR);
        if (rename(temporaryPath.c_str(), path.c_str()) == 0)
          chmod(path.c_str(), S_IRUSR | S_IWUSR);
        else unlink(temporaryPath.c_str());
      }
    }
  }
  worldBsrLastSavedPosition = position;
  worldBsrLastSavedRotation = rotation;
  worldBsrHasSavedPose = true;
  worldBsrNextPlacementSave = now + 0.25f;
}

static void SetBsrPanelStatus(const std::string& value) {
  if (!worldBsrStatus) return;
  std::string compact = value;
  compact.erase(std::remove_if(compact.begin(), compact.end(),
      [](unsigned char ch) { return ch == '\r' || ch == '\n'; }), compact.end());
  if (compact.size() > 110) compact = compact.substr(0, 107) + "...";
  worldBsrStatus->set_text(StringW(compact));
}

static float BsrPanelTextScale() {
  const float scaleX = worldBsrPose.width / 142.0f;
  const float scaleY = worldBsrPose.height / 86.0f;
  return std::clamp(1.0f / std::min(scaleX, scaleY), 1.0f, 1.65f);
}

static TMPro::TextMeshProUGUI* CreateBsrPanelText(
    UnityEngine::RectTransform* parent, const std::string& name, const std::string& text,
    float fontSize, UnityEngine::Vector2 position, UnityEngine::Vector2 size,
    TMPro::TextAlignmentOptions alignment = TMPro::TextAlignmentOptions::Left) {
  if (!parent) return nullptr;
  ArrayW<System::Type*> componentTypes{
      static_cast<System::Type*>(i2c::cs_type_of<UnityEngine::RectTransform*>()),
      static_cast<System::Type*>(i2c::cs_type_of<TMPro::TextMeshProUGUI*>())
  };
  auto* object = UnityEngine::GameObject::New_ctor(StringW(name), componentTypes);
  if (!object) return nullptr;
  auto* rect = object->GetComponent<UnityEngine::RectTransform*>();
  auto* label = object->GetComponent<TMPro::TextMeshProUGUI*>();
  if (!rect || !label) {
    UnityEngine::Object::Destroy(object);
    return nullptr;
  }
  rect->SetParent(parent, false);
  rect->set_anchorMin(UnityEngine::Vector2(0.5f, 0.5f));
  rect->set_anchorMax(UnityEngine::Vector2(0.5f, 0.5f));
  rect->set_pivot(UnityEngine::Vector2(0.5f, 0.5f));
  rect->set_anchoredPosition(position);
  rect->set_sizeDelta(size);
  auto* font = ResolveWorldChatFont();
  if (font) label->set_font(font);
  label->set_enabled(true);
  label->set_text(StringW(text));
  label->set_fontStyle(TMPro::FontStyles::Bold);
  label->set_fontSize(fontSize * BsrPanelTextScale());
  label->set_enableWordWrapping(true);
  label->set_alignment(alignment);
  label->set_richText(true);
  label->set_raycastTarget(false);
  label->set_color(UnityEngine::Color(0.92f, 0.95f, 1.0f, 1.0f));
  object->SetActive(true);
  return label;
}

static void SetBsrPanelButtonTint(
    UnityEngine::UI::Button* button, UnityEngine::Color tint) {
  if (!button) return;
  // Set both the ordinary graphic tint and HMUI's vertex gradient endpoints.
  // PracticeButton's ImageView uses color0/color1 when drawing its mesh.
  auto* hmImage = button->GetComponent<HMUI::ImageView*>();
  if (hmImage) {
    hmImage->set_useScriptableObjectColors(false);
    hmImage->set_gradient(false);
    hmImage->set_color(tint);
    hmImage->set_color0(tint);
    hmImage->set_color1(tint);
  }
  auto* background = button->GetComponent<UnityEngine::UI::Image*>();
  if (background) {
    background->set_color(tint);
    background->set_raycastTarget(true);
  }
}

static UnityEngine::UI::Button* CreateBsrPanelButton(
    UnityEngine::Transform* parent, const std::string& text,
    UnityEngine::Vector2 position, UnityEngine::Vector2 size,
    std::function<void()> onClick) {
  if (!parent) return nullptr;
  auto* button = BSML::Lite::CreateUIButton(parent, StringW(text), "PracticeButton",
      position, size, std::move(onClick));
  if (button) {
    // BSML's prefab inherits its own anchor settings. Normalize the root so
    // every queue row and action button is centered on the floating panel,
    // rather than inheriting a corner-aligned transform from the menu canvas.
    auto* rect = button->GetComponent<UnityEngine::RectTransform*>();
    if (rect) {
      const auto center = UnityEngine::Vector2(0.5f, 0.5f);
      rect->set_anchorMin(center);
      rect->set_anchorMax(center);
      rect->set_pivot(center);
      rect->set_anchoredPosition(position);
      rect->set_sizeDelta(size);
    }
    button->set_transition(UnityEngine::UI::Selectable_Transition::None);
    SetBsrPanelButtonTint(button, UnityEngine::Color(0.035f, 0.065f, 0.12f, 1.0f));
    BSML::Lite::ToggleButtonWordWrapping(button, false);
    BSML::Lite::SetButtonTextSize(button, 3.2f * BsrPanelTextScale());
    auto* label = button->GetComponentInChildren<HMUI::CurvedTextMeshPro*>();
    if (label) {
      label->set_alignment(TMPro::TextAlignmentOptions::Center);
      auto* labelRect = label->GetComponent<UnityEngine::RectTransform*>();
      if (labelRect) {
        labelRect->set_anchorMin(UnityEngine::Vector2(0.0f, 0.0f));
        labelRect->set_anchorMax(UnityEngine::Vector2(1.0f, 1.0f));
        labelRect->set_pivot(UnityEngine::Vector2(0.5f, 0.5f));
        labelRect->set_offsetMin(UnityEngine::Vector2(1.0f, 0.0f));
        labelRect->set_offsetMax(UnityEngine::Vector2(-1.0f, 0.0f));
      }
    }
  }
  return button;
}

static void SetBsrPanelActionsEnabled(bool enabled) {
  if (worldBsrYes) worldBsrYes->set_interactable(enabled);
  if (worldBsrNo) worldBsrNo->set_interactable(enabled);
}

static void ApplyBsrPanelHandleStyle() {
  if (!worldBsrPanel) return;
  worldBsrPanel->set_ShowHandle(true);
  worldBsrPanel->set_HighlightHandle(true);
  worldBsrPanel->set_HandleSide(BSML::Side::Bottom);
  // BSML 0.6.5 exposes UpdateHandle separately from set_HandleSide. Force
  // the native pointer/drag target to rebuild after changing its side.
  worldBsrPanel->UpdateHandle();

  // Keep BSML's own grab object and collider. Explicitly activate and place it
  // at the bottom edge; never replace its collider with a custom BoxCollider.
  auto* handle = worldBsrPanel->handle;
  if (handle) {
    handle->SetActive(true);
    auto handleTransform = handle->get_transform();
    if (handleTransform) {
      handleTransform->set_localPosition(
          UnityEngine::Vector3(0.0f, -worldBsrPose.height * 0.5f + 2.2f, 0.0f));
      handleTransform->set_localRotation(UnityEngine::Quaternion::get_identity());
      handleTransform->set_localScale(UnityEngine::Vector3(1.0f, 1.0f, 1.0f));
    }
    auto* nativeRenderer = handle->GetComponent<UnityEngine::MeshRenderer*>();
    if (nativeRenderer) nativeRenderer->set_enabled(true);
  }
  if (worldBsrHandleLabel) {
    auto* rect = worldBsrHandleLabel->GetComponent<UnityEngine::RectTransform*>();
    if (rect) {
      rect->set_anchoredPosition(UnityEngine::Vector2(0.0f, -worldBsrPose.height * 0.5f + 5.2f));
      rect->set_sizeDelta(UnityEngine::Vector2(std::min(42.0f, worldBsrPose.width * 0.45f), 3.0f));
    }
  }
}

static std::string BsrEscapeRichText(std::string value, size_t maxLength) {
  if (value.size() > maxLength) value.resize(maxLength);
  std::string safe;
  safe.reserve(value.size() + 8);
  for (char ch : value) {
    if (ch == '<') safe += "&lt;";
    else if (ch == '>') safe += "&gt;";
    else if (ch == '&') safe += "&amp;";
    else if (ch == '\r' || ch == '\n') safe.push_back(' ');
    else if (static_cast<unsigned char>(ch) >= 0x20) safe.push_back(ch);
  }
  return safe;
}

static std::string BsrLower(std::string value) {
  std::transform(value.begin(), value.end(), value.begin(),
      [](unsigned char ch) { return static_cast<char>(std::tolower(ch)); });
  return value;
}

static std::string BsrNormalizeSongName(const std::string& value) {
  std::string normalized;
  normalized.reserve(value.size());
  bool previousSpace = true;
  for (unsigned char ch : value) {
    if (std::isalnum(ch)) {
      normalized.push_back(static_cast<char>(std::tolower(ch)));
      previousSpace = false;
    } else if (!previousSpace && ch < 0x80) {
      normalized.push_back(' ');
      previousSpace = true;
    }
  }
  while (!normalized.empty() && normalized.back() == ' ') normalized.pop_back();
  return normalized;
}

static SongCore::SongLoader::CustomBeatmapLevel* FindInstalledBsrSong(const std::string& key, const std::string& songName) {
  if (key.empty() && songName.empty()) return nullptr;
  try {
    if (!SongCore::API::Loading::AreSongsLoaded() ||
        SongCore::API::Loading::AreSongsRefreshing())
      return nullptr;

    const std::string wantedKey = BsrLower(key);
    const std::string wantedSong = BsrNormalizeSongName(songName);
    SongCore::SongLoader::CustomBeatmapLevel* titleMatch = nullptr;
    size_t titleMatchCount = 0;

    // SongCore's loaded-level list is shared across the whole queue. Cache it
    // briefly so a 50-request queue doesn't enumerate the entire installed
    // library 50 times every refresh. A short TTL naturally picks up a recent
    // SongCore refresh after a completed import.
    const float now = UnityEngine::Time::get_realtimeSinceStartup();
    if (!cachedBsrInstalledLevelsInitialized || now < cachedBsrInstalledLevelsAt ||
        now - cachedBsrInstalledLevelsAt > 2.5f) {
      cachedBsrInstalledLevels.clear();
      auto loadedLevels = SongCore::API::Loading::GetAllLevels();
      for (auto* loadedLevel : loadedLevels)
        if (loadedLevel) cachedBsrInstalledLevels.push_back(loadedLevel);
      cachedBsrInstalledLevelsAt = now;
      cachedBsrInstalledLevelsInitialized = true;
    }

    // RiftPulse installs archives in "<BeatSaver key> (<song name>)" folders.
    // The BeatSaver key is not SongCore's SHA-1 hash, so inspect loaded paths.
    for (auto* level : cachedBsrInstalledLevels) {
      if (!level) continue;
      const std::string customPath(level->get_customLevelPath());
      const auto slash = customPath.find_last_of("/\\");
      const std::string folder = BsrLower(
          slash == std::string::npos ? customPath : customPath.substr(slash + 1));
      if (!wantedKey.empty()) {
        size_t keyPosition = folder.find(wantedKey);
        while (keyPosition != std::string::npos) {
          const bool leftBound = keyPosition == 0 ||
              !std::isalnum(static_cast<unsigned char>(folder[keyPosition - 1]));
          const size_t afterKey = keyPosition + wantedKey.size();
          const bool rightBound = afterKey == folder.size() ||
              !std::isalnum(static_cast<unsigned char>(folder[afterKey]));
          if (leftBound && rightBound) return level;
          keyPosition = folder.find(wantedKey, keyPosition + 1);
        }
      }
      if (!wantedSong.empty() &&
          BsrNormalizeSongName(static_cast<std::string>(level->songName)) == wantedSong) {
        titleMatch = level;
        ++titleMatchCount;
      }
    }
    return titleMatchCount == 1 ? titleMatch : nullptr;
  } catch (...) {
    return nullptr;
  }
}


static bool EnsureBsrRequestsPack(bool recreate) {
  if (!SongCore::API::Loading::AreSongsLoaded() ||
      SongCore::API::Loading::AreSongsRefreshing())
    return false;
  auto* repository = SongCore::API::Loading::GetCustomBeatmapLevelsRepository();
  if (!repository) return false;

  if (recreate || !worldBsrPlaylistPackCreated || !worldBsrRequestsPack) {
    std::vector<GlobalNamespace::BeatmapLevelPack*> oldPacks;
    for (auto* pack : repository->GetBeatmapLevelPacks()) {
      if (!pack) continue;
      if (static_cast<std::string>(pack->packID) == "riftpulse_requests")
        oldPacks.push_back(pack);
    }
    for (auto* pack : oldPacks) repository->RemoveLevelPack(pack);

    worldBsrRequestsPack = SongCore::SongLoader::CustomLevelPack::New(
        "riftpulse_requests", "RiftPulse Requests", nullptr);
    if (!worldBsrRequestsPack) {
      worldBsrPlaylistPackCreated = false;
      return false;
    }
    worldBsrRequestsPack->SetLevels(
        std::span<SongCore::SongLoader::CustomBeatmapLevel* const>(
            worldBsrPlaylistLevels.data(), worldBsrPlaylistLevels.size()));
    repository->AddLevelPack(worldBsrRequestsPack);
    repository->FixBackingDictionaries();
    // SongCore's repository dictionaries alone do not refresh the
    // BeatmapLevelsModel used by the visible Solo/Custom Levels browser.
    // Refresh the pack model after registering the runtime collection.
    SongCore::API::Loading::RefreshLevelPacks();
    worldBsrPlaylistPackCreated = true;
  }
  return true;
}

static void SetBsrRequestsPlaylistLevels(
    const std::vector<SongCore::SongLoader::CustomBeatmapLevel*>& levels) {
  if (!EnsureBsrRequestsPack(false)) return;
  worldBsrPlaylistLevels = levels;
  worldBsrRequestsPack->SetLevels(
      std::span<SongCore::SongLoader::CustomBeatmapLevel* const>(
          worldBsrPlaylistLevels.data(), worldBsrPlaylistLevels.size()));
  if (auto* repository = SongCore::API::Loading::GetCustomBeatmapLevelsRepository())
    repository->FixBackingDictionaries();
  // Make the updated runtime pack visible immediately without requiring
  // the player to manually refresh Beat Saber's song browser.
  SongCore::API::Loading::RefreshLevelPacks();
}

// This collection exists only in memory for the current Beat Saber session.
// Song files remain in the normal Custom Levels library; only this ordered
// request list is cleared when the game process exits.
static void RefreshBsrRequestsPlaylistLevels() {
  if (!EnsureBsrRequestsPack(false)) return;
  std::stable_sort(worldBsrPlaylistRequests.begin(), worldBsrPlaylistRequests.end(),
      [](const BsrQueueRequest& left, const BsrQueueRequest& right) {
        if (left.createdAt != right.createdAt) {
          if (left.createdAt.empty()) return false;
          if (right.createdAt.empty()) return true;
          return left.createdAt < right.createdAt;
        }
        return left.id < right.id;
      });

  std::vector<SongCore::SongLoader::CustomBeatmapLevel*> levels;
  std::vector<std::string> seenKeys;
  for (const auto& item : worldBsrPlaylistRequests) {
    const auto key = BsrLower(item.key);
    if (key.empty() ||
        std::find(seenKeys.begin(), seenKeys.end(), key) != seenKeys.end())
      continue;
    auto* level = FindInstalledBsrSong(item.key, item.song);
    if (!level) continue;
    seenKeys.push_back(key);
    levels.push_back(level);
  }
  SetBsrRequestsPlaylistLevels(levels);
}

static bool AddBsrRequestToPlaylist(const BsrQueueRequest& item) {
  if (item.id.empty() || item.key.empty()) return false;
  // Retain the request in this session even when SongCore is still rebuilding
  // its index. The panel driver retries resolution until the entry is present.
  const auto existing = std::find_if(worldBsrPlaylistRequests.begin(),
      worldBsrPlaylistRequests.end(), [&item](const BsrQueueRequest& saved) {
        return saved.id == item.id;
      });
  if (existing == worldBsrPlaylistRequests.end())
    worldBsrPlaylistRequests.push_back(item);
  else
    *existing = item;

  auto* expectedLevel = FindInstalledBsrSong(item.key, item.song);
  RefreshBsrRequestsPlaylistLevels();
  return expectedLevel &&
      std::find(worldBsrPlaylistLevels.begin(), worldBsrPlaylistLevels.end(), expectedLevel) !=
          worldBsrPlaylistLevels.end();
}

static bool WasBsrRequestAutoHandled(const std::string& requestId) {
  return std::find(worldBsrAutoHandledIds.begin(), worldBsrAutoHandledIds.end(), requestId) !=
      worldBsrAutoHandledIds.end();
}

static bool BsrRequestListsEqual(const std::vector<BsrQueueRequest>& left,
                                 const std::vector<BsrQueueRequest>& right) {
  if (left.size() != right.size()) return false;
  for (size_t i = 0; i < left.size(); ++i) {
    const auto& a = left[i];
    const auto& b = right[i];
    if (a.id != b.id || a.key != b.key || a.song != b.song ||
        a.requester != b.requester || a.provider != b.provider ||
        a.status != b.status || a.createdAt != b.createdAt ||
        a.alreadyInstalled != b.alreadyInstalled)
      return false;
  }
  return true;
}

static void RenderBsrQueuePanel() {
  if (!worldBsrPanel) return;
  for (auto* button : worldBsrRows) {
    if (button && button->get_gameObject()) UnityEngine::Object::Destroy(button->get_gameObject());
  }
  worldBsrRows.clear();

  auto& visibleRequests = worldBsrShowingHistory ? worldBsrHistoryRequests : worldBsrRequests;
  const int pageSize = std::clamp(static_cast<int>((worldBsrPose.height - 44.0f) / 10.0f), 2, 4);
  const int maxPage = visibleRequests.empty() ? 0 :
      static_cast<int>((visibleRequests.size() - 1) / pageSize);
  worldBsrPage = std::clamp(worldBsrPage, 0, maxPage);
  const int start = worldBsrPage * pageSize;
  const int end = std::min(static_cast<int>(visibleRequests.size()), start + pageSize);
  if (worldBsrHeader) {
    worldBsrHeader->set_text(StringW(worldBsrShowingHistory
        ? "RIFTPULSE  /  RECENT SONGS   •   " + std::to_string(worldBsrHistoryRequests.size()) + " SAVED"
        : "RIFTPULSE  /  SONG REQUESTS   •   " + std::to_string(worldBsrRequests.size()) + " IN QUEUE"));
  }
  if (worldBsrQueueTab) SetBsrPanelButtonTint(worldBsrQueueTab, worldBsrShowingHistory
      ? UnityEngine::Color(0.035f, 0.065f, 0.12f, 1.0f) : UnityEngine::Color(0.18f, 0.13f, 0.34f, 1.0f));
  if (worldBsrHistoryTab) SetBsrPanelButtonTint(worldBsrHistoryTab, worldBsrShowingHistory
      ? UnityEngine::Color(0.18f, 0.13f, 0.34f, 1.0f) : UnityEngine::Color(0.035f, 0.065f, 0.12f, 1.0f));

  for (int index = start; index < end; ++index) {
    const auto& item = visibleRequests[static_cast<size_t>(index)];
    std::string song = item.song.empty() ? "BeatSaver " + item.key : item.song;
    if (song.size() > 34) song = song.substr(0, 31) + "...";
    const bool selected = index == worldBsrSelectedIndex;
    std::string stateLabel;
    if (worldBsrShowingHistory)
      stateLabel = item.status == "downloaded" ? "  /  DOWNLOADED"
          : item.status == "played" ? "  /  PLAYED"
          : item.status == "rejected" ? "  /  REMOVED" : "  /  FAILED";
    else
      stateLabel = item.alreadyInstalled ? "  /  INSTALLED"
          : (item.status == "playing" ? "  /  READY" : "");
    const std::string rowText = std::string(selected ? "▶  " : "♫  ") +
        std::to_string(index + 1) + "  " + song + stateLabel;
    auto* button = CreateBsrPanelButton(worldBsrRoot, rowText,
        UnityEngine::Vector2(0.0f, worldBsrPose.height * 0.235f - static_cast<float>(index - start) * worldBsrPose.height * 0.11f),
        UnityEngine::Vector2(worldBsrPose.width * 0.90f, worldBsrPose.height * 0.09f),
        [index]() {
          const auto& list = worldBsrShowingHistory ? worldBsrHistoryRequests : worldBsrRequests;
          if (index < 0 || index >= static_cast<int>(list.size())) return;
          worldBsrSelectedIndex = index;
          worldBsrPage = index / std::clamp(static_cast<int>((worldBsrPose.height - 44.0f) / 10.0f), 2, 4);
          RenderBsrQueuePanel();
        });
    if (button) {
      SetBsrPanelButtonTint(button, selected
          ? UnityEngine::Color(0.18f, 0.13f, 0.34f, 1.0f)
          : UnityEngine::Color(0.035f, 0.065f, 0.12f, 1.0f));
      worldBsrRows.push_back(button);
    }
  }

  if (visibleRequests.empty()) {
    if (worldBsrDetail) worldBsrDetail->set_text(StringW(worldBsrShowingHistory
        ? "♫  NO SONG HISTORY YET\n\nApproved downloads and completed songs will appear here."
        : "♫  NO REQUESTS YET\n\nRequests from Twitch, YouTube, and TikTok appear here as viewers use your BSR command."));
    SetBsrPanelActionsEnabled(false);
  } else {
    if (worldBsrSelectedIndex < 0 || worldBsrSelectedIndex >= static_cast<int>(visibleRequests.size()))
      worldBsrSelectedIndex = start;
    const auto& selected = visibleRequests[static_cast<size_t>(worldBsrSelectedIndex)];
    if (worldBsrDetail) {
      std::string detail = "<b>" + BsrEscapeRichText(
          selected.song.empty() ? ("BeatSaver " + selected.key) : selected.song, 54) + "</b>";
      detail += "\nREQUESTED BY  " + BsrEscapeRichText(selected.requester, 22);
      detail += "\nPLATFORM  " + BsrEscapeRichText(selected.provider, 12) +
          "   •   MAP KEY  " + BsrEscapeRichText(selected.key, 10);
      if (worldBsrShowingHistory)
        detail += "\nSTATUS  " + std::string(selected.status == "downloaded" ? "DOWNLOADED"
            : selected.status == "played" ? "PLAYED"
            : selected.status == "rejected" ? "REMOVED" : "FAILED");
      else if (selected.alreadyInstalled)
        detail += "\nALREADY IN YOUR LIBRARY\nNO DOWNLOAD NEEDED\nPRESS MARK READY TO CLEAR THIS REQUEST";
      else if (selected.status == "playing")
        detail += "\nSTATUS  DOWNLOADED";
      else
        detail += "\nACTION  YES TO INSTALL  /  NO TO REMOVE";
      worldBsrDetail->set_text(StringW(detail));
    }
    if (worldBsrYes)
      BSML::Lite::SetButtonText(worldBsrYes,
          selected.alreadyInstalled ? "MARK READY" : "YES  /  DOWNLOAD");
    SetBsrPanelActionsEnabled(!worldBsrShowingHistory && !worldBsrActionInFlight &&
        selected.status != "playing");
  }

  if (worldBsrPrevious) worldBsrPrevious->set_interactable(worldBsrPage > 0);
  if (worldBsrNext) worldBsrNext->set_interactable(end < static_cast<int>(visibleRequests.size()));
  SetBsrPanelStatus(visibleRequests.empty()
      ? (worldBsrShowingHistory ? "No completed or downloaded songs yet." : "Queue empty  /  auto refresh every 8 seconds")
      : "Showing " + std::to_string(start + 1) + "–" + std::to_string(end) +
        " of " + std::to_string(visibleRequests.size()) + (worldBsrShowingHistory ? " saved songs" : " queued requests"));
}

static void ShowBsrQueueTab() {
  worldBsrShowingHistory = false;
  worldBsrPage = 0;
  worldBsrSelectedIndex = worldBsrRequests.empty() ? -1 : 0;
  RenderBsrQueuePanel();
}

static void ShowBsrHistoryTab() {
  worldBsrShowingHistory = true;
  worldBsrPage = 0;
  worldBsrSelectedIndex = worldBsrHistoryRequests.empty() ? -1 : 0;
  RenderBsrQueuePanel();
}

static void ChangeBsrPanelPage(int delta) {
  const auto& list = worldBsrShowingHistory ? worldBsrHistoryRequests : worldBsrRequests;
  const int pageSize = std::clamp(static_cast<int>((worldBsrPose.height - 44.0f) / 10.0f), 2, 4);
  const int maxPage = list.empty() ? 0 : static_cast<int>((list.size() - 1) / pageSize);
  worldBsrPage = std::clamp(worldBsrPage + delta, 0, maxPage);
  worldBsrSelectedIndex = list.empty() ? -1 : worldBsrPage * pageSize;
  RenderBsrQueuePanel();
}

static bool EnsureBsrQueuePanel() {
  SwitchBsrPlacementProfileIfNeeded();
  if (worldBsrPanel) return true;
  auto camera = UnityEngine::Camera::get_main();
  if (!camera || !camera->get_transform()) return false;
  LoadBsrPanelPose();
  auto cameraTransform = camera->get_transform();
  const auto cameraPosition = WorldChatAnchorPosition(cameraTransform);
  const auto right = WorldChatHorizontalRight(cameraTransform);
  const auto forward = WorldChatHorizontalForward(cameraTransform);
  const auto position = UnityEngine::Vector3(
      cameraPosition.x + right.x * worldBsrPose.x + forward.x * worldBsrPose.z,
      cameraPosition.y + worldBsrPose.y,
      cameraPosition.z + right.z * worldBsrPose.x + forward.z * worldBsrPose.z);
  // Use the headset's level yaw for the new BSR panel. The v5 pose file
  // starts without stale rotation data; after the user moves/turns it, retain
  // its own saved rotation offset relative to this yaw frame.
  const auto cameraRotation = WorldChatHorizontalCameraRotation(cameraTransform);
  const auto configuredRotation = UnityEngine::Quaternion::Euler(worldBsrPose.rotationEuler);
  const auto baseRotation = UnityEngine::Quaternion::op_Multiply(cameraRotation, configuredRotation);
  const auto rotation = worldBsrPose.hasRotationOffset
      ? UnityEngine::Quaternion::op_Multiply(baseRotation, worldBsrPose.rotationOffset)
      : baseRotation;
  worldBsrPanel = BSML::FloatingScreen::CreateFloatingScreen(
      UnityEngine::Vector2(worldBsrPose.width, worldBsrPose.height), true, position, rotation, 0.0f, false);
  if (!worldBsrPanel) return false;
  worldBsrPanel->set_ShowHandle(true);
  worldBsrPanel->set_HighlightHandle(true);
  if (worldBsrPanel->get_transform()->get_parent())
    worldBsrPanel->get_transform()->SetParent(nullptr, true);
  UnityEngine::Object::DontDestroyOnLoad(worldBsrPanel->get_gameObject());
  ApplyQuestDarkBackground(worldBsrPanel->get_gameObject(),
      UnityEngine::Color(0.018f, 0.028f, 0.060f, 0.75f));
  auto* bsrSurface = CreateWorldChatLockPart(worldBsrPanel->get_rectTransform(),
      "RiftPulse Quest BSR Glass Surface", UnityEngine::Vector2(worldBsrPose.width, worldBsrPose.height),
      UnityEngine::Vector2(0.0f, 0.0f));
  if (bsrSurface) {
    bsrSurface->set_color(UnityEngine::Color(0.018f, 0.028f, 0.060f, 0.75f));
    worldBsrSurfaceRect = bsrSurface->GetComponent<UnityEngine::RectTransform*>();
  }
  auto* root = worldBsrPanel->get_rectTransform();
  worldBsrRoot = root;
  if (!root) {
    UnityEngine::Object::Destroy(worldBsrPanel->get_gameObject());
    worldBsrPanel = nullptr;
    return false;
  }
  // Match the known-good Quest chat panel: attach every graphic directly to
  // FloatingScreen's RectTransform and draw only our own HMUI surface.
  worldBsrHeader = CreateBsrPanelText(root, "RiftPulse BSR Title", "RIFTPULSE  /  SONG REQUESTS",
      4.1f, {0.0f, worldBsrPose.height * 0.43f}, {worldBsrPose.width - 12.0f, 7.0f}, TMPro::TextAlignmentOptions::Center);
  worldBsrDetail = CreateBsrPanelText(root, "RiftPulse BSR Details", "Select a song to review its requester and map key.",
      2.65f, {0.0f, -worldBsrPose.height * 0.235f}, {worldBsrPose.width * 0.90f, worldBsrPose.height * 0.15f},
      TMPro::TextAlignmentOptions::Left);
  worldBsrStatus = CreateBsrPanelText(root, "RiftPulse BSR Status", "Connecting to your live queue...",
      2.0f, {0.0f, -worldBsrPose.height * 0.435f}, {worldBsrPose.width - 12.0f, 2.6f}, TMPro::TextAlignmentOptions::Center);
  worldBsrHandleLabel = CreateBsrPanelText(root, "RiftPulse BSR Grab Label", "DRAG TO MOVE",
      1.65f, {0.0f, -worldBsrPose.height * 0.5f + 2.2f}, {std::min(42.0f, worldBsrPose.width * 0.45f), 3.5f}, TMPro::TextAlignmentOptions::Center);
  if (worldBsrHandleLabel) worldBsrHandleLabel->set_color(UnityEngine::Color(0.80f, 0.90f, 1.0f, 1.0f));
  worldBsrQueueTab = CreateBsrPanelButton(root, "QUEUE",
      {-worldBsrPose.width * 0.34f, worldBsrPose.height * 0.355f},
      {worldBsrPose.width * 0.18f, worldBsrPose.height * 0.075f}, []() { ShowBsrQueueTab(); });
  worldBsrHistoryTab = CreateBsrPanelButton(root, "RECENT SONGS",
      {-worldBsrPose.width * 0.125f, worldBsrPose.height * 0.355f},
      {worldBsrPose.width * 0.22f, worldBsrPose.height * 0.075f}, []() { ShowBsrHistoryTab(); });
  worldBsrPrevious = CreateBsrPanelButton(root, "‹",
      {worldBsrPose.width * 0.12f, worldBsrPose.height * 0.355f},
      {worldBsrPose.width * 0.075f, worldBsrPose.height * 0.075f}, []() { ChangeBsrPanelPage(-1); });
  worldBsrRefresh = CreateBsrPanelButton(root, "REFRESH",
      {worldBsrPose.width * 0.30f, worldBsrPose.height * 0.355f},
      {worldBsrPose.width * 0.16f, worldBsrPose.height * 0.075f}, []() { RefreshBsrQueuePanel(); });
  worldBsrNext = CreateBsrPanelButton(root, "›",
      {worldBsrPose.width * 0.435f, worldBsrPose.height * 0.355f},
      {worldBsrPose.width * 0.075f, worldBsrPose.height * 0.075f}, []() { ChangeBsrPanelPage(1); });
  worldBsrYes = CreateBsrPanelButton(root, "YES  /  DOWNLOAD",
      {-worldBsrPose.width * 0.225f, -worldBsrPose.height * 0.37f},
      {worldBsrPose.width * 0.42f, worldBsrPose.height * 0.085f}, []() { ApproveBsrPanelRequest(); });
  worldBsrNo = CreateBsrPanelButton(root, "NO  /  REMOVE",
      {worldBsrPose.width * 0.225f, -worldBsrPose.height * 0.37f},
      {worldBsrPose.width * 0.42f, worldBsrPose.height * 0.085f}, []() { RejectBsrPanelRequest(); });
  SetBsrPanelButtonTint(worldBsrQueueTab, UnityEngine::Color(0.18f, 0.13f, 0.34f, 1.0f));
  SetBsrPanelButtonTint(worldBsrHistoryTab, UnityEngine::Color(0.035f, 0.065f, 0.12f, 1.0f));
  SetBsrPanelButtonTint(worldBsrPrevious, UnityEngine::Color(0.035f, 0.075f, 0.14f, 1.0f));
  SetBsrPanelButtonTint(worldBsrNext, UnityEngine::Color(0.035f, 0.075f, 0.14f, 1.0f));
  SetBsrPanelButtonTint(worldBsrRefresh, UnityEngine::Color(0.035f, 0.12f, 0.21f, 1.0f));
  SetBsrPanelButtonTint(worldBsrYes, UnityEngine::Color(0.035f, 0.20f, 0.14f, 1.0f));
  SetBsrPanelButtonTint(worldBsrNo, UnityEngine::Color(0.22f, 0.045f, 0.075f, 1.0f));
  // Keep the native drag collider but hide the prefab's bright mesh.
  // The readable DRAG TO MOVE label remains on the panel itself.
  ApplyBsrPanelHandleStyle();
  worldBsrLastSavedPosition = worldBsrPanel->get_ScreenPosition();
  worldBsrLastSavedRotation = worldBsrPanel->get_ScreenRotation();
  worldBsrHasSavedPose = true;
  RenderBsrQueuePanel();
  return true;
}

static float GetBsrPanelSetting(int field) {
  SwitchBsrPlacementProfileIfNeeded();
  LoadBsrPanelPose();
  switch (field) {
    case 0: return worldBsrPose.x;
    case 1: return worldBsrPose.y;
    case 2: return worldBsrPose.z;
    case 3: return worldBsrPose.width;
    case 4: return worldBsrPose.height;
    case 5: return worldBsrPose.rotationEuler.x;
    case 6: return worldBsrPose.rotationEuler.y;
    case 7: return worldBsrPose.rotationEuler.z;
    default: return 0.0f;
  }
}

static void SetBsrPanelSetting(int field, float value) {
  SwitchBsrPlacementProfileIfNeeded();
  LoadBsrPanelPose();
  switch (field) {
    case 0: worldBsrPose.x = std::clamp(value, -5.0f, 5.0f); break;
    case 1: worldBsrPose.y = std::clamp(value, -4.0f, 4.0f); break;
    case 2: worldBsrPose.z = std::clamp(value, 0.3f, 8.0f); break;
    case 3: worldBsrPose.width = std::clamp(value, 60.0f, 240.0f); break;
    case 4: worldBsrPose.height = std::clamp(value, 40.0f, 180.0f); break;
    case 5: worldBsrPose.rotationEuler.x = std::clamp(value, -180.0f, 180.0f); break;
    case 6: worldBsrPose.rotationEuler.y = std::clamp(value, 0.0f, 360.0f); break;
    case 7: worldBsrPose.rotationEuler.z = std::clamp(value, -180.0f, 180.0f); break;
    default: return;
  }
  WriteBsrPanelPoseToDisk();
  if (!worldBsrPanel) return;
  auto previous = worldBsrPanel->get_gameObject();
  if (previous) UnityEngine::Object::Destroy(previous);
  worldBsrPanel = nullptr;
  worldBsrHeader = nullptr;
  worldBsrDetail = nullptr;
  worldBsrStatus = nullptr;
  worldBsrHandleLabel = nullptr;
  worldBsrSurfaceRect = nullptr;
  worldBsrRoot = nullptr;
  worldBsrPrevious = nullptr;
  worldBsrNext = nullptr;
  worldBsrRefresh = nullptr;
  worldBsrYes = nullptr;
  worldBsrNo = nullptr;
  worldBsrRows.clear();
  worldBsrPage = 0;
  worldBsrHasSavedPose = false;
  if (EnsureBsrQueuePanel()) {
    if (worldBsrPanel && worldBsrPanel->get_gameObject())
      worldBsrPanel->get_gameObject()->SetActive(bsrEnabled);
    worldBsrNextPoll = 0.0f;
  }
}

static size_t BsrFindJsonArrayEnd(const std::string& json, size_t start) {
  return FindMatchingJsonArrayEnd(json, start);
}

static void RefreshBsrQueuePanel() {
  RecoverStaleHttpRequest();
  if (!worldBsrPanel || !isPaired || deviceCredential.empty()) {
    SetBsrPanelStatus(!isPaired ? "Pair this headset to view song requests." :
        "Open the BSR panel to connect to the queue.");
    return;
  }
  if (requestInFlight && !HasPendingHttpRequest()) {
    // The main-menu and floating BSR panels share one HTTP client. Clear only
    // a stale UI lock; never overlap a request that still owns the callback slot.
    requestInFlight = false;
  }
  // Check the real shared callback slot independently of the UI flag. Other
  // modules can clear requestInFlight before their HTTP callback is retired.
  // Defer the BSR poll quietly instead of repeatedly attempting a request that
  // SendAsync is guaranteed to reject.
  if (HasPendingHttpRequest()) {
    worldBsrNextPoll = UnityEngine::Time::get_realtimeSinceStartup() + 0.75f;
    SetBsrPanelStatus("Another RiftPulse request is finishing. BSR will retry automatically...");
    return;
  }
  if (requestInFlight || worldBsrPollInFlight || worldBsrActionInFlight) return;
  requestInFlight = true;
  worldBsrPollInFlight = true;
  SetBsrPanelStatus("Loading viewer song requests...");
  auto* request = CreateGetRequest(std::string(API_BASE) + "/device/song-requests", deviceCredential);
  if (!request || !SendAsync(request, [](int64_t status, const std::string& body) {
        requestInFlight = false;
        worldBsrPollInFlight = false;
        if (status < 200 || status >= 300) {
          SetBsrPanelStatus("Song queue unavailable. Refresh to retry.");
          return;
        }
        const std::regex moduleEnabledRegex("\\\"enabled\\\"\\s*:\\s*(true|false)");
        std::smatch moduleEnabledMatch;
        if (std::regex_search(body, moduleEnabledMatch, moduleEnabledRegex))
          bsrEnabled = moduleEnabledMatch[1].str() == "true";
        if (worldBsrPanel && worldBsrPanel->get_gameObject())
          worldBsrPanel->get_gameObject()->SetActive(bsrEnabled);
        const auto requestsMarker = body.find("\"requests\"");
        const auto arrayStart = requestsMarker == std::string::npos
            ? std::string::npos : body.find('[', requestsMarker);
        const auto arrayEnd = arrayStart == std::string::npos
            ? std::string::npos : BsrFindJsonArrayEnd(body, arrayStart);
        if (arrayEnd == std::string::npos) {
          SetBsrPanelStatus("RiftPulse returned an invalid queue response.");
          return;
        }
        const auto& previousList = worldBsrShowingHistory ? worldBsrHistoryRequests : worldBsrRequests;
        const std::string previousSelection =
            worldBsrSelectedIndex >= 0 && worldBsrSelectedIndex < static_cast<int>(previousList.size())
                ? previousList[static_cast<size_t>(worldBsrSelectedIndex)].id : std::string{};
        std::vector<BsrQueueRequest> next;
        size_t cursor = arrayStart + 1;
        while (cursor < arrayEnd && next.size() < 50) {
          while (cursor < arrayEnd && (std::isspace(static_cast<unsigned char>(body[cursor])) || body[cursor] == ',')) ++cursor;
          if (cursor >= arrayEnd || body[cursor] == ']') break;
          if (body[cursor] != '{') { ++cursor; continue; }
          const auto objectEnd = FindMatchingJsonObjectEnd(body, cursor);
          if (objectEnd == std::string::npos || objectEnd > arrayEnd) break;
          const auto object = body.substr(cursor, objectEnd - cursor + 1);
          cursor = objectEnd + 1;
          BsrQueueRequest item;
          item.id = ReadJsonStringField(object, "id");
          item.key = ReadJsonStringField(object, "beatsaverKey");
          item.song = ReadJsonStringField(object, "songName");
          item.requester = ReadJsonStringField(object, "requesterName");
          item.provider = ReadJsonStringField(object, "provider");
          item.status = ReadJsonStringField(object, "status");
          item.createdAt = ReadJsonStringField(object, "createdAt");
          item.alreadyInstalled = item.status == "queued" &&
              FindInstalledBsrSong(item.key, item.song) != nullptr;
          if (!item.id.empty()) next.push_back(std::move(item));
        }
        std::vector<BsrQueueRequest> history;
        const auto historyMarker = body.find("\"history\"");
        const auto historyStart = historyMarker == std::string::npos
            ? std::string::npos : body.find('[', historyMarker);
        const auto historyEnd = historyStart == std::string::npos
            ? std::string::npos : BsrFindJsonArrayEnd(body, historyStart);
        if (historyEnd != std::string::npos) {
          size_t historyCursor = historyStart + 1;
          while (historyCursor < historyEnd && history.size() < 50) {
            while (historyCursor < historyEnd &&
                (std::isspace(static_cast<unsigned char>(body[historyCursor])) || body[historyCursor] == ',')) ++historyCursor;
            if (historyCursor >= historyEnd || body[historyCursor] == ']') break;
            if (body[historyCursor] != '{') { ++historyCursor; continue; }
            const auto objectEnd = FindMatchingJsonObjectEnd(body, historyCursor);
            if (objectEnd == std::string::npos || objectEnd > historyEnd) break;
            const auto object = body.substr(historyCursor, objectEnd - historyCursor + 1);
            historyCursor = objectEnd + 1;
            BsrQueueRequest item;
            item.id = ReadJsonStringField(object, "id");
            item.key = ReadJsonStringField(object, "beatsaverKey");
            item.song = ReadJsonStringField(object, "songName");
            item.requester = ReadJsonStringField(object, "requesterName");
            item.provider = ReadJsonStringField(object, "provider");
            item.status = ReadJsonStringField(object, "status");
            item.createdAt = ReadJsonStringField(object, "createdAt");
            if (!item.id.empty()) history.push_back(std::move(item));
          }
        }
        const bool requestListChanged = !BsrRequestListsEqual(worldBsrRequests, next);
        const bool historyListChanged = !BsrRequestListsEqual(worldBsrHistoryRequests, history);
        const bool queueUiChanged = requestListChanged || historyListChanged;
        worldBsrRequests = std::move(next);
        worldBsrHistoryRequests = std::move(history);
        const auto& visible = worldBsrShowingHistory ? worldBsrHistoryRequests : worldBsrRequests;
        worldBsrSelectedIndex = -1;
        if (!previousSelection.empty()) {
          for (size_t i = 0; i < visible.size(); ++i) {
            if (visible[i].id == previousSelection) {
              worldBsrSelectedIndex = static_cast<int>(i);
              break;
            }
          }
        }
        const int pageSize = std::clamp(static_cast<int>((worldBsrPose.height - 44.0f) / 10.0f), 2, 4);
        if (worldBsrSelectedIndex < 0 && !visible.empty())
          worldBsrSelectedIndex = std::min(worldBsrPage * pageSize, static_cast<int>(visible.size()) - 1);
        worldBsrPage = std::clamp(worldBsrPage, 0,
            visible.empty() ? 0 : static_cast<int>((visible.size() - 1) / pageSize));
        // Existing maps are added to this session's RiftPulse Requests pack
        // without downloading again or navigating Beat Saber's flow screens.
        if (bsrEnabled && !worldBsrShowingHistory && !worldBsrActionInFlight) {
          const auto queuedRequests = worldBsrRequests;
          for (const auto& item : queuedRequests) {
            if (item.alreadyInstalled) {
              HandleAlreadyInstalledBsrRequest(item);
              if (worldBsrActionInFlight) break;
            }
          }
        }
        if (queueUiChanged && !worldBsrActionInFlight)
          RenderBsrQueuePanel();
      })) {
    requestInFlight = false;
    worldBsrPollInFlight = false;
    const float retryAt = UnityEngine::Time::get_realtimeSinceStartup() + 1.5f;
    worldBsrNextPoll = retryAt;
    const std::string diagnostic = requestDiagnostic;
    if (diagnostic.find("Another HTTPS request is still being processed") != std::string::npos) {
      SetBsrPanelStatus("Waiting for another RiftPulse request to finish. Retrying shortly...");
    } else {
      SetBsrPanelStatus(diagnostic.empty()
          ? "Queue refresh could not be started. Retrying shortly..."
          : "Queue refresh retry: " + diagnostic);
    }
  }
}

static uint16_t BsrRead16(const std::vector<uint8_t>& data, size_t offset) {
  if (offset + 2 > data.size()) return 0;
  return static_cast<uint16_t>(data[offset]) |
      (static_cast<uint16_t>(data[offset + 1]) << 8);
}

static uint32_t BsrRead32(const std::vector<uint8_t>& data, size_t offset) {
  if (offset + 4 > data.size()) return 0;
  return static_cast<uint32_t>(data[offset]) |
      (static_cast<uint32_t>(data[offset + 1]) << 8) |
      (static_cast<uint32_t>(data[offset + 2]) << 16) |
      (static_cast<uint32_t>(data[offset + 3]) << 24);
}

static bool BsrDecodeBase64(const std::string& input, std::vector<uint8_t>& output) {
  static const std::string alphabet =
      "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
  output.clear();
  if (input.size() > 30 * 1024 * 1024) return false;
  int accumulator = 0;
  int bits = -8;
  for (unsigned char ch : input) {
    if (ch == '=' || ch == '\r' || ch == '\n' || ch == ' ' || ch == '\t') continue;
    const auto value = alphabet.find(static_cast<char>(ch));
    if (value == std::string::npos) return false;
    accumulator = (accumulator << 6) | static_cast<int>(value);
    bits += 6;
    if (bits >= 0) {
      output.push_back(static_cast<uint8_t>((accumulator >> bits) & 0xff));
      bits -= 8;
    }
    if (output.size() > 20 * 1024 * 1024) return false;
  }
  return output.size() >= 100;
}

static bool BsrEnsureDirectories(const std::string& path) {
  if (path.empty() || path[0] != '/') return false;
  std::string current;
  for (size_t i = 0; i < path.size(); ++i) {
    current.push_back(path[i]);
    if (path[i] != '/' && i + 1 != path.size()) continue;
    if (current.size() <= 1) continue;
    if (mkdir(current.c_str(), 0755) != 0 && errno != EEXIST) return false;
  }
  struct stat info {};
  return stat(path.c_str(), &info) == 0 && S_ISDIR(info.st_mode);
}

static std::string BsrCustomLevelsPath() {
  return "/sdcard/ModData/com.beatgames.beatsaber/Mods/SongCore/CustomLevels";
}

static bool BsrSafeArchivePath(std::string& name) {
  std::replace(name.begin(), name.end(), '\\', '/');
  if (name.empty() || name[0] == '/' || name.find(':') != std::string::npos) return false;
  if (name.find('\0') != std::string::npos) return false;
  size_t cursor = 0;
  while (cursor < name.size()) {
    const auto end = name.find('/', cursor);
    const auto segment = name.substr(cursor, end == std::string::npos ? std::string::npos : end - cursor);
    if (segment.empty() || segment == "." || segment == "..") return false;
    cursor = end == std::string::npos ? name.size() : end + 1;
  }
  return true;
}

static bool BsrWriteFile(const std::string& path, const uint8_t* bytes, size_t length) {
  const int fd = open(path.c_str(), O_WRONLY | O_CREAT | O_TRUNC | O_CLOEXEC, 0644);
  if (fd < 0) return false;
  size_t offset = 0;
  while (offset < length) {
    const auto written = write(fd, bytes + offset, length - offset);
    if (written <= 0) { close(fd); return false; }
    offset += static_cast<size_t>(written);
  }
  fsync(fd);
  close(fd);
  return true;
}

struct BsrZipFile {
  std::string name;
  uint16_t flags = 0;
  uint16_t method = 0;
  uint32_t crc = 0;
  uint32_t compressed = 0;
  uint32_t uncompressed = 0;
  uint32_t localOffset = 0;
};

static bool BsrRemoveTree(const std::string& path) {
  struct stat info {};
  if (lstat(path.c_str(), &info) != 0) return errno == ENOENT;
  if (!S_ISDIR(info.st_mode)) return unlink(path.c_str()) == 0;
  DIR* directory = opendir(path.c_str());
  if (!directory) return false;
  bool success = true;
  while (auto* entry = readdir(directory)) {
    const std::string name(entry->d_name);
    if (name == "." || name == "..") continue;
    if (!BsrRemoveTree(path + "/" + name)) success = false;
  }
  closedir(directory);
  return success && rmdir(path.c_str()) == 0;
}

static bool BsrExtractQuestArchive(const std::vector<uint8_t>& archive,
                                   const BsrQueueRequest& item,
                                   std::string& installedPath,
                                   std::string& error) {
  if (archive.size() < 22 || archive.size() > 20 * 1024 * 1024) {
    error = "The BeatSaver ZIP archive has an invalid size.";
    return false;
  }
  const size_t searchStart = archive.size() > 65557 ? archive.size() - 65557 : 0;
  size_t eocd = std::string::npos;
  for (size_t i = archive.size() - 22; ; --i) {
    if (BsrRead32(archive, i) == 0x06054b50U) { eocd = i; break; }
    if (i == searchStart) break;
  }
  if (eocd == std::string::npos) { error = "The map archive is missing its ZIP directory."; return false; }
  const uint16_t entries = BsrRead16(archive, eocd + 10);
  const uint32_t directoryOffset = BsrRead32(archive, eocd + 16);
  if (entries == 0 || entries > 1000 || directoryOffset >= archive.size()) {
    error = "The map archive contains an unsupported ZIP directory.";
    return false;
  }

  std::vector<BsrZipFile> files;
  files.reserve(entries);
  size_t cursor = directoryOffset;
  for (uint16_t i = 0; i < entries; ++i) {
    if (cursor + 46 > archive.size() || BsrRead32(archive, cursor) != 0x02014b50U) {
      error = "The map archive's file list is damaged.";
      return false;
    }
    BsrZipFile file;
    file.flags = BsrRead16(archive, cursor + 8);
    file.method = BsrRead16(archive, cursor + 10);
    file.crc = BsrRead32(archive, cursor + 16);
    file.compressed = BsrRead32(archive, cursor + 20);
    file.uncompressed = BsrRead32(archive, cursor + 24);
    const uint16_t nameLength = BsrRead16(archive, cursor + 28);
    const uint16_t extraLength = BsrRead16(archive, cursor + 30);
    const uint16_t commentLength = BsrRead16(archive, cursor + 32);
    file.localOffset = BsrRead32(archive, cursor + 42);
    const size_t nameStart = cursor + 46;
    const size_t recordEnd = nameStart + nameLength + extraLength + commentLength;
    if (recordEnd > archive.size()) { error = "The map archive's file path is invalid."; return false; }
    file.name.assign(reinterpret_cast<const char*>(archive.data() + nameStart), nameLength);
    cursor = recordEnd;
    if (!file.name.empty() && file.name.back() == '/') continue;
    if (!BsrSafeArchivePath(file.name)) { error = "The map archive contained an unsafe file path."; return false; }
    if ((file.flags & 1u) != 0 || (file.method != 0 && file.method != 8) ||
        file.uncompressed > 30 * 1024 * 1024 || file.compressed > archive.size()) {
      error = "This map uses an unsupported or encrypted ZIP entry.";
      return false;
    }
    files.push_back(std::move(file));
  }
  if (files.empty()) { error = "The map archive contained no files."; return false; }

  // BeatSaver archives sometimes wrap the map in one top-level folder. Flatten
  // that shared wrapper so Info.dat lives at the CustomLevels folder root.
  std::string commonRoot;
  bool canStripRoot = true;
  for (const auto& file : files) {
    const auto slash = file.name.find('/');
    if (slash == std::string::npos) { canStripRoot = false; break; }
    const auto root = file.name.substr(0, slash + 1);
    if (commonRoot.empty()) commonRoot = root;
    else if (commonRoot != root) { canStripRoot = false; break; }
  }
  if (!canStripRoot) commonRoot.clear();

  const std::string levelsRoot = BsrCustomLevelsPath();
  if (!BsrEnsureDirectories(levelsRoot)) {
    error = "SongCore's CustomLevels folder is not accessible on this headset.";
    return false;
  }
  std::string safeName = item.song.empty() ? "BeatSaver Map" : item.song;
  for (char& ch : safeName) {
    if (!(std::isalnum(static_cast<unsigned char>(ch)) || ch == ' ' || ch == '_' || ch == '-')) ch = '_';
  }
  if (safeName.size() > 42) safeName.resize(42);
  const std::string folderName = item.key + " (" + safeName + ")";
  installedPath = levelsRoot + "/" + folderName;
  // Extract into a private staging folder. SongCore must never see a half-written
  // CustomLevels directory if extraction is interrupted or validation fails.
  const std::string stagingPath = installedPath + ".riftpulse-installing";
  if (!BsrRemoveTree(stagingPath) || !BsrRemoveTree(installedPath) ||
      !BsrEnsureDirectories(stagingPath)) {
    error = "Could not prepare a clean CustomLevels staging folder.";
    return false;
  }

  size_t totalExpanded = 0;
  bool infoFound = false;
  for (const auto& file : files) {
    if (file.localOffset + 30 > archive.size() ||
        BsrRead32(archive, file.localOffset) != 0x04034b50U) {
      error = "The map archive contains an invalid local file header.";
      return false;
    }
    const uint16_t localNameLength = BsrRead16(archive, file.localOffset + 26);
    const uint16_t localExtraLength = BsrRead16(archive, file.localOffset + 28);
    const size_t dataOffset = static_cast<size_t>(file.localOffset) + 30 +
        localNameLength + localExtraLength;
    if (dataOffset + file.compressed > archive.size()) {
      error = "The map archive contains truncated file data.";
      return false;
    }
    totalExpanded += file.uncompressed;
    if (totalExpanded > 100 * 1024 * 1024) {
      error = "The unpacked map is too large for the in-game importer.";
      return false;
    }

    std::vector<uint8_t> decoded(file.uncompressed);
    const auto* source = archive.data() + dataOffset;
    if (file.method == 0) {
      if (file.compressed != file.uncompressed) { error = "A stored ZIP entry has inconsistent sizes."; return false; }
      if (file.uncompressed) std::copy(source, source + file.uncompressed, decoded.begin());
    } else {
      z_stream stream{};
      stream.next_in = const_cast<Bytef*>(reinterpret_cast<const Bytef*>(source));
      stream.avail_in = file.compressed;
      stream.next_out = reinterpret_cast<Bytef*>(decoded.data());
      stream.avail_out = file.uncompressed;
      if (inflateInit2(&stream, -MAX_WBITS) != Z_OK) { error = "Could not initialize ZIP decompression."; return false; }
      const int result = inflate(&stream, Z_FINISH);
      inflateEnd(&stream);
      if (result != Z_STREAM_END || stream.total_out != file.uncompressed) {
        error = "A song file could not be decompressed.";
        return false;
      }
    }
    const auto calculatedCrc = static_cast<uint32_t>(crc32(0,
        reinterpret_cast<const Bytef*>(decoded.data()), static_cast<uInt>(decoded.size())));
    if (calculatedCrc != file.crc) { error = "A song file failed ZIP integrity verification."; return false; }

    std::string relative = file.name;
    if (!commonRoot.empty() && relative.rfind(commonRoot, 0) == 0) relative.erase(0, commonRoot.size());
    if (relative.empty() || !BsrSafeArchivePath(relative)) continue;
    const std::string target = stagingPath + "/" + relative;
    const auto slash = target.find_last_of('/');
    if (slash == std::string::npos || !BsrEnsureDirectories(target.substr(0, slash))) {
      error = "Could not create a song file folder.";
      return false;
    }
    if (!BsrWriteFile(target, decoded.data(), decoded.size())) {
      error = "Could not write a song file to CustomLevels.";
      return false;
    }
    if (relative == "Info.dat" || relative == "info.dat") infoFound = true;
  }
  if (!infoFound) {
    BsrRemoveTree(stagingPath);
    error = "The BeatSaver archive did not contain Info.dat at its song root.";
    return false;
  }
  // Publish the completed folder atomically only after every ZIP entry passed
  // decompression/CRC checks and root Info.dat was found.
  if (rename(stagingPath.c_str(), installedPath.c_str()) != 0) {
    BsrRemoveTree(stagingPath);
    error = "Could not finalize the installed song folder.";
    return false;
  }
  return true;
}

static void PatchBsrRequestStatus(const std::string& requestId, const std::string& status,
                                  std::function<void(bool, const std::string&)> completion) {
  const std::string body = "{\"status\":\"" + status + "\"}";
  auto* request = CreateHttpRequest("PATCH",
      std::string(API_BASE) + "/device/song-requests/" + requestId,
      body, deviceCredential);
  if (!request || !SendAsync(request, [completion = std::move(completion)](int64_t code, const std::string& response) {
        if (code < 200 || code >= 300) {
          const auto message = ReadJsonStringField(response, "message");
          completion(false, message.empty() ? ("Queue update failed (HTTP " + std::to_string(code) + ").") : message);
          return;
        }
        completion(true, "Request status updated.");
      })) {
    completion(false, "Could not start the queue update request.");
  }
}

static bool RequestBsrSongCoreRefresh() {
  try {
    if (SongCore::API::Loading::AreSongsRefreshing()) return true;
    pendingBsrSongRefresh = SongCore::API::Loading::RefreshSongs(false);
    return pendingBsrSongRefresh.valid() || SongCore::API::Loading::AreSongsRefreshing();
  } catch (...) {
    pendingBsrSongRefresh = {};
    return false;
  }
}

static void BeginBsrLibraryRefresh(const BsrQueueRequest& item) {
  pendingBsrLibraryRequest = item;
  pendingBsrLibraryRefresh = true;
  pendingBsrLibraryRefreshStartedAt = UnityEngine::Time::get_realtimeSinceStartup();
  pendingBsrLibraryWarningShown = false;
  pendingBsrSongRefresh = {};
  if (!RequestBsrSongCoreRefresh() && !SongCore::API::Loading::AreSongsRefreshing()) {
    // Keep the pending request alive. The driver retries the SongCore refresh
    // once its loader is ready instead of losing the playlist entry.
    SetBsrPanelStatus("Song installed in Custom Levels. Waiting to refresh the RiftPulse Requests playlist...");
  }
  SetBsrPanelStatus("Song installed. Refreshing your Quest song library...");
}

static void PollBsrLibraryRefresh() {
  if (!pendingBsrLibraryRefresh) return;
  const float now = UnityEngine::Time::get_realtimeSinceStartup();
  try {
    if (pendingBsrSongRefresh.valid() &&
        pendingBsrSongRefresh.wait_for(std::chrono::seconds(0)) != std::future_status::ready)
      return;
    pendingBsrSongRefresh = {};
    if (!SongCore::API::Loading::AreSongsLoaded() ||
        SongCore::API::Loading::AreSongsRefreshing()) {
      if (now - pendingBsrLibraryRefreshStartedAt > 45.0f &&
          !pendingBsrLibraryWarningShown) {
        pendingBsrLibraryWarningShown = true;
        SetBsrPanelStatus("Song files are installed in Custom Levels. Waiting for SongCore to finish indexing before adding them to RiftPulse Requests.");
      }
      return;
    }
    SongCore::API::Loading::RefreshLevelPacks();
    cachedBsrInstalledLevels.clear();
    cachedBsrInstalledLevelsAt = -1000.0f;
    cachedBsrInstalledLevelsInitialized = false;
    pendingBsrLibraryRefresh = false;
    // SongCore refresh may replace its repository and level objects. Recreate
    // the session pack, then resolve every session request against fresh levels.
    worldBsrRequestsPack = nullptr;
    worldBsrPlaylistPackCreated = false;
    worldBsrPlaylistLevels.clear();
    if (EnsureBsrRequestsPack(true) &&
        AddBsrRequestToPlaylist(pendingBsrLibraryRequest)) {
      SetBsrPanelStatus("Added to your RiftPulse Requests playlist: " + pendingBsrLibraryRequest.song + ".");
    } else {
      // Keep the in-memory request for the panel driver's next SongCore lookup.
      SetBsrPanelStatus("Song installed. Waiting for SongCore to index it before adding it to RiftPulse Requests.");
    }
    pendingBsrLibraryRequest = BsrQueueRequest{};
    pendingBsrLibraryWarningShown = false;
  } catch (...) {
    pendingBsrLibraryRefresh = false;
    SetBsrPanelStatus("Song files are installed. RiftPulse could not refresh the session playlist yet; the song remains in Custom Levels.");
  }
}

static void HandleAlreadyInstalledBsrRequest(const BsrQueueRequest& item) {
  if (item.id.empty() || item.key.empty() || worldBsrActionInFlight ||
      WasBsrRequestAutoHandled(item.id))
    return;

  worldBsrAutoHandlingId = item.id;
  worldBsrAutoHandledIds.push_back(item.id);
  if (worldBsrAutoHandledIds.size() > 128)
    worldBsrAutoHandledIds.erase(worldBsrAutoHandledIds.begin(),
        worldBsrAutoHandledIds.begin() + 32);

  const auto found = std::find_if(worldBsrRequests.begin(), worldBsrRequests.end(),
      [&item](const BsrQueueRequest& request) { return request.id == item.id; });
  if (found != worldBsrRequests.end()) {
    worldBsrSelectedIndex = static_cast<int>(std::distance(worldBsrRequests.begin(), found));
    const int pageSize = std::clamp(static_cast<int>((worldBsrPose.height - 44.0f) / 10.0f), 2, 4);
    worldBsrPage = worldBsrSelectedIndex / pageSize;
  }

  // Do not clear the live queue until we can prove the already-installed
  // map is actually present in the session collection. Previously the queue
  // row was marked downloaded first, so a SongCore lookup miss made the item
  // disappear without ever adding a song to RiftPulse Requests.
  if (!AddBsrRequestToPlaylist(item)) {
    worldBsrAutoHandledIds.erase(std::remove(worldBsrAutoHandledIds.begin(),
        worldBsrAutoHandledIds.end(), item.id), worldBsrAutoHandledIds.end());
    worldBsrAutoHandlingId.clear();
    worldBsrNextPoll = UnityEngine::Time::get_realtimeSinceStartup() + 2.0f;
    SetBsrPanelStatus("Already installed, but SongCore has not resolved it yet. Keeping the request in the queue...");
    RenderBsrQueuePanel();
    return;
  }

  worldBsrActionInFlight = true;
  requestInFlight = true;
  SetBsrPanelStatus("Already in your library. Added to RiftPulse Requests; updating the queue...");
  RenderBsrQueuePanel();

  PatchBsrRequestStatus(item.id, "downloaded", [item](bool success, const std::string& message) {
    requestInFlight = false;
    worldBsrActionInFlight = false;
    worldBsrAutoHandlingId.clear();
    if (!success) {
      worldBsrAutoHandledIds.erase(std::remove(worldBsrAutoHandledIds.begin(),
          worldBsrAutoHandledIds.end(), item.id), worldBsrAutoHandledIds.end());
      worldBsrNextPoll = UnityEngine::Time::get_realtimeSinceStartup() + 2.0f;
      SetBsrPanelStatus("Added to RiftPulse Requests, but the queue update failed: " + message);
      RenderBsrQueuePanel();
      return;
    }
    worldBsrRequests.erase(std::remove_if(worldBsrRequests.begin(), worldBsrRequests.end(),
        [&item](const BsrQueueRequest& request) { return request.id == item.id; }),
        worldBsrRequests.end());
    if (worldBsrSelectedIndex >= static_cast<int>(worldBsrRequests.size()))
      worldBsrSelectedIndex = static_cast<int>(worldBsrRequests.size()) - 1;
    SetBsrPanelStatus("Already in your library: " + item.song + ". Added to RiftPulse Requests.");
    RenderBsrQueuePanel();
    worldBsrNextPoll = 0.0f;
  });
}

static void RejectBsrPanelRequest() {
  if (worldBsrActionInFlight || worldBsrSelectedIndex < 0 ||
      worldBsrSelectedIndex >= static_cast<int>(worldBsrRequests.size())) return;
  const auto item = worldBsrRequests[static_cast<size_t>(worldBsrSelectedIndex)];
  worldBsrActionInFlight = true;
  requestInFlight = true;
  SetBsrPanelActionsEnabled(false);
  SetBsrPanelStatus("Removing " + item.song + " from the queue...");
  PatchBsrRequestStatus(item.id, "rejected", [item](bool success, const std::string& message) {
    requestInFlight = false;
    worldBsrActionInFlight = false;
    if (!success) {
      SetBsrPanelStatus("Could not remove request: " + message);
      RenderBsrQueuePanel();
      return;
    }
    worldBsrRequests.erase(std::remove_if(worldBsrRequests.begin(), worldBsrRequests.end(),
        [&item](const BsrQueueRequest& request) { return request.id == item.id; }),
        worldBsrRequests.end());
    if (worldBsrSelectedIndex >= static_cast<int>(worldBsrRequests.size()))
      worldBsrSelectedIndex = static_cast<int>(worldBsrRequests.size()) - 1;
    SetBsrPanelStatus("Request removed from the live queue.");
    RenderBsrQueuePanel();
    worldBsrNextPoll = 0.0f;
  });
}

static void ApproveBsrPanelRequest() {
  if (worldBsrActionInFlight || worldBsrSelectedIndex < 0 ||
      worldBsrSelectedIndex >= static_cast<int>(worldBsrRequests.size())) return;
  const auto item = worldBsrRequests[static_cast<size_t>(worldBsrSelectedIndex)];
  if (item.status == "playing") return;
  if (FindInstalledBsrSong(item.key, item.song)) {
    auto installedItem = item;
    installedItem.alreadyInstalled = true;
    HandleAlreadyInstalledBsrRequest(installedItem);
    return;
  }
  if (item.key.size() < 5 || item.key.size() > 8 ||
      !std::all_of(item.key.begin(), item.key.end(), [](unsigned char ch) { return std::isxdigit(ch) != 0; })) {
    SetBsrPanelStatus("This request has an invalid BeatSaver map key.");
    return;
  }
  worldBsrActionInFlight = true;
  worldBsrActionStartedAt = UnityEngine::Time::get_realtimeSinceStartup();
  requestInFlight = true;
  SetBsrPanelActionsEnabled(false);
  SetBsrPanelStatus("Downloading " + item.song + "...");
  auto* request = CreateGetRequest(
      std::string(API_BASE) + "/device/song-requests/" + item.id + "/archive",
      deviceCredential);
  if (!request || !SendAsync(request, [item](int64_t code, const std::string& response) {
        requestInFlight = false;
        worldBsrActionStartedAt = 0.0f;
        if (code < 200 || code >= 300) {
          worldBsrActionInFlight = false;
          auto message = ReadJsonStringField(response, "message");
          if (message.empty()) message = "Archive download failed (HTTP " + std::to_string(code) + ").";
          SetBsrPanelStatus(message);
          RenderBsrQueuePanel();
          return;
        }
        const auto archiveText = ReadJsonStringField(response, "archiveBase64");
        if (archiveText.empty()) {
          worldBsrActionInFlight = false;
          SetBsrPanelStatus("The Quest download response did not contain an archive.");
          RenderBsrQueuePanel();
          return;
        }
        // Base64 decoding and ZIP extraction can take several seconds on Quest.
        // Run file work off the Unity thread so the panel remains responsive and
        // reports a real install stage instead of appearing frozen on Downloading.
        try {
          pendingBsrInstallRequest = item;
          pendingBsrInstallTask = std::async(std::launch::async, [archiveText, item]() {
            BsrInstallResult result;
            std::vector<uint8_t> archive;
            if (!BsrDecodeBase64(archiveText, archive)) {
              result.error = "The Quest download response did not contain a valid ZIP archive.";
              return result;
            }
            result.success = BsrExtractQuestArchive(archive, item, result.installedPath, result.error);
            return result;
          });
          pendingBsrInstallTaskActive = true;
          SetBsrPanelStatus("Download received. Installing song files...");
        } catch (const std::exception& exception) {
          pendingBsrInstallTaskActive = false;
          worldBsrActionInFlight = false;
          SetBsrPanelStatus(std::string("Could not start song installation: ") + exception.what());
          RenderBsrQueuePanel();
        }
      })) {
    requestInFlight = false;
    worldBsrActionInFlight = false;
    worldBsrActionStartedAt = 0.0f;
    SetBsrPanelStatus("Could not start the Quest map download.");
    RenderBsrQueuePanel();
  }
}

static void PollBsrInstallTask() {
  if (!pendingBsrInstallTaskActive) return;
  if (pendingBsrInstallTask.wait_for(std::chrono::seconds(0)) != std::future_status::ready) return;
  BsrInstallResult result;
  try { result = pendingBsrInstallTask.get(); }
  catch (const std::exception& exception) { result.error = exception.what(); }
  catch (...) { result.error = "Unknown error while installing the downloaded map."; }
  pendingBsrInstallTaskActive = false;
  const auto item = pendingBsrInstallRequest;
  if (!result.success) {
    worldBsrActionInFlight = false;
    worldBsrActionStartedAt = 0.0f;
    SetBsrPanelStatus(result.error.empty() ? "Could not install the song on this headset." : result.error);
    RenderBsrQueuePanel();
    return;
  }

  // Refresh the SongCore library but do not drive Beat Saber's flow coordinators.
  // That direct scene transition is unstable on Quest and can crash the game
  // after the archive has already been written successfully.
  BeginBsrLibraryRefresh(item);
  worldBsrActionStartedAt = UnityEngine::Time::get_realtimeSinceStartup();
  requestInFlight = true;
  PatchBsrRequestStatus(item.id, "downloaded", [item](bool success, const std::string& message) {
    requestInFlight = false;
    worldBsrActionInFlight = false;
    worldBsrActionStartedAt = 0.0f;
    if (!success) {
      SetBsrPanelStatus("Song installed; library refresh continues, but queue update failed: " + message);
      RenderBsrQueuePanel();
      return;
    }
    SetBsrPanelStatus("Installed. Refreshing your Quest song library...");
    worldBsrRequests.erase(std::remove_if(worldBsrRequests.begin(), worldBsrRequests.end(),
        [&item](const BsrQueueRequest& request) { return request.id == item.id; }),
        worldBsrRequests.end());
    if (worldBsrSelectedIndex >= static_cast<int>(worldBsrRequests.size()))
      worldBsrSelectedIndex = static_cast<int>(worldBsrRequests.size()) - 1;
    RenderBsrQueuePanel();
    worldBsrNextPoll = 0.0f;
  });
}

static void EnsureBsrPanelDriver() {
  if (worldBsrDriverObject) return;
  auto* driverObject = UnityEngine::GameObject::New_ctor(StringW("RiftPulse BSR Queue Driver"));
  if (!driverObject) return;
  auto* driver = driverObject->AddComponent<RiftPulse::BsrPanelDriver*>();
  if (!driver) {
    UnityEngine::Object::Destroy(driverObject);
    return;
  }
  UnityEngine::Object::DontDestroyOnLoad(driverObject);
  worldBsrDriverObject = driverObject;
}

static void ShowBsrQueuePanel() {
  try {
    custom_types::Register::AutoRegister();
    worldBsrShowingHistory = false;
    worldBsrPanelRequested = true;
    EnsureBsrPanelDriver();
    if (!worldBsrDriverObject) {
      SetStatus("Could not start the 3D song queue on this headset.");
      return;
    }
    if (worldBsrPanel) worldBsrPanel->get_gameObject()->SetActive(bsrEnabled);
    SetStatus("Song request queue opened. Grab the top handle to move it.");
    if (isPaired) worldBsrNextPoll = 0.0f;
  } catch (...) {
    SetStatus("The 3D song queue could not start. The RiftPulse menu remains available.");
  }
}

static void RecenterBsrQueuePanel() {
  SwitchBsrPlacementProfileIfNeeded();
  const float savedWidth = worldBsrPose.width;
  const float savedHeight = worldBsrPose.height;
  const auto posePath = BsrPanelPosePath();
  if (!posePath.empty()) std::remove(posePath.c_str());
  worldBsrPose = BsrPanelPose{};
  worldBsrPose.width = savedWidth;
  worldBsrPose.height = savedHeight;
  WriteBsrPanelPoseToDisk();
  worldBsrHasSavedPose = false;
  if (worldBsrPanel && worldBsrPanel->get_gameObject())
    UnityEngine::Object::Destroy(worldBsrPanel->get_gameObject());
  worldBsrPanel = nullptr;
  worldBsrHeader = nullptr;
  worldBsrDetail = nullptr;
  worldBsrStatus = nullptr;
  worldBsrHandleLabel = nullptr;
  worldBsrSurfaceRect = nullptr;
  worldBsrRoot = nullptr;
  worldBsrRefresh = nullptr;
  worldBsrPrevious = nullptr;
  worldBsrNext = nullptr;
  worldBsrYes = nullptr;
  worldBsrNo = nullptr;
  worldBsrQueueTab = nullptr;
  worldBsrHistoryTab = nullptr;
  worldBsrRows.clear();
  worldBsrPanelRequested = true;
  worldBsrNextPoll = 0.0f;
  ShowBsrQueuePanel();
}
void RiftPulse::RecenterBsrQueuePanel() {
  ::RecenterBsrQueuePanel();
}

void RiftPulse::ShowBsrQueuePanel() {
  ::ShowBsrQueuePanel();
}

void RiftPulse::BsrPanelDriver::Update() {
  SwitchBsrPlacementProfileIfNeeded();
  // Chat and BSR share the device HTTP client; always drain completed callbacks
  // before either module checks its own in-flight state.
  DispatchPendingHttpResponse(nullptr);

  // Run automatic pairing recovery after BSML menu construction has returned.
  if (pairingResumePending && !requestInFlight) {
    pairingResumePending = false;
    ResumePairing();
  }

  const float now = UnityEngine::Time::get_realtimeSinceStartup();
  PollBsrInstallTask();
  PollBsrLibraryRefresh();
  if (SongCore::API::Loading::AreSongsLoaded() &&
      !SongCore::API::Loading::AreSongsRefreshing()) {
    // This is a session-only collection: start empty at every game launch.
    // The normal Custom Levels files are never deleted or moved.
    if (!worldBsrPlaylistPackCreated)
      EnsureBsrRequestsPack(true);
  }
  // Retry any session collection entries that were not resolvable during the
  // first SongCore index pass (some existing maps appear a little later).
  static float nextPlaylistResolveAt = 0.0f;
  if (!worldBsrPlaylistRequests.empty() && now >= nextPlaylistResolveAt) {
    nextPlaylistResolveAt = now + 2.0f;
    RefreshBsrRequestsPlaylistLevels();
  }

  if (!worldBsrPanelRequested) return;
  if (!worldBsrPanel && !EnsureBsrQueuePanel()) return;
  if (worldBsrPanel) worldBsrPanel->get_gameObject()->SetActive(bsrEnabled);
  SaveBsrPanelPose();
  if (worldBsrActionInFlight && !pendingBsrInstallTaskActive &&
      worldBsrActionStartedAt > 0.0f && now - worldBsrActionStartedAt > 70.0f) {
    RecoverStaleHttpRequest();
    requestInFlight = false;
    worldBsrActionInFlight = false;
    worldBsrActionStartedAt = 0.0f;
    SetBsrPanelStatus("Download timed out. Check the connection, then press YES to retry.");
    RenderBsrQueuePanel();
  }
  if (!isPaired) {
    SetBsrPanelStatus("Pair this headset at app.riftpulse.me to receive live song requests.");
    SetBsrPanelActionsEnabled(false);
    return;
  }
  if (now >= worldBsrNextPoll && !requestInFlight && !worldBsrActionInFlight) {
    // Quest is resource constrained; the visible queue is refreshed less
    // aggressively and is only re-rendered when its data actually changes.
    worldBsrNextPoll = now + 8.0f;
    RefreshBsrQueuePanel();
  }
}

