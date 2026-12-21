#include "UnityEngine/SceneManagement/Scene.hpp"
#include "UnityEngine/SceneManagement/SceneManager.hpp"
#include "UnityEngine/Networking/UnityWebRequest.hpp"
#include "UnityEngine/Networking/UnityWebRequestAsyncOperation.hpp"
#include "UnityEngine/Networking/UnityWebRequestTexture.hpp"
#include "UnityEngine/Networking/DownloadHandlerTexture.hpp"
#include "UnityEngine/Sprite.hpp"
#include "UnityEngine/UI/Image.hpp"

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
static void RenderBsrQueuePanel();
static void ApproveBsrPanelRequest();
static void RejectBsrPanelRequest();
static void HandleAlreadyInstalledBsrRequest(const BsrQueueRequest& item);
static void BeginBsrLibraryRefresh(const BsrQueueRequest& item);
static void PollBsrLibraryRefresh();
static void ToggleBsrQueueOpen();
static void ConfirmClearBsrQueue();
static void BlockSelectedBsrRequest();
static void UnblockSelectedBsrSong();
static void ShowBsrQueueTab();
static void ShowBsrHistoryTab();
static void ShowBsrBlocklistTab();
static void RequestClearBsrQueueConfirmation();
static void CancelClearBsrQueueConfirmation();
static void RequestBlockBsrConfirmation();
static void CancelBlockBsrConfirmation();
static SongCore::SongLoader::CustomBeatmapLevel* FindInstalledBsrSong(const std::string& key, const std::string& songName);
static BSML::FloatingScreen* worldBsrPanel = nullptr;
static TMPro::TextMeshProUGUI* worldBsrHeader = nullptr;
static TMPro::TextMeshProUGUI* worldBsrDetail = nullptr;
static UnityEngine::UI::Image* worldBsrArtwork = nullptr;
static UnityW<UnityEngine::Sprite> worldBsrArtworkSprite;
static UnityW<UnityEngine::Texture2D> worldBsrArtworkTexture;
static UnityEngine::Networking::UnityWebRequest* worldBsrArtworkRequest = nullptr;
static UnityEngine::Networking::UnityWebRequestAsyncOperation* worldBsrArtworkOperation = nullptr;
static std::string worldBsrArtworkKey;
static std::string worldBsrLoadedArtworkKey;
static TMPro::TextMeshProUGUI* worldBsrStatus = nullptr;
static TMPro::TextMeshProUGUI* worldBsrHandleLabel = nullptr;
static UnityEngine::RectTransform* worldBsrSurfaceRect = nullptr;
static UnityEngine::RectTransform* worldBsrRoot = nullptr;
static UnityEngine::UI::Image* worldBsrDetailSurface = nullptr;
static UnityEngine::RectTransform* worldBsrQueueViewport = nullptr;
static UnityEngine::RectTransform* worldBsrQueueContent = nullptr;
static UnityEngine::UI::ScrollRect* worldBsrQueueScroll = nullptr;
static UnityEngine::UI::Button* worldBsrRefresh = nullptr;
static UnityEngine::UI::Button* worldBsrPrevious = nullptr;
static UnityEngine::UI::Button* worldBsrNext = nullptr;
static UnityEngine::UI::Button* worldBsrYes = nullptr;
static UnityEngine::UI::Button* worldBsrNo = nullptr;
static UnityEngine::UI::Button* worldBsrQueueTab = nullptr;
static UnityEngine::UI::Button* worldBsrHistoryTab = nullptr;
static UnityEngine::UI::Button* worldBsrClearQueueButton = nullptr;
static UnityEngine::UI::Button* worldBsrQueueToggleButton = nullptr;
static UnityEngine::UI::Button* worldBsrBlocklistButton = nullptr;
static UnityEngine::UI::Button* worldBsrBlockSelectedButton = nullptr;
static std::vector<UnityEngine::UI::Button*> worldBsrRows;
static std::vector<BsrQueueRequest> worldBsrRequests;
static std::vector<BsrQueueRequest> worldBsrHistoryRequests;
static std::vector<BsrQueueRequest> worldBsrBlocklistRequests;
static bool worldBsrShowingHistory = false;
static bool worldBsrShowingBlocklist = false;
static bool worldBsrQueueOpen = true;
static bool worldBsrClearConfirmation = false;
static bool worldBsrBlockConfirmation = false;
static int worldBsrSelectedIndex = -1;
static int worldBsrPage = 0;
static float worldBsrNextPoll = 0.0f;
static float worldBsrActionStartedAt = 0.0f;
static float worldBsrNextPlacementSave = 0.0f;
static bool worldBsrPollInFlight = false;
static bool worldBsrActionInFlight = false;
static bool worldBsrPanelRequested = false;
static float worldBsrPanelReadyAt = 0.0f;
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
// SongCore's global level-pack refresh is deferred to the lobby. Updating this
// list during a song only changes native in-memory state.
static bool worldBsrPlaylistSyncPending = false;
// Song downloads are installed safely during gameplay, but SongCore indexing
// and level-pack publication are retried only after the lobby has returned.
static float pendingBsrNextRetryAt = 0.0f;
static std::vector<SongCore::SongLoader::CustomBeatmapLevel*> cachedBsrInstalledLevels;
static float cachedBsrInstalledLevelsAt = -1000.0f;
static bool cachedBsrInstalledLevelsInitialized = false;
static std::string worldBsrAutoHandlingId;
static std::vector<std::string> worldBsrAutoHandledIds;

struct BsrPanelPose {
  float x = 3.04541945f;
  float y = 1.92852068f;
  float z = 0.3f;
  UnityEngine::Quaternion rotationOffset = UnityEngine::Quaternion(0.0215076f, -0.7923152f, 0.024636833f, 0.609234869f);
  bool hasRotationOffset = true;
  float width = 180.0f;
  float height = 112.0f;
  UnityEngine::Vector3 rotationEuler = UnityEngine::Vector3(0.0f, 180.0f, 0.0f);
};
static BsrPanelPose worldBsrPose;
static bool worldBsrActiveGameplayProfile = false;
static bool worldBsrProfileInitialized = false;
static bool worldBsrProfileEditMode = false;
static bool worldBsrProfileEditTarget = false;
static const char* BsrProfileLabel() {
  const bool gameplay = worldBsrProfileEditMode
      ? worldBsrProfileEditTarget : worldBsrActiveGameplayProfile;
  return gameplay ? "EDITING: IN-GAME PROFILE" : "EDITING: LOBBY PROFILE";
}
static UnityEngine::Vector3 worldBsrLastSavedPosition;
static UnityEngine::Quaternion worldBsrLastSavedRotation = UnityEngine::Quaternion(0.0f, 0.0f, 0.0f, 1.0f);
static bool worldBsrHasSavedPose = false;
// Keep the XR basis from panel creation so a new scene camera cannot corrupt
// the saved right-side lobby placement after the user drags the panel.
static UnityEngine::Vector3 worldBsrPoseAnchor;
static UnityEngine::Vector3 worldBsrPoseRight;
static UnityEngine::Vector3 worldBsrPoseForward;
static UnityEngine::Quaternion worldBsrPoseBaseRotation = UnityEngine::Quaternion(0.0f, 0.0f, 0.0f, 1.0f);
static bool worldBsrPoseBasisCaptured = false;

static std::string BsrPanelPosePath() {
  // v0.7.6 moves the panel to the stable XR-origin basis. Start from the
  // verified PCVR right-side preset instead of reinterpreting old HMD-relative
  // saved coordinates. The previous file is retained untouched for rollback.
  return RiftPulseDataFile("riftpulse-bsr-panel-pose-shared-v8.dat");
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
  if (!input) return;

  float x = worldBsrPose.x, y = worldBsrPose.y, z = worldBsrPose.z;
  float qx = worldBsrPose.rotationOffset.x, qy = worldBsrPose.rotationOffset.y;
  float qz = worldBsrPose.rotationOffset.z, qw = worldBsrPose.rotationOffset.w;
  int hasRotation = worldBsrPose.hasRotationOffset ? 1 : 0;
  float width = worldBsrPose.width, height = worldBsrPose.height;
  if (!(input >> x >> y >> z >> qx >> qy >> qz >> qw >> hasRotation)) return;
  if (!(input >> width >> height)) { width = 180.0f; height = 112.0f; }

  float rotationX = 0.0f, rotationY = 180.0f, rotationZ = 0.0f;
  const bool hasEulerSettings = static_cast<bool>(input >> rotationX >> rotationY >> rotationZ);

  // Migrate untouched old Quest defaults to the same right-side reference pose
  // used by PCVR. Custom or already-dragged positions are preserved.
  const bool oldDefault =
      (std::abs(x) < 0.0001f && std::abs(y - 1.1f) < 0.0001f && std::abs(z - 2.25f) < 0.0001f &&
       hasRotation == 0 && std::abs(rotationX) < 0.001f &&
       std::abs(rotationY - 180.0f) < 0.001f && std::abs(rotationZ) < 0.001f) ||
      (std::abs(x) < 0.0001f && std::abs(y - 0.4f) < 0.0001f && std::abs(z - 2.15f) < 0.0001f);
  if (oldDefault) {
    x = 3.04541945f; y = 1.92852068f; z = 0.3f;
    qx = 0.0215076f; qy = -0.7923152f; qz = 0.024636833f; qw = 0.609234869f;
    hasRotation = 1;
    rotationX = 0.0f; rotationY = 180.0f; rotationZ = 0.0f;
  }

  worldBsrPose.rotationEuler = UnityEngine::Vector3(
      std::clamp(rotationX, -180.0f, 180.0f),
      std::clamp(rotationY, 0.0f, 360.0f),
      std::clamp(rotationZ, -180.0f, 180.0f));
  worldBsrPose.x = std::clamp(x, -5.0f, 5.0f);
  worldBsrPose.y = std::clamp(y, -4.0f, 4.0f);
  worldBsrPose.z = std::clamp(z, 0.3f, 8.0f);
  worldBsrPose.rotationOffset = UnityEngine::Quaternion(qx, qy, qz, qw);
  worldBsrPose.hasRotationOffset = hasRotation != 0;

  // Previous v5 files stored drag offsets relative to camera yaw alone.
  if (!hasEulerSettings && worldBsrPose.hasRotationOffset && !oldDefault) {
    const auto oldFacingCorrection = UnityEngine::Quaternion::Euler(0.0f, 180.0f, 0.0f);
    worldBsrPose.rotationOffset = UnityEngine::Quaternion::op_Multiply(
        UnityEngine::Quaternion::Inverse(oldFacingCorrection), worldBsrPose.rotationOffset);
  }
  worldBsrPose.width = std::clamp(width, 60.0f, 240.0f);
  worldBsrPose.height = std::clamp(height, 40.0f, 180.0f);
  // Upgrade the untouched compact Quest panel dimensions to the PCVR size.
  if ((std::abs(worldBsrPose.width - 142.0f) < 0.01f &&
       std::abs(worldBsrPose.height - 86.0f) < 0.01f) ||
      (std::abs(worldBsrPose.width - 142.0f) < 0.01f &&
       std::abs(worldBsrPose.height - 88.0f) < 0.01f)) {
    worldBsrPose.width = 180.0f;
    worldBsrPose.height = 112.0f;
  }
  if (oldDefault || std::abs(width - worldBsrPose.width) > 0.01f ||
      std::abs(height - worldBsrPose.height) > 0.01f)
    WriteBsrPanelPoseToDisk();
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
  // One shared headset-relative BSR pose persists across lobby and gameplay.
  worldBsrProfileInitialized = true;
}

static void SaveBsrPanelPose();

static void BeginBsrProfileEdit() {
  if (worldBsrProfileEditMode) return;
  SwitchBsrPlacementProfileIfNeeded();
  worldBsrProfileEditMode = true;
  worldBsrProfileEditTarget = worldBsrActiveGameplayProfile;
}

static void SelectBsrProfileForSettings(bool gameplay) {
  BeginBsrProfileEdit();
  SaveBsrPanelPose();
  worldBsrProfileEditTarget = gameplay;
  SwitchBsrPlacementProfileIfNeeded();
  bsrProfileSwitchingModal = true;
  bsrProfileSwitchingModal = true;
  DestroyQuestSettingsSubmenuPage();
  bsrProfileLabelText = nullptr;
  bsrProfileSwitchingModal = false;
  ShowBsrSettingsPage();
}

static void FinishBsrProfileEdit() {
  if (!worldBsrProfileEditMode) return;
  SaveBsrPanelPose();
  worldBsrProfileEditMode = false;
  SwitchBsrPlacementProfileIfNeeded();
  bsrProfileLabelText = nullptr;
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
  if (!worldBsrPoseBasisCaptured) return;
  const auto delta = UnityEngine::Vector3(
      position.x - worldBsrPoseAnchor.x,
      position.y - worldBsrPoseAnchor.y,
      position.z - worldBsrPoseAnchor.z);
  worldBsrPose.x = std::clamp(delta.x * worldBsrPoseRight.x +
      delta.z * worldBsrPoseRight.z, -5.0f, 5.0f);
  worldBsrPose.y = std::clamp(delta.y, -4.0f, 4.0f);
  worldBsrPose.z = std::clamp(delta.x * worldBsrPoseForward.x +
      delta.z * worldBsrPoseForward.z, 0.3f, 8.0f);
  worldBsrPose.rotationOffset = UnityEngine::Quaternion::op_Multiply(
      UnityEngine::Quaternion::Inverse(worldBsrPoseBaseRotation), rotation);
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
  const float scaleX = worldBsrPose.width / 180.0f;
  const float scaleY = worldBsrPose.height / 112.0f;
  return std::clamp(1.0f / std::min(scaleX, scaleY), 1.0f, 1.65f);
}

static TMPro::TextMeshProUGUI* CreateBsrPanelText(
    UnityEngine::RectTransform* parent, const std::string& name, const std::string& text,
    float fontSize, UnityEngine::Vector2 position, UnityEngine::Vector2 size,
    TMPro::TextAlignmentOptions alignment = TMPro::TextAlignmentOptions::Left) {
  if (!parent) return nullptr;
  ArrayW<System::Type*> componentTypes{
      static_cast<System::Type*>(csTypeOf(UnityEngine::RectTransform*)),
      static_cast<System::Type*>(csTypeOf(TMPro::TextMeshProUGUI*))
  };
  auto* object = UnityEngine::GameObject::New_ctor(StringW(name), componentTypes);
  if (!object) return nullptr;
  object->SetActive(false);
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
  label->set_enabled(false);
  if (font) label->set_font(font);
  label->set_text(StringW(text));
  label->set_fontStyle(TMPro::FontStyles::Bold);
  label->set_fontSize(fontSize * BsrPanelTextScale());
  label->set_enableWordWrapping(true);
  label->set_alignment(alignment);
  label->set_richText(true);
  label->set_raycastTarget(false);
  label->set_color(UnityEngine::Color(0.92f, 0.95f, 1.0f, 1.0f));
  if (font) {
    label->set_enabled(true);
    object->SetActive(true);
  }
  return label;
}

static UnityEngine::UI::Image* CreateBsrPanelArtwork(UnityEngine::RectTransform* parent) {
  if (!parent) return nullptr;
  ArrayW<System::Type*> componentTypes{
      static_cast<System::Type*>(csTypeOf(UnityEngine::RectTransform*)),
      static_cast<System::Type*>(csTypeOf(UnityEngine::UI::Image*))
  };
  auto* object = UnityEngine::GameObject::New_ctor(
      StringW("RiftPulse BSR BeatSaver Artwork"), componentTypes);
  if (!object) return nullptr;
  auto* rect = object->GetComponent<UnityEngine::RectTransform*>();
  auto* image = object->GetComponent<UnityEngine::UI::Image*>();
  if (!rect || !image) {
    UnityEngine::Object::Destroy(object);
    return nullptr;
  }
  rect->SetParent(parent, false);
  rect->set_anchorMin(UnityEngine::Vector2(0.5f, 0.5f));
  rect->set_anchorMax(UnityEngine::Vector2(0.5f, 0.5f));
  rect->set_pivot(UnityEngine::Vector2(0.5f, 0.5f));
  rect->set_anchoredPosition(UnityEngine::Vector2(
      worldBsrPose.width * 0.255f - 27.0f, worldBsrPose.height * 0.17f));
  rect->set_sizeDelta(UnityEngine::Vector2(18.0f, 18.0f));
  image->set_preserveAspect(true);
  image->set_raycastTarget(false);
  image->set_color(UnityEngine::Color(1.0f, 1.0f, 1.0f, 1.0f));
  image->set_enabled(false);
  object->SetActive(true);
  return image;
}

static void StartBsrArtworkRequest(const std::string& mapKey);

static void PollBsrArtworkRequest() {
  if (!worldBsrArtworkRequest || !worldBsrArtworkOperation ||
      !worldBsrArtworkOperation->get_isDone())
    return;
  auto* request = worldBsrArtworkRequest;
  auto texture = UnityEngine::Networking::DownloadHandlerTexture::GetContent(request);
  if (texture && worldBsrArtwork && worldBsrArtworkKey.size() >= 5) {
    const auto width = texture->get_width();
    const auto height = texture->get_height();
    if (width > 0 && height > 0 && width <= 1024 && height <= 1024) {
      auto sprite = UnityEngine::Sprite::Create(
          texture, UnityEngine::Rect(0.0f, 0.0f, static_cast<float>(width),
                                     static_cast<float>(height)),
          UnityEngine::Vector2(0.5f, 0.5f));
      if (sprite) {
        worldBsrArtworkTexture = texture;
        worldBsrArtworkSprite = sprite;
        worldBsrArtwork->set_sprite(sprite);
        worldBsrArtwork->set_enabled(true);
        worldBsrLoadedArtworkKey = worldBsrArtworkKey;
      }
    }
  }
  request->Dispose();
  worldBsrArtworkRequest = nullptr;
  worldBsrArtworkOperation = nullptr;
}

static void ResetBsrArtwork() {
  if (worldBsrArtworkRequest) {
    worldBsrArtworkRequest->Abort();
    worldBsrArtworkRequest->Dispose();
  }
  worldBsrArtworkRequest = nullptr;
  worldBsrArtworkOperation = nullptr;
  if (worldBsrArtworkSprite) UnityEngine::Object::Destroy(worldBsrArtworkSprite);
  if (worldBsrArtworkTexture) UnityEngine::Object::Destroy(worldBsrArtworkTexture);
  worldBsrArtworkSprite = nullptr;
  worldBsrArtworkTexture = nullptr;
  worldBsrArtwork = nullptr;
  worldBsrArtworkKey.clear();
  worldBsrLoadedArtworkKey.clear();
}

static void SetBsrPanelButtonTint(
    UnityEngine::UI::Button* button, UnityEngine::Color tint) {
  if (!button) return;
  auto* hmImage = button->GetComponentInChildren<HMUI::ImageView*>();
  if (hmImage) {
    hmImage->set_useScriptableObjectColors(false);
    hmImage->set_gradient(false);
    hmImage->set_color(tint);
    hmImage->set_color0(tint);
    hmImage->set_color1(tint);
  }
  auto* background = button->GetComponentInChildren<UnityEngine::UI::Image*>();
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
  auto* button = CreateQuestUIButton(parent, StringW(text), "PracticeButton",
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
  auto* handle = worldBsrPanel->handle;
  if (handle) {
    handle->SetActive(true);
    auto handleTransform = handle->get_transform();
    if (handleTransform) {
      handleTransform->set_localPosition(UnityEngine::Vector3(0.0f, -worldBsrPose.height * 0.5f + 2.2f, 0.0f));
      handleTransform->set_localRotation(UnityEngine::Quaternion::get_identity());
      handleTransform->set_localScale(UnityEngine::Vector3(1.0f, 1.0f, 1.0f));
    }
    // Hide the floating prefab's bright bar; the collider below remains
    // active so controller grabbing still works without a white strip crossing
    // the BSR content.
    auto* renderer = handle->GetComponent<UnityEngine::MeshRenderer*>();
    if (renderer) renderer->set_enabled(false);
    auto* collider = handle->GetComponent<UnityEngine::BoxCollider*>();
    if (!collider) collider = handle->AddComponent<UnityEngine::BoxCollider*>();
    if (collider) {
      collider->set_center(UnityEngine::Vector3(0.0f, 0.0f, 0.0f));
      collider->set_size(UnityEngine::Vector3(std::clamp(worldBsrPose.width * 0.34f, 24.0f, 42.0f), 4.5f, 4.5f));
    }
  }
  if (worldBsrHandleLabel) {
    auto* rect = worldBsrHandleLabel->GetComponent<UnityEngine::RectTransform*>();
    if (rect) {
      rect->set_anchoredPosition(UnityEngine::Vector2(0.0f, -worldBsrPose.height * 0.5f + 2.2f));
      rect->set_sizeDelta(UnityEngine::Vector2(std::min(42.0f, worldBsrPose.width * 0.45f), 3.5f));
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
        now - cachedBsrInstalledLevelsAt > 20.0f) {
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


static UnityW<UnityEngine::Texture2D> worldBsrPlaylistCoverTexture;
static UnityW<UnityEngine::Sprite> worldBsrPlaylistCoverSprite;
static uint32_t worldBsrPlaylistCoverTextureHandle = 0;
static uint32_t worldBsrPlaylistCoverSpriteHandle = 0;
static UnityEngine::Sprite* GetRiftPulsePlaylistCover() {
  if (worldBsrPlaylistCoverSprite) return worldBsrPlaylistCoverSprite;
  std::vector<uint8_t> imageBytes(RiftPulsePlaylistCoverPng, RiftPulsePlaylistCoverPng + sizeof(RiftPulsePlaylistCoverPng));
  ArrayW<uint8_t> imageData(imageBytes);
  auto* texture = UnityEngine::Texture2D::New_ctor(2, 2);
  if (!texture) return nullptr;
  if (!UnityEngine::ImageConversion::LoadImage(texture, imageData, true)) {
    UnityEngine::Object::Destroy(texture); return nullptr;
  }
  const auto width=texture->get_width(), height=texture->get_height();
  if(width<=0 || height<=0 || width>1024 || height>1024){UnityEngine::Object::Destroy(texture);return nullptr;}
  auto sprite=UnityEngine::Sprite::Create(texture,UnityEngine::Rect(0.0f,0.0f,static_cast<float>(width),static_cast<float>(height)),UnityEngine::Vector2(0.5f,0.5f));
  if(!sprite){UnityEngine::Object::Destroy(texture);return nullptr;}
  worldBsrPlaylistCoverTexture=texture;
  worldBsrPlaylistCoverSprite=sprite;
  worldBsrPlaylistCoverTextureHandle=il2cpp_functions::gchandle_new(reinterpret_cast<Il2CppObject*>(texture),false);
  worldBsrPlaylistCoverSpriteHandle=il2cpp_functions::gchandle_new(reinterpret_cast<Il2CppObject*>(static_cast<UnityEngine::Sprite*>(sprite)),false);
  return sprite;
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
        "riftpulse_requests", "RiftPulse Requests", GetRiftPulsePlaylistCover());
    if (!worldBsrRequestsPack) {
      worldBsrPlaylistPackCreated = false;
      return false;
    }
    worldBsrRequestsPack->SetLevels(
        std::span<SongCore::SongLoader::CustomBeatmapLevel* const>(
            worldBsrPlaylistLevels.data(), worldBsrPlaylistLevels.size()));
    repository->AddLevelPack(worldBsrRequestsPack);
    repository->FixBackingDictionaries();
    // The visible BeatmapLevelsModel is refreshed once by
    // SetBsrRequestsPlaylistLevels after the final resolved list is assigned.
    worldBsrPlaylistPackCreated = true;
  }
  return true;
}

static void SetBsrRequestsPlaylistLevels(
    const std::vector<SongCore::SongLoader::CustomBeatmapLevel*>& levels) {
  worldBsrPlaylistLevels = levels;

  // Never mutate SongCore's repository or refresh its global level-pack model
  // while a gameplay scene is active. The in-memory list remains current and
  // is published once Beat Saber returns to the lobby.
  if (IsBsrGameplayScene()) {
    worldBsrPlaylistSyncPending = true;
    return;
  }

  // Do not create an empty custom pack for a brand-new installation.
  if (worldBsrPlaylistLevels.empty() &&
      (!worldBsrPlaylistPackCreated || !worldBsrRequestsPack)) {
    worldBsrPlaylistSyncPending = false;
    return;
  }
  if (!EnsureBsrRequestsPack(false)) {
    worldBsrPlaylistSyncPending = true;
    return;
  }
  worldBsrRequestsPack->SetLevels(
      std::span<SongCore::SongLoader::CustomBeatmapLevel* const>(
          worldBsrPlaylistLevels.data(), worldBsrPlaylistLevels.size()));
  if (auto* repository = SongCore::API::Loading::GetCustomBeatmapLevelsRepository())
    repository->FixBackingDictionaries();
  SongCore::API::Loading::RefreshLevelPacks();
  worldBsrPlaylistSyncPending = false;
}

// This collection exists only in memory for the current Beat Saber session.
// Song files remain in the normal Custom Levels library; only this ordered
// request list is cleared when the game process exits.
static void RefreshBsrRequestsPlaylistLevels() {
  if (IsBsrGameplayScene()) {
    worldBsrPlaylistSyncPending = true;
    return;
  }
  std::stable_sort(worldBsrPlaylistRequests.begin(), worldBsrPlaylistRequests.end(),
      [](const BsrQueueRequest& left, const BsrQueueRequest& right) {
        if (left.createdAt != right.createdAt) {
          if (left.createdAt.empty()) return false;
          if (right.createdAt.empty()) return true;
          return left.createdAt > right.createdAt;
        }
        return left.id > right.id;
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

struct BsrDifficultyInfo {
  std::string label;
  std::string nps;
  std::string color;
  int rank = 0;
  std::string characteristic;
};
struct BsrMapMetadata {
  std::string key;
  std::string coverUrl;
  std::vector<BsrDifficultyInfo> difficulties;
  bool failed = false;
};
static std::vector<BsrMapMetadata> worldBsrMapMetadata;
static std::vector<std::string> worldBsrMetadataQueue;
static std::string worldBsrMetadataRequestKey;
static float worldBsrNextMetadataRequestAt = 0.0f;

static int BsrDifficultyRank(const std::string& name) {
  if (name == "Easy") return 1;
  if (name == "Normal") return 2;
  if (name == "Hard") return 3;
  if (name == "Expert") return 4;
  if (name == "ExpertPlus") return 5;
  return 0;
}
static std::string BsrDifficultyShort(const std::string& name) {
  if (name == "Easy") return "EASY";
  if (name == "Normal") return "N";
  if (name == "Hard") return "H";
  if (name == "Expert") return "E";
  if (name == "ExpertPlus") return "E+";
  return name.size() > 5 ? name.substr(0, 5) : name;
}
static std::string BsrDifficultyColor(const std::string& name) {
  const int rank = BsrDifficultyRank(name);
  if (rank == 1) return "49D17D";
  if (rank == 2) return "4F9FFF";
  if (rank == 3) return "F3D64E";
  if (rank == 4) return "FF8738";
  if (rank == 5) return "B34DFF";
  return "DCE7FF";
}
static std::string BsrFirstJsonObject(const std::string& json, size_t start) {
  const auto begin = json.find('{', start);
  if (begin == std::string::npos) return {};
  int depth = 0;
  bool quoted = false;
  bool escaped = false;
  for (size_t i = begin; i < json.size(); ++i) {
    const char ch = json[i];
    if (quoted) {
      if (escaped) escaped = false;
      else if (ch == '\\') escaped = true;
      else if (ch == '"') quoted = false;
      continue;
    }
    if (ch == '"') quoted = true;
    else if (ch == '{') ++depth;
    else if (ch == '}' && --depth == 0) return json.substr(begin, i - begin + 1);
  }
  return {};
}
static std::string BsrFormatNps(float value) {
  if (value < 0.0f) return "--";
  std::string result = std::to_string(value);
  while (result.size() > 1 && result.back() == '0') result.pop_back();
  if (!result.empty() && result.back() == '.') result.pop_back();
  const auto dot = result.find('.');
  if (dot == std::string::npos) result += ".00";
  else if (result.size() - dot == 2) result += "0";
  return result;
}
static BsrMapMetadata ParseBsrMapMetadata(const std::string& key,
                                          const std::string& json, bool success) {
  BsrMapMetadata result;
  result.key = key;
  if (!success || json.empty()) { result.failed = true; return result; }
  const auto versions = json.find("\"versions\"");
  const auto version = BsrFirstJsonObject(json, versions == std::string::npos ? 0 : versions);
  const auto coverUrl = ReadJsonStringField(version, "coverURL");
  const auto mapHash = ReadJsonStringField(version, "hash");
  static const std::regex safeCoverUrl(
      R"(^https://(?:cdn|cfcdn)\.beatsaver\.com/[a-fA-F0-9]{40}\.(?:jpg|png)$)", std::regex::icase);
  static const std::regex safeMapHash(R"(^[a-fA-F0-9]{40}$)");
  if (std::regex_match(coverUrl, safeCoverUrl)) result.coverUrl = coverUrl;
  else if (std::regex_match(mapHash, safeMapHash))
    result.coverUrl = "https://cfcdn.beatsaver.com/" + mapHash + ".jpg";
  const auto diffsMarker = version.find("\"diffs\"");
  if (version.empty() || diffsMarker == std::string::npos) {
    result.failed = true;
    return result;
  }
  const auto arrayStart = version.find('[', diffsMarker);
  const auto arrayEnd = arrayStart == std::string::npos ? std::string::npos : version.find(']', arrayStart);
  if (arrayStart == std::string::npos || arrayEnd == std::string::npos) {
    result.failed = true;
    return result;
  }
  size_t cursor = arrayStart + 1;
  while (cursor < arrayEnd) {
    const auto objectStart = version.find('{', cursor);
    if (objectStart == std::string::npos || objectStart >= arrayEnd) break;
    const auto object = BsrFirstJsonObject(version, objectStart);
    if (object.empty()) break;
    const auto difficulty = ReadJsonStringField(object, "difficulty");
    const auto characteristic = ReadJsonStringField(object, "characteristic");
    const float npsValue = JsonNumber(object, "nps", -1.0f);
    if (!difficulty.empty() && npsValue >= 0.0f) {
      result.difficulties.push_back({
        BsrDifficultyShort(difficulty), BsrFormatNps(npsValue),
        BsrDifficultyColor(difficulty), BsrDifficultyRank(difficulty), characteristic
      });
    }
    cursor = objectStart + object.size();
  }
  // Preserve every BeatSaver characteristic so Quest shows the same map
  // difficulty coverage as the PCVR queue, including non-Standard modes.
  std::sort(result.difficulties.begin(), result.difficulties.end(),
      [](const BsrDifficultyInfo& a, const BsrDifficultyInfo& b) {
        return a.rank > b.rank;
      });
  result.failed = result.difficulties.empty();
  return result;
}
static const BsrMapMetadata* FindBsrMapMetadata(const std::string& key) {
  const auto found = std::find_if(worldBsrMapMetadata.begin(), worldBsrMapMetadata.end(),
      [&key](const BsrMapMetadata& item) { return item.key == key; });
  return found == worldBsrMapMetadata.end() ? nullptr : &*found;
}
static std::string BsrDifficultyMarkup(const std::string& key) {
  const auto* metadata = FindBsrMapMetadata(key);
  if (!metadata) return "<color=#A7B7D1>LOADING MAP INFO</color>";
  if (metadata->failed || metadata->difficulties.empty())
    return "<color=#A7B7D1>NPS / DIFF UNAVAILABLE</color>";
  std::string result;
  const size_t count = metadata->difficulties.size();
  // Metadata is ranked hardest-first. Render every returned difficulty,
  // from easiest to hardest, including alternate characteristics.
  for (size_t shown = count; shown > 0; --shown) {
    const auto& diff = metadata->difficulties[shown - 1];
    if (!result.empty()) result += "\n";
    std::string label = diff.label;
    if (!diff.characteristic.empty() && diff.characteristic != "Standard")
      label += "  " + diff.characteristic;
    result += "<color=#" + diff.color + ">" + diff.nps + " NPS\n" +
        label + "</color>";
  }
  return result;
}
static float BsrDifficultyRowHeight(const std::string& key) {
  const auto* metadata = FindBsrMapMetadata(key);
  const size_t count = metadata && !metadata->difficulties.empty()
      ? metadata->difficulties.size() : 5;
  return std::max(worldBsrPose.height * 0.155f,
      6.5f + static_cast<float>(count) * 3.0f);
}
static void QueueBsrMapMetadata(const std::string& key) {
  if (key.size() < 5 || key.size() > 8 ||
      key.find_first_not_of("0123456789abcdefABCDEF") != std::string::npos ||
      FindBsrMapMetadata(key) || worldBsrMetadataRequestKey == key)
    return;
  if (std::find(worldBsrMetadataQueue.begin(), worldBsrMetadataQueue.end(), key) ==
      worldBsrMetadataQueue.end() && worldBsrMetadataQueue.size() < 40)
    worldBsrMetadataQueue.push_back(key);
}
static void StartBsrArtworkRequest(const std::string& mapKey) {
  if (!worldBsrArtwork || mapKey.size() < 5 || mapKey.size() > 8 ||
      mapKey.find_first_not_of("0123456789abcdefABCDEF") != std::string::npos) return;
  const auto* metadata = FindBsrMapMetadata(mapKey);
  if (!metadata || metadata->coverUrl.empty()) {
    worldBsrArtwork->set_enabled(false);
    QueueBsrMapMetadata(mapKey);
    return;
  }
  if (worldBsrArtworkKey == mapKey) {
    if (worldBsrLoadedArtworkKey == mapKey && worldBsrArtworkSprite) worldBsrArtwork->set_enabled(true);
    return;
  }
  if (worldBsrArtworkRequest) { worldBsrArtworkRequest->Abort(); worldBsrArtworkRequest->Dispose(); }
  worldBsrArtworkRequest = nullptr;
  worldBsrArtworkOperation = nullptr;
  worldBsrArtworkKey = mapKey;
  worldBsrArtwork->set_enabled(false);
  if (worldBsrArtworkSprite) UnityEngine::Object::Destroy(worldBsrArtworkSprite);
  if (worldBsrArtworkTexture) UnityEngine::Object::Destroy(worldBsrArtworkTexture);
  worldBsrArtworkSprite = nullptr;
  worldBsrArtworkTexture = nullptr;
  worldBsrLoadedArtworkKey.clear();
  auto* request = UnityEngine::Networking::UnityWebRequestTexture::GetTexture(StringW(metadata->coverUrl), true);
  if (!request) { worldBsrArtworkKey.clear(); return; }
  worldBsrArtworkRequest = request;
  worldBsrArtworkOperation = request->SendWebRequest();
  if (!worldBsrArtworkOperation) {
    request->Abort(); request->Dispose();
    worldBsrArtworkRequest = nullptr;
    worldBsrArtworkKey.clear();
  }
}
static void PollBsrMapMetadataQueue() {
  if (!worldBsrMetadataRequestKey.empty() || worldBsrMetadataQueue.empty()) return;
  const float now = UnityEngine::Time::get_realtimeSinceStartup();
  if (now < worldBsrNextMetadataRequestAt) return;
  const auto key = worldBsrMetadataQueue.front();
  worldBsrMetadataQueue.erase(worldBsrMetadataQueue.begin());
  auto* request = CreateGetRequest("https://api.beatsaver.com/maps/id/" + key);
  if (!request) {
    worldBsrMetadataQueue.insert(worldBsrMetadataQueue.begin(), key);
    worldBsrNextMetadataRequestAt = now + 1.0f;
    return;
  }
  worldBsrMetadataRequestKey = key;
  const bool started = SendAsync(request, [key](int64_t status, const std::string& response) {
    worldBsrMetadataRequestKey.clear();
    worldBsrMapMetadata.push_back(ParseBsrMapMetadata(key, response, status >= 200 && status < 300));
    worldBsrNextMetadataRequestAt = UnityEngine::Time::get_realtimeSinceStartup() + 0.75f;
    if (worldBsrPanelRequested && worldBsrPanel) RenderBsrQueuePanel();
  });
  if (!started) {
    worldBsrMetadataRequestKey.clear();
    worldBsrMetadataQueue.insert(worldBsrMetadataQueue.begin(), key);
    worldBsrNextMetadataRequestAt = now + 1.5f;
  }
}

struct BsrPendingRowArtwork {
  std::string key;
  UnityEngine::Networking::UnityWebRequest* request = nullptr;
  UnityEngine::Networking::UnityWebRequestAsyncOperation* operation = nullptr;
};
struct BsrCachedRowArtwork {
  std::string key;
  UnityW<UnityEngine::Sprite> sprite;
  UnityW<UnityEngine::Texture2D> texture;
};
static std::vector<BsrPendingRowArtwork> worldBsrPendingRowArtwork;
static std::vector<BsrCachedRowArtwork> worldBsrCachedRowArtwork;
static std::vector<std::string> worldBsrFailedRowArtwork;

static UnityEngine::Sprite* FindBsrCachedRowArtwork(const std::string& key) {
  const auto found = std::find_if(worldBsrCachedRowArtwork.begin(), worldBsrCachedRowArtwork.end(),
      [&key](const BsrCachedRowArtwork& item) { return item.key == key; });
  return found == worldBsrCachedRowArtwork.end() ? nullptr : found->sprite;
}
static void StartBsrRowArtworkRequest(const std::string& key) {
  if (key.size() < 5 || key.size() > 8 ||
      key.find_first_not_of("0123456789abcdefABCDEF") != std::string::npos ||
      FindBsrCachedRowArtwork(key) ||
      std::find(worldBsrFailedRowArtwork.begin(), worldBsrFailedRowArtwork.end(), key) !=
          worldBsrFailedRowArtwork.end() ||
      worldBsrPendingRowArtwork.size() >= 2 ||
      std::any_of(worldBsrPendingRowArtwork.begin(), worldBsrPendingRowArtwork.end(),
          [&key](const BsrPendingRowArtwork& item) { return item.key == key; }))
    return;
  const auto* metadata = FindBsrMapMetadata(key);
  if (!metadata || metadata->coverUrl.empty()) {
    QueueBsrMapMetadata(key);
    return;
  }
  auto* request = UnityEngine::Networking::UnityWebRequestTexture::GetTexture(
      StringW(metadata->coverUrl), true);
  if (!request) { worldBsrFailedRowArtwork.push_back(key); return; }
  auto* operation = request->SendWebRequest();
  if (!operation) {
    request->Abort();
    request->Dispose();
    worldBsrFailedRowArtwork.push_back(key);
    return;
  }
  worldBsrPendingRowArtwork.push_back({key, request, operation});
}
static void PollBsrRowArtworkRequests() {
  bool updated = false;
  for (auto it = worldBsrPendingRowArtwork.begin(); it != worldBsrPendingRowArtwork.end();) {
    if (!it->request || !it->operation || !it->operation->get_isDone()) {
      ++it;
      continue;
    }
    UnityW<UnityEngine::Texture2D> texture =
        UnityEngine::Networking::DownloadHandlerTexture::GetContent(it->request);
    if (texture && texture->get_width() > 0 && texture->get_height() > 0 &&
        texture->get_width() <= 1024 && texture->get_height() <= 1024) {
      UnityW<UnityEngine::Sprite> sprite = UnityEngine::Sprite::Create(
          texture, UnityEngine::Rect(0.0f, 0.0f,
              static_cast<float>(texture->get_width()),
              static_cast<float>(texture->get_height())),
          UnityEngine::Vector2(0.5f, 0.5f));
      if (sprite) {
        if (worldBsrCachedRowArtwork.size() >= 8) {
          const auto oldest = worldBsrCachedRowArtwork.front();
          worldBsrCachedRowArtwork.erase(worldBsrCachedRowArtwork.begin());
          if (oldest.sprite) UnityEngine::Object::Destroy(oldest.sprite);
          if (oldest.texture) UnityEngine::Object::Destroy(oldest.texture);
        }
        worldBsrCachedRowArtwork.push_back({it->key, sprite, texture});
      } else {
        worldBsrFailedRowArtwork.push_back(it->key);
      }
    } else {
      worldBsrFailedRowArtwork.push_back(it->key);
    }
    it->request->Dispose();
    it = worldBsrPendingRowArtwork.erase(it);
    updated = true;
  }
  if (updated && worldBsrPanelRequested && worldBsrPanel)
    RenderBsrQueuePanel();
}
static UnityEngine::UI::Image* CreateBsrRowArtwork(
    UnityEngine::RectTransform* parent, const std::string& key, int index) {
  if (!parent) return nullptr;
  ArrayW<System::Type*> componentTypes{
      static_cast<System::Type*>(csTypeOf(UnityEngine::RectTransform*)),
      static_cast<System::Type*>(csTypeOf(UnityEngine::UI::Image*))
  };
  auto* object = UnityEngine::GameObject::New_ctor(
      StringW("RiftPulse BSR Row Artwork"), componentTypes);
  if (!object) return nullptr;
  auto* rect = object->GetComponent<UnityEngine::RectTransform*>();
  auto* image = object->GetComponent<UnityEngine::UI::Image*>();
  if (!rect || !image) {
    UnityEngine::Object::Destroy(object);
    return nullptr;
  }
  rect->SetParent(parent, false);
  rect->set_anchorMin(UnityEngine::Vector2(0.0f, 0.5f));
  rect->set_anchorMax(UnityEngine::Vector2(0.0f, 0.5f));
  rect->set_pivot(UnityEngine::Vector2(0.0f, 0.5f));
  rect->set_anchoredPosition(UnityEngine::Vector2(-worldBsrPose.width * 0.405f, 0.0f));
  rect->set_sizeDelta(UnityEngine::Vector2(15.5f, 15.5f));
  image->set_preserveAspect(true);
  image->set_raycastTarget(false);
  auto* sprite = FindBsrCachedRowArtwork(key);
  image->set_sprite(sprite);
  image->set_color(sprite ? UnityEngine::Color(1.0f, 1.0f, 1.0f, 1.0f)
      : UnityEngine::Color(0.12f, 0.18f, 0.28f, 1.0f));
  if (index < 20) StartBsrRowArtworkRequest(key);
  object->SetActive(true);
  return image;
}

static void RenderBsrQueuePanel() {
  if (!worldBsrPanel) return;

  // Preserve every request in a scrollable left-hand list. Detail selection
  // controls only the right-hand card and action buttons.
  for (auto* button : worldBsrRows) {
    if (button && button->get_gameObject())
      UnityEngine::Object::Destroy(button->get_gameObject());
  }
  worldBsrRows.clear();

  auto& visibleRequests = worldBsrShowingBlocklist ? worldBsrBlocklistRequests
      : worldBsrShowingHistory ? worldBsrHistoryRequests : worldBsrRequests;

  if (worldBsrHeader)
    worldBsrHeader->set_text(StringW(worldBsrShowingHistory ? "RECENT SONGS"
        : worldBsrShowingBlocklist ? "BLOCKLIST" : "RiftPulse"));

  auto setButtonState = [](UnityEngine::UI::Button* button, bool visible, bool interactable) {
    if (!button) return;
    if (button->get_gameObject()) button->get_gameObject()->SetActive(visible);
    button->set_interactable(visible && interactable);
  };

  if (worldBsrQueueTab) {
    worldBsrQueueTab->get_gameObject()->SetActive(worldBsrShowingHistory || worldBsrShowingBlocklist);
    worldBsrQueueTab->set_interactable(!worldBsrActionInFlight);
  }
  if (worldBsrHistoryTab) SetBsrPanelButtonTint(worldBsrHistoryTab, worldBsrShowingHistory
      ? UnityEngine::Color(0.95f, 0.48f, 0.16f, 1.0f)
      : UnityEngine::Color(0.30f, 0.15f, 0.08f, 1.0f));
  if (worldBsrBlocklistButton) SetBsrPanelButtonTint(worldBsrBlocklistButton, worldBsrShowingBlocklist
      ? UnityEngine::Color(0.95f, 0.20f, 0.26f, 1.0f)
      : UnityEngine::Color(0.30f, 0.08f, 0.12f, 1.0f));
  if (worldBsrClearQueueButton) SetBsrPanelButtonTint(worldBsrClearQueueButton,
      worldBsrClearConfirmation
          ? UnityEngine::Color(0.95f, 0.22f, 0.24f, 1.0f)
          : UnityEngine::Color(0.42f, 0.08f, 0.10f, 1.0f));
  if (worldBsrQueueToggleButton) {
    BSML::Lite::SetButtonText(worldBsrQueueToggleButton,
        worldBsrQueueOpen ? "CLOSE QUEUE" : "OPEN QUEUE");
    SetBsrPanelButtonTint(worldBsrQueueToggleButton, worldBsrQueueOpen
        ? UnityEngine::Color(0.30f, 0.30f, 0.34f, 1.0f)
        : UnityEngine::Color(0.10f, 0.38f, 0.22f, 1.0f));
  }

  float totalContentHeight = 2.0f;
  if (!worldBsrClearConfirmation && !worldBsrBlockConfirmation &&
      worldBsrQueueContent) {
    for (size_t index = 0; index < visibleRequests.size(); ++index) {
      const auto& item = visibleRequests[index];
      std::string song = item.song.empty()
          ? (item.key.empty() ? "Invalid song request" : "BeatSaver " + item.key)
          : item.song;
      if (song.size() > 64) song = song.substr(0, 61) + "...";

      std::string stateLabel;
      if (worldBsrShowingBlocklist) {
        stateLabel = "  /  BLOCKED";
      } else if (worldBsrShowingHistory) {
        stateLabel = item.status == "downloaded" ? "  /  DOWNLOADED"
            : item.status == "played" ? "  /  PLAYED"
            : item.status == "rejected" ? "  /  REMOVED"
            : item.status == "failed" ? "  /  FAILED"
            : "  /  " + item.status;
      } else {
        stateLabel = item.alreadyInstalled ? "  /  INSTALLED"
            : item.status == "playing" ? "  /  READY" : "";
      }

      const bool selected = static_cast<int>(index) == worldBsrSelectedIndex;
      const int rowIndex = static_cast<int>(index);
      const float rowHeight = BsrDifficultyRowHeight(item.key);
      auto* button = CreateBsrPanelButton(worldBsrQueueContent, "",
          UnityEngine::Vector2(0.0f, 0.0f),
          UnityEngine::Vector2(worldBsrPose.width * 0.94f, rowHeight),
          [rowIndex]() {
            const auto& list = worldBsrShowingBlocklist ? worldBsrBlocklistRequests
                : worldBsrShowingHistory ? worldBsrHistoryRequests : worldBsrRequests;
            if (rowIndex < 0 || rowIndex >= static_cast<int>(list.size())) return;
            worldBsrSelectedIndex = rowIndex;
            RenderBsrQueuePanel();
          });
      if (!button) continue;
      SetBsrPanelButtonTint(button, selected
          ? UnityEngine::Color(0.018f, 0.035f, 0.075f, 1.0f)
          : UnityEngine::Color(0.012f, 0.020f, 0.040f, 1.0f));
      auto* rowRect = button->GetComponent<UnityEngine::RectTransform*>();
      if (selected && rowRect) {
        const auto outlineColor = UnityEngine::Color(0.12f, 0.43f, 1.0f, 1.0f);
        auto* outline = CreateWorldChatLockPart(rowRect,
            "RiftPulse BSR Selected Blue Outline",
            UnityEngine::Vector2(worldBsrPose.width * 0.94f, rowHeight),
            UnityEngine::Vector2(0.0f, 0.0f));
        if (outline) {
          auto* outlineRect = outline->GetComponent<UnityEngine::RectTransform*>();
          if (outlineRect) {
            const auto center = UnityEngine::Vector2(0.5f, 0.5f);
            outlineRect->set_anchorMin(center);
            outlineRect->set_anchorMax(center);
            outlineRect->set_pivot(center);
            outlineRect->set_anchoredPosition(UnityEngine::Vector2(0.0f, 0.0f));
            outlineRect->set_sizeDelta(UnityEngine::Vector2(worldBsrPose.width * 0.94f, rowHeight));
          }
          outline->set_color(outlineColor);
          outline->set_raycastTarget(false);
          auto* outlineView = outline->GetComponent<HMUI::ImageView*>();
          if (outlineView) {
            outlineView->set_useScriptableObjectColors(false);
            outlineView->set_gradient(false);
            outlineView->set_color0(outlineColor);
            outlineView->set_color1(outlineColor);
          }
          if (outline->get_transform()) outline->get_transform()->SetAsFirstSibling();
        }

        const auto innerSize = UnityEngine::Vector2(
            std::max(1.0f, worldBsrPose.width * 0.94f - 1.1f),
            std::max(1.0f, rowHeight - 1.1f));
        const auto innerColor = UnityEngine::Color(0.018f, 0.035f, 0.075f, 1.0f);
        auto* inner = CreateWorldChatLockPart(rowRect,
            "RiftPulse BSR Selected Inner Surface", innerSize,
            UnityEngine::Vector2(0.0f, 0.0f));
        if (inner) {
          auto* innerRect = inner->GetComponent<UnityEngine::RectTransform*>();
          if (innerRect) {
            const auto center = UnityEngine::Vector2(0.5f, 0.5f);
            innerRect->set_anchorMin(center);
            innerRect->set_anchorMax(center);
            innerRect->set_pivot(center);
            innerRect->set_anchoredPosition(UnityEngine::Vector2(0.0f, 0.0f));
            innerRect->set_sizeDelta(innerSize);
          }
          inner->set_color(innerColor);
          inner->set_raycastTarget(false);
          auto* innerView = inner->GetComponent<HMUI::ImageView*>();
          if (innerView) {
            innerView->set_useScriptableObjectColors(false);
            innerView->set_gradient(false);
            innerView->set_color0(innerColor);
            innerView->set_color1(innerColor);
          }
          if (inner->get_transform()) inner->get_transform()->SetAsLastSibling();
        }
      }
      auto* rowLayout = button->GetComponent<UnityEngine::UI::LayoutElement*>();
      if (!rowLayout)
        rowLayout = button->get_gameObject()->AddComponent<UnityEngine::UI::LayoutElement*>();
      if (rowLayout) {
        rowLayout->set_preferredWidth(worldBsrPose.width * 0.94f);
        rowLayout->set_preferredHeight(rowHeight);
        rowLayout->set_flexibleWidth(0.0f);
        rowLayout->set_flexibleHeight(0.0f);
      }
      if (rowRect) {
        CreateBsrRowArtwork(rowRect, item.key, rowIndex);
        auto* title = CreateBsrPanelText(rowRect, "RiftPulse BSR Row Title",
            BsrEscapeRichText(song, 64), 2.2f,
            UnityEngine::Vector2(-worldBsrPose.width * 0.135f, 2.7f),
            UnityEngine::Vector2(worldBsrPose.width * 0.50f, 4.0f), TMPro::TextAlignmentOptions::Left);
        if (title) {
          title->set_enableWordWrapping(false);
          title->set_overflowMode(TMPro::TextOverflowModes::Ellipsis);
        }
        auto* requestCode = CreateBsrPanelText(rowRect, "RiftPulse BSR Row Code",
            "!bsr " + item.key + stateLabel, 1.8f,
            UnityEngine::Vector2(-worldBsrPose.width * 0.135f, -2.5f),
            UnityEngine::Vector2(worldBsrPose.width * 0.50f, 3.5f), TMPro::TextAlignmentOptions::Left);
        if (requestCode) {
          requestCode->set_enableWordWrapping(false);
          requestCode->set_overflowMode(TMPro::TextOverflowModes::Ellipsis);
          requestCode->set_color(UnityEngine::Color(0.82f, 0.87f, 0.96f, 1.0f));
        }
        auto* stats = CreateBsrPanelText(rowRect, "RiftPulse BSR Row NPS",
            BsrDifficultyMarkup(item.key), 1.45f,
            UnityEngine::Vector2(worldBsrPose.width * 0.315f, 0.0f),
            UnityEngine::Vector2(worldBsrPose.width * 0.27f, rowHeight - 2.0f), TMPro::TextAlignmentOptions::Right);
        if (stats) {
          stats->set_enableWordWrapping(false);
          stats->set_alignment(TMPro::TextAlignmentOptions::Right);
          stats->set_overflowMode(TMPro::TextOverflowModes::Ellipsis);
        }
      }
      QueueBsrMapMetadata(item.key);
      worldBsrRows.push_back(button);
      totalContentHeight += rowHeight + 0.8f;
    }
  }

  if (worldBsrQueueContent) {
    const float contentHeight = std::max(worldBsrPose.height * 0.53f, totalContentHeight);
    worldBsrQueueContent->set_sizeDelta(UnityEngine::Vector2(0.0f, contentHeight));
  }

  const bool hasSelection = worldBsrSelectedIndex >= 0 &&
      worldBsrSelectedIndex < static_cast<int>(visibleRequests.size()) &&
      !worldBsrClearConfirmation && !worldBsrBlockConfirmation;
  const bool showDetail = worldBsrClearConfirmation || worldBsrBlockConfirmation ||
      visibleRequests.empty();

  if (worldBsrDetailSurface) worldBsrDetailSurface->set_enabled(showDetail);
  if (worldBsrDetail) worldBsrDetail->set_enabled(showDetail);
  if (showDetail) {
    if (worldBsrDetailSurface && worldBsrDetailSurface->get_transform())
      worldBsrDetailSurface->get_transform()->SetAsLastSibling();
    if (worldBsrDetail && worldBsrDetail->get_transform())
      worldBsrDetail->get_transform()->SetAsLastSibling();
  }

  if (worldBsrClearConfirmation || worldBsrBlockConfirmation) {
    if (worldBsrArtwork) worldBsrArtwork->set_enabled(false);
    if (worldBsrDetail) worldBsrDetail->set_text(StringW(worldBsrClearConfirmation
        ? "ARE YOU SURE YOU WANT TO CLEAR THE ENTIRE QUEUE?\n\nThis removes every active song request from your account."
        : "ARE YOU SURE YOU WANT TO BLOCK THIS SONG?\n\nIt will be removed from the queue and future requests will be rejected."));
    if (worldBsrYes) BSML::Lite::SetButtonText(worldBsrYes,
        worldBsrClearConfirmation ? "YES, CLEAR" : "YES, BLOCK");
    if (worldBsrNo) BSML::Lite::SetButtonText(worldBsrNo, "NO, CANCEL");
    setButtonState(worldBsrYes, true, !worldBsrActionInFlight);
    setButtonState(worldBsrNo, true, !worldBsrActionInFlight);
    setButtonState(worldBsrBlockSelectedButton, false, false);
  } else if (visibleRequests.empty()) {
    if (worldBsrArtwork) worldBsrArtwork->set_enabled(false);
    if (worldBsrDetail) worldBsrDetail->set_text(StringW(worldBsrShowingBlocklist
        ? "BLOCKLIST EMPTY\n\nSongs you block from the request queue will appear here."
        : worldBsrShowingHistory
            ? "NO RECENT SONGS YET\n\nYour latest 15 request results will appear here."
            : "NO REQUESTS YET\n\nViewer requests from Twitch, YouTube, and TikTok will appear here."));
    setButtonState(worldBsrYes, false, false);
    setButtonState(worldBsrNo, false, false);
    setButtonState(worldBsrBlockSelectedButton, false, false);
  } else if (!hasSelection) {
    if (worldBsrArtwork) worldBsrArtwork->set_enabled(false);
    if (worldBsrDetail) worldBsrDetail->set_text(StringW("SELECT A REQUEST\n\nChoose a song to review it."));
    setButtonState(worldBsrYes, false, false);
    setButtonState(worldBsrNo, false, false);
    setButtonState(worldBsrBlockSelectedButton, false, false);
  } else {
    const auto& selected = visibleRequests[static_cast<size_t>(worldBsrSelectedIndex)];
    if (worldBsrArtwork) StartBsrArtworkRequest(selected.key);
    if (worldBsrDetail) {
      std::string songName = selected.song.empty()
          ? (selected.key.empty() ? "Invalid song request" : "BeatSaver " + selected.key)
          : selected.song;
      if (songName.size() > 52) songName = songName.substr(0, 49) + "...";
      std::string provider = selected.provider;
      std::transform(provider.begin(), provider.end(), provider.begin(),
          [](unsigned char ch) { return static_cast<char>(std::toupper(ch)); });
      std::string detail = worldBsrShowingBlocklist ? "BLOCKED MAP"
          : worldBsrShowingHistory ? "REQUEST HISTORY" : "SELECTED REQUEST";
      detail += "\n<b>" + BsrEscapeRichText(songName, 52) + "</b>";
      detail += "\n\nREQUESTER  " + BsrEscapeRichText(selected.requester, 24);
      detail += "\nPLATFORM  " + BsrEscapeRichText(provider, 12);
      detail += "\nMAP KEY  " + BsrEscapeRichText(selected.key, 10);
      if (worldBsrShowingBlocklist)
        detail += "\n\nSTATUS  /  BLOCKED\nUNBLOCK THIS MAP?";
      else if (worldBsrShowingHistory)
        detail += "\nSTATUS  " + BsrEscapeRichText(selected.status, 18);
      else if (selected.alreadyInstalled)
        detail += "\nALREADY IN YOUR LIBRARY\nNO DOWNLOAD NEEDED\nPRESS MARK READY TO CLEAR THIS REQUEST";
      else if (selected.status == "playing")
        detail += "\nSTATUS  DOWNLOADED";
      worldBsrDetail->set_text(StringW(detail));
    }

    if (worldBsrShowingBlocklist) {
      if (worldBsrYes) BSML::Lite::SetButtonText(worldBsrYes, "YES, UNBLOCK");
      if (worldBsrNo) BSML::Lite::SetButtonText(worldBsrNo, "NO, BACK");
      setButtonState(worldBsrYes, true, !worldBsrActionInFlight);
      setButtonState(worldBsrNo, true, !worldBsrActionInFlight);
      setButtonState(worldBsrBlockSelectedButton, false, false);
    } else if (worldBsrShowingHistory) {
      setButtonState(worldBsrYes, false, false);
      setButtonState(worldBsrNo, false, false);
      setButtonState(worldBsrBlockSelectedButton, false, false);
    } else {
      if (worldBsrYes) BSML::Lite::SetButtonText(worldBsrYes,
          selected.alreadyInstalled ? "MARK READY"
              : selected.status == "playing" ? "READY" : "YES  /  DOWNLOAD");
      if (worldBsrNo) BSML::Lite::SetButtonText(worldBsrNo, "NO  /  REMOVE");
      const bool allowActions = !worldBsrActionInFlight && !selected.alreadyInstalled &&
          selected.status != "playing";
      setButtonState(worldBsrYes, allowActions, allowActions);
      setButtonState(worldBsrNo, allowActions, allowActions);
      const bool allowBlock = !worldBsrActionInFlight &&
          !selected.alreadyInstalled && selected.status != "playing";
      setButtonState(worldBsrBlockSelectedButton, allowBlock, allowBlock);
    }
  }

  if (worldBsrStatus && !worldBsrActionInFlight) {
    if (worldBsrClearConfirmation) {
      worldBsrStatus->set_text(StringW("Are you sure you want to clear the entire queue?"));
    } else if (visibleRequests.empty()) {
      const std::string status = worldBsrShowingBlocklist ? "No blocked songs."
          : worldBsrShowingHistory ? "No recent songs."
          : !worldBsrQueueOpen ? "QUEUE CLOSED  /  OPEN QUEUE TO ACCEPT REQUESTS"
          : "QUEUE OPEN  /  Waiting for viewer requests";
      worldBsrStatus->set_text(StringW(status));
    } else {
      const std::string category = worldBsrShowingBlocklist ? " blocked songs"
          : worldBsrShowingHistory ? " saved songs" : " queued requests";
      worldBsrStatus->set_text(StringW(
          "Showing 1 to " + std::to_string(visibleRequests.size()) + " of " +
          std::to_string(visibleRequests.size()) + category));
    }
  }

  if (worldBsrPrevious) worldBsrPrevious->set_interactable(false);
  if (worldBsrNext) worldBsrNext->set_interactable(false);
  if (worldBsrQueueScroll) {
    worldBsrQueueScroll->set_content(worldBsrQueueContent);
    worldBsrQueueScroll->set_viewport(worldBsrQueueViewport);
  }
}

static void ShowBsrQueueTab() {
  worldBsrShowingHistory = false;
  worldBsrShowingBlocklist = false;
  worldBsrClearConfirmation = false;
  worldBsrBlockConfirmation = false;
  worldBsrPage = 0;
  worldBsrSelectedIndex = worldBsrRequests.empty() ? -1 : 0;
  RenderBsrQueuePanel();
}

static void ShowBsrHistoryTab() {
  // On Quest, Recent Songs is the in-memory RiftPulse Requests playlist for
  // this play session, not the remote account history. Installed song files
  // remain in Custom Levels; this ordered list is rebuilt on every launch.
  RefreshBsrRequestsPlaylistLevels();
  worldBsrHistoryRequests = worldBsrPlaylistRequests;
  worldBsrShowingHistory = true;
  worldBsrShowingBlocklist = false;
  worldBsrClearConfirmation = false;
  worldBsrBlockConfirmation = false;
  worldBsrPage = 0;
  worldBsrSelectedIndex = worldBsrHistoryRequests.empty() ? -1 : 0;
  RenderBsrQueuePanel();
}

static void ShowBsrBlocklistTab() {
  worldBsrShowingHistory = false;
  worldBsrShowingBlocklist = true;
  worldBsrClearConfirmation = false;
  worldBsrBlockConfirmation = false;
  worldBsrPage = 0;
  worldBsrSelectedIndex = worldBsrBlocklistRequests.empty() ? -1 : 0;
  RenderBsrQueuePanel();
}

static void RequestClearBsrQueueConfirmation() {
  if (worldBsrActionInFlight) return;
  worldBsrClearConfirmation = !worldBsrClearConfirmation;
  RenderBsrQueuePanel();
}

static void CancelClearBsrQueueConfirmation() {
  worldBsrClearConfirmation = false;
  RenderBsrQueuePanel();
}

static void RequestBlockBsrConfirmation() {
  if (worldBsrActionInFlight || worldBsrShowingHistory || worldBsrShowingBlocklist ||
      worldBsrSelectedIndex < 0 || worldBsrSelectedIndex >= static_cast<int>(worldBsrRequests.size())) return;
  worldBsrBlockConfirmation = true;
  RenderBsrQueuePanel();
}

static void CancelBlockBsrConfirmation() {
  worldBsrBlockConfirmation = false;
  RenderBsrQueuePanel();
}

static void ChangeBsrPanelPage(int delta) {
  const auto& list = worldBsrShowingBlocklist ? worldBsrBlocklistRequests
      : worldBsrShowingHistory ? worldBsrHistoryRequests : worldBsrRequests;
  const int pageSize = std::clamp(static_cast<int>((worldBsrPose.height - 44.0f) / 10.0f), 2, 4);
  const int maxPage = list.empty() ? 0 : static_cast<int>((list.size() - 1) / pageSize);
  worldBsrPage = std::clamp(worldBsrPage + delta, 0, maxPage);
  worldBsrSelectedIndex = list.empty() ? -1 : worldBsrPage * pageSize;
  RenderBsrQueuePanel();
}

static bool EnsureBsrQueuePanel() {
  SwitchBsrPlacementProfileIfNeeded();
  if (worldBsrPanel) return true;
  ResetBsrArtwork();
  if (!HasStableQuestPanelCamera()) return false;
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
  worldBsrPoseAnchor = cameraPosition;
  worldBsrPoseRight = right;
  worldBsrPoseForward = forward;
  worldBsrPoseBasisCaptured = true;
  // Use the headset's level yaw for the new BSR panel. The v5 pose file
  // starts without stale rotation data; after the user moves/turns it, retain
  // its own saved rotation offset relative to this yaw frame.
  const auto cameraRotation = WorldChatHorizontalCameraRotation(cameraTransform);
  const auto configuredRotation = UnityEngine::Quaternion::Euler(worldBsrPose.rotationEuler);
  const auto baseRotation = UnityEngine::Quaternion::op_Multiply(cameraRotation, configuredRotation);
  worldBsrPoseBaseRotation = baseRotation;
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
  const auto bsrPanelColor = UnityEngine::Color(0.008f, 0.012f, 0.028f, 1.0f);
  ApplyQuestDarkBackground(worldBsrPanel->get_gameObject(), bsrPanelColor);
  ApplyQuestPrefabBackground(worldBsrPanel->get_transform(), bsrPanelColor);
  auto* bsrSurface = CreateWorldChatLockPart(worldBsrPanel->get_rectTransform(),
      "RiftPulse Quest BSR Glass Surface", UnityEngine::Vector2(worldBsrPose.width, worldBsrPose.height),
      UnityEngine::Vector2(0.0f, 0.0f));
  if (bsrSurface) {
    bsrSurface->set_color(UnityEngine::Color(0.008f, 0.012f, 0.028f, 1.0f));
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
  worldBsrHeader = CreateBsrPanelText(root, "RiftPulse BSR Title", "RiftPulse",
      4.2f, {0.0f, worldBsrPose.height * 0.5f - 5.0f},
      {worldBsrPose.width * 0.65f, 7.0f}, TMPro::TextAlignmentOptions::Center);

  worldBsrQueueTab = CreateBsrPanelButton(root, "BACK",
      {worldBsrPose.width * 0.42f, worldBsrPose.height * 0.5f - 5.0f},
      {worldBsrPose.width * 0.13f, worldBsrPose.height * 0.065f},
      []() { ShowBsrQueueTab(); });
  SetBsrPanelButtonTint(worldBsrQueueTab, UnityEngine::Color(0.08f, 0.28f, 0.48f, 1.0f));

  worldBsrDetailSurface = CreateWorldChatLockPart(
      root, "RiftPulse BSR Detail Card",
      UnityEngine::Vector2(worldBsrPose.width * 0.88f, worldBsrPose.height * 0.22f),
      UnityEngine::Vector2(0.0f, -1.0f));
  if (worldBsrDetailSurface) {
    worldBsrDetailSurface->set_color(UnityEngine::Color(0.018f, 0.032f, 0.058f, 1.0f));
    worldBsrDetailSurface->set_raycastTarget(false);
    auto* detailImageView = worldBsrDetailSurface->GetComponent<HMUI::ImageView*>();
    if (detailImageView) {
      detailImageView->set_useScriptableObjectColors(false);
      detailImageView->set_gradient(false);
      detailImageView->set_color0(UnityEngine::Color(0.018f, 0.032f, 0.058f, 1.0f));
      detailImageView->set_color1(UnityEngine::Color(0.018f, 0.032f, 0.058f, 1.0f));
    }
  }

  worldBsrArtwork = CreateBsrPanelArtwork(root);
  worldBsrDetail = CreateBsrPanelText(root, "RiftPulse BSR Details",
      "SELECT A REQUEST\n\nChoose a song to review it.",
      2.15f, {0.0f, -1.0f},
      {worldBsrPose.width * 0.84f, worldBsrPose.height * 0.22f},
      TMPro::TextAlignmentOptions::Left);
  worldBsrStatus = CreateBsrPanelText(root, "RiftPulse BSR Status",
      "Connecting to your live queue...", 1.65f,
      {0.0f, -worldBsrPose.height * 0.5f + 6.8f},
      {worldBsrPose.width - 14.0f, 2.8f}, TMPro::TextAlignmentOptions::Center);
  worldBsrHandleLabel = CreateBsrPanelText(root, "RiftPulse BSR Grab Label",
      "DRAG TO MOVE", 1.65f,
      {0.0f, -worldBsrPose.height * 0.5f + 2.2f},
      {70.0f, 3.5f}, TMPro::TextAlignmentOptions::Center);
  if (worldBsrHandleLabel)
    worldBsrHandleLabel->set_color(UnityEngine::Color(0.80f, 0.90f, 1.0f, 1.0f));

  worldBsrClearQueueButton = CreateBsrPanelButton(root, "CLEAR QUEUE",
      {-worldBsrPose.width * 0.36f, worldBsrPose.height * 0.35f},
      {worldBsrPose.width * 0.19f, worldBsrPose.height * 0.075f},
      []() { RequestClearBsrQueueConfirmation(); });
  worldBsrHistoryTab = CreateBsrPanelButton(root, "RECENT SONGS",
      {-worldBsrPose.width * 0.12f, worldBsrPose.height * 0.35f},
      {worldBsrPose.width * 0.19f, worldBsrPose.height * 0.075f},
      []() { ShowBsrHistoryTab(); });
  worldBsrQueueToggleButton = CreateBsrPanelButton(root, "CLOSE QUEUE",
      {worldBsrPose.width * 0.12f, worldBsrPose.height * 0.35f},
      {worldBsrPose.width * 0.19f, worldBsrPose.height * 0.075f},
      []() { ToggleBsrQueueOpen(); });
  worldBsrBlocklistButton = CreateBsrPanelButton(root, "BLOCKLIST",
      {worldBsrPose.width * 0.36f, worldBsrPose.height * 0.35f},
      {worldBsrPose.width * 0.19f, worldBsrPose.height * 0.075f},
      []() { ShowBsrBlocklistTab(); });

  // PCVR's request list occupies the left pane and scrolls independently from
  // the selected-song details/actions on the right.
  auto* viewportImage = CreateWorldChatLockPart(
      root, "RiftPulse BSR Queue Viewport",
      UnityEngine::Vector2(worldBsrPose.width * 0.94f, worldBsrPose.height * 0.53f),
      UnityEngine::Vector2(0.0f, -worldBsrPose.height * 0.005f));
  if (viewportImage) {
    viewportImage->set_color(UnityEngine::Color(0.025f, 0.04f, 0.075f, 1.0f));
    viewportImage->set_raycastTarget(true);
    auto* viewportView = viewportImage->GetComponent<HMUI::ImageView*>();
    if (viewportView) {
      viewportView->set_useScriptableObjectColors(false);
      viewportView->set_gradient(false);
      viewportView->set_color0(UnityEngine::Color(0.025f, 0.04f, 0.075f, 1.0f));
      viewportView->set_color1(UnityEngine::Color(0.025f, 0.04f, 0.075f, 1.0f));
    }
    worldBsrQueueViewport = viewportImage->GetComponent<UnityEngine::RectTransform*>();
    auto* mask = viewportImage->get_gameObject()->AddComponent<UnityEngine::UI::Mask*>();
    if (mask) mask->set_showMaskGraphic(false);
    worldBsrQueueScroll = viewportImage->get_gameObject()->AddComponent<UnityEngine::UI::ScrollRect*>();
    if (worldBsrQueueScroll) {
      worldBsrQueueScroll->set_horizontal(false);
      worldBsrQueueScroll->set_vertical(true);
      worldBsrQueueScroll->set_scrollSensitivity(20.0f);
      worldBsrQueueScroll->set_inertia(true);
      worldBsrQueueScroll->set_viewport(worldBsrQueueViewport);
    }
  }

  ArrayW<System::Type*> queueContentTypes{
      static_cast<System::Type*>(csTypeOf(UnityEngine::RectTransform*)),
      static_cast<System::Type*>(csTypeOf(UnityEngine::UI::VerticalLayoutGroup*)),
      static_cast<System::Type*>(csTypeOf(UnityEngine::UI::LayoutElement*))
  };
  auto* queueContentObject = UnityEngine::GameObject::New_ctor(
      StringW("RiftPulse BSR Queue Content"), queueContentTypes);
  if (queueContentObject && worldBsrQueueViewport) {
    worldBsrQueueContent = queueContentObject->GetComponent<UnityEngine::RectTransform*>();
    auto* queueLayout = queueContentObject->GetComponent<UnityEngine::UI::VerticalLayoutGroup*>();
    if (worldBsrQueueContent && queueLayout) {
      worldBsrQueueContent->SetParent(worldBsrQueueViewport, false);
      worldBsrQueueContent->set_anchorMin(UnityEngine::Vector2(0.0f, 1.0f));
      worldBsrQueueContent->set_anchorMax(UnityEngine::Vector2(1.0f, 1.0f));
      worldBsrQueueContent->set_pivot(UnityEngine::Vector2(0.5f, 1.0f));
      worldBsrQueueContent->set_anchoredPosition(UnityEngine::Vector2(0.0f, 0.0f));
      worldBsrQueueContent->set_sizeDelta(UnityEngine::Vector2(0.0f, worldBsrPose.height * 0.53f));
      queueLayout->set_spacing(0.8f);
      queueLayout->set_childControlWidth(true);
      queueLayout->set_childControlHeight(false);
      queueLayout->set_childForceExpandWidth(true);
      queueLayout->set_childForceExpandHeight(false);
      queueLayout->set_padding(UnityEngine::RectOffset::New_ctor(1, 1, 1, 1));
      auto* contentElement = queueContentObject->GetComponent<UnityEngine::UI::LayoutElement*>();
      if (contentElement) {
        contentElement->set_flexibleWidth(0.0f);
        contentElement->set_flexibleHeight(0.0f);
      }
      if (worldBsrQueueScroll)
        worldBsrQueueScroll->set_content(worldBsrQueueContent);
    }
  }

  worldBsrPrevious = nullptr;
  worldBsrNext = nullptr;
  worldBsrRefresh = CreateBsrPanelButton(root, "REFRESH QUEUE",
      {worldBsrPose.width * 0.375f, -worldBsrPose.height * 0.385f},
      {worldBsrPose.width * 0.225f, worldBsrPose.height * 0.075f},
      []() { RefreshBsrQueuePanel(); });
  worldBsrYes = CreateBsrPanelButton(root, "YES  /  DOWNLOAD",
      {-worldBsrPose.width * 0.375f, -worldBsrPose.height * 0.385f},
      {worldBsrPose.width * 0.225f, worldBsrPose.height * 0.075f}, []() {
        if (worldBsrClearConfirmation) { ConfirmClearBsrQueue(); return; }
        if (worldBsrBlockConfirmation) { worldBsrBlockConfirmation = false; BlockSelectedBsrRequest(); return; }
        if (worldBsrShowingBlocklist) { UnblockSelectedBsrSong(); return; }
        ApproveBsrPanelRequest();
      });
  worldBsrNo = CreateBsrPanelButton(root, "NO  /  REMOVE",
      {-worldBsrPose.width * 0.125f, -worldBsrPose.height * 0.385f},
      {worldBsrPose.width * 0.225f, worldBsrPose.height * 0.075f}, []() {
        if (worldBsrClearConfirmation) { CancelClearBsrQueueConfirmation(); return; }
        if (worldBsrBlockConfirmation) { CancelBlockBsrConfirmation(); return; }
        if (worldBsrShowingBlocklist) { ShowBsrQueueTab(); return; }
        RejectBsrPanelRequest();
      });
  worldBsrBlockSelectedButton = CreateBsrPanelButton(root, "BLOCK",
      {worldBsrPose.width * 0.125f, -worldBsrPose.height * 0.385f},
      {worldBsrPose.width * 0.225f, worldBsrPose.height * 0.075f},
      []() { RequestBlockBsrConfirmation(); });

  SetBsrPanelButtonTint(worldBsrClearQueueButton, UnityEngine::Color(0.42f, 0.08f, 0.10f, 1.0f));
  SetBsrPanelButtonTint(worldBsrHistoryTab, UnityEngine::Color(0.30f, 0.15f, 0.08f, 1.0f));
  SetBsrPanelButtonTint(worldBsrQueueToggleButton, UnityEngine::Color(0.30f, 0.30f, 0.34f, 1.0f));
  SetBsrPanelButtonTint(worldBsrBlocklistButton, UnityEngine::Color(0.30f, 0.08f, 0.12f, 1.0f));
  SetBsrPanelButtonTint(worldBsrRefresh, UnityEngine::Color(0.075f, 0.16f, 0.29f, 1.0f));
  SetBsrPanelButtonTint(worldBsrYes, UnityEngine::Color(0.055f, 0.25f, 0.19f, 1.0f));
  SetBsrPanelButtonTint(worldBsrNo, UnityEngine::Color(0.28f, 0.075f, 0.12f, 1.0f));
  SetBsrPanelButtonTint(worldBsrBlockSelectedButton, UnityEngine::Color(0.55f, 0.10f, 0.14f, 1.0f));  // Keep the native drag collider but hide the prefab's bright mesh.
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
  worldBsrDetailSurface = nullptr;
  worldBsrQueueViewport = nullptr;
  worldBsrQueueContent = nullptr;
  worldBsrQueueScroll = nullptr;
  worldBsrQueueTab = nullptr;
  worldBsrHistoryTab = nullptr;
  worldBsrClearQueueButton = nullptr;
  worldBsrQueueToggleButton = nullptr;
  worldBsrBlocklistButton = nullptr;
  worldBsrRefresh = nullptr;
  worldBsrPrevious = nullptr;
  worldBsrNext = nullptr;
  worldBsrYes = nullptr;
  worldBsrNo = nullptr;
  worldBsrBlockSelectedButton = nullptr;
  worldBsrRoot = nullptr;
  worldBsrPrevious = nullptr;
  worldBsrNext = nullptr;
  worldBsrRefresh = nullptr;
  worldBsrYes = nullptr;
  worldBsrNo = nullptr;
  worldBsrClearQueueButton = nullptr;
  worldBsrQueueToggleButton = nullptr;
  worldBsrBlocklistButton = nullptr;
  worldBsrBlockSelectedButton = nullptr;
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
        const std::regex queueOpenRegex("\"queueOpen\"\\s*:\\s*(true|false)");
        std::smatch queueOpenMatch;
        if (std::regex_search(body, queueOpenMatch, queueOpenRegex))
          worldBsrQueueOpen = queueOpenMatch[1].str() == "true";
        const auto requestsMarker = body.find("\"requests\"");
        const auto arrayStart = requestsMarker == std::string::npos
            ? std::string::npos : body.find('[', requestsMarker);
        const auto arrayEnd = arrayStart == std::string::npos
            ? std::string::npos : BsrFindJsonArrayEnd(body, arrayStart);
        if (arrayEnd == std::string::npos) {
          SetBsrPanelStatus("RiftPulse returned an invalid queue response.");
          return;
        }
        const auto& previousList = worldBsrShowingBlocklist ? worldBsrBlocklistRequests
            : worldBsrShowingHistory ? worldBsrHistoryRequests : worldBsrRequests;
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
        std::vector<BsrQueueRequest> blocklist;
        const auto blocklistMarker = body.find("\"blocklist\"");
        const auto blocklistStart = blocklistMarker == std::string::npos
            ? std::string::npos : body.find('[', blocklistMarker);
        const auto blocklistEnd = blocklistStart == std::string::npos
            ? std::string::npos : BsrFindJsonArrayEnd(body, blocklistStart);
        if (blocklistEnd != std::string::npos) {
          size_t blocklistCursor = blocklistStart + 1;
          while (blocklistCursor < blocklistEnd && blocklist.size() < 500) {
            while (blocklistCursor < blocklistEnd &&
                (std::isspace(static_cast<unsigned char>(body[blocklistCursor])) || body[blocklistCursor] == ',')) ++blocklistCursor;
            if (blocklistCursor >= blocklistEnd || body[blocklistCursor] == ']') break;
            if (body[blocklistCursor] != '{') { ++blocklistCursor; continue; }
            const auto objectEnd = FindMatchingJsonObjectEnd(body, blocklistCursor);
            if (objectEnd == std::string::npos || objectEnd > blocklistEnd) break;
            const auto object = body.substr(blocklistCursor, objectEnd - blocklistCursor + 1);
            blocklistCursor = objectEnd + 1;
            BsrQueueRequest item;
            item.id = ReadJsonStringField(object, "id");
            item.key = ReadJsonStringField(object, "beatsaverKey");
            item.song = ReadJsonStringField(object, "songName");
            item.status = "blocked";
            if (!item.key.empty()) blocklist.push_back(std::move(item));
          }
        }
        const bool requestListChanged = !BsrRequestListsEqual(worldBsrRequests, next);
        const bool historyListChanged = !BsrRequestListsEqual(worldBsrHistoryRequests, history);
        const bool blocklistChanged = !BsrRequestListsEqual(worldBsrBlocklistRequests, blocklist);
        const bool queueUiChanged = requestListChanged || historyListChanged || blocklistChanged;
        worldBsrRequests = std::move(next);
        worldBsrHistoryRequests = std::move(history);
        worldBsrBlocklistRequests = std::move(blocklist);
        const auto& visible = worldBsrShowingBlocklist ? worldBsrBlocklistRequests
            : worldBsrShowingHistory ? worldBsrHistoryRequests : worldBsrRequests;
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

static std::string BsrEscapeJsonString(const std::string& value) {
  std::string result;
  result.reserve(value.size() + 8);
  for (unsigned char ch : value) {
    switch (ch) {
      case '"': result += "\\\""; break;
      case '\\': result += "\\\\"; break;
      case '\n': result += "\\n"; break;
      case '\r': result += "\\r"; break;
      case '\t': result += "\\t"; break;
      default:
        if (ch >= 0x20) result.push_back(static_cast<char>(ch));
        break;
    }
  }
  return result;
}

static void SendBsrControlRequest(const std::string& method, const std::string& path,
    const std::string& body, std::function<void(bool, const std::string&)> completion) {
  auto* request = CreateHttpRequest(method, std::string(API_BASE) + path, body, deviceCredential);
  if (!request) {
    completion(false, "Could not create the BSR control request.");
    return;
  }
  const auto callback = completion;
  if (!SendAsync(request, [callback](int64_t code, const std::string& response) {
        if (code < 200 || code >= 300) {
          auto message = ReadJsonStringField(response, "message");
          if (message.empty()) message = "BSR control failed (HTTP " + std::to_string(code) + ").";
          callback(false, message);
          return;
        }
        callback(true, response);
      })) {
    completion(false, "Could not start the BSR control request.");
  }
}

static void ToggleBsrQueueOpen() {
  if (worldBsrActionInFlight || !isPaired || deviceCredential.empty()) return;
  const bool nextOpen = !worldBsrQueueOpen;
  worldBsrActionInFlight = true;
  requestInFlight = true;
  SetBsrPanelStatus(nextOpen ? "Opening the song request queue..." : "Closing the song request queue...");
  SendBsrControlRequest("PATCH", "/device/song-requests/settings",
      std::string("{\"queueOpen\":") + (nextOpen ? "true}" : "false}"),
      [nextOpen](bool success, const std::string& message) {
        requestInFlight = false;
        worldBsrActionInFlight = false;
        if (!success) {
          SetBsrPanelStatus("Could not change queue state: " + message);
          RenderBsrQueuePanel();
          return;
        }
        worldBsrQueueOpen = nextOpen;
        SetBsrPanelStatus(nextOpen ? "Queue is open. New song requests are accepted."
                                   : "Queue is closed. Incoming BSR requests are being blocked.");
        RenderBsrQueuePanel();
      });
}

static void ConfirmClearBsrQueue() {
  if (worldBsrActionInFlight || !isPaired || deviceCredential.empty()) return;
  worldBsrClearConfirmation = false;
  worldBsrActionInFlight = true;
  requestInFlight = true;
  SetBsrPanelStatus("Clearing all active song requests...");
  SendBsrControlRequest("DELETE", "/device/song-requests/queue", "",
      [](bool success, const std::string& message) {
        requestInFlight = false;
        worldBsrActionInFlight = false;
        if (!success) {
          SetBsrPanelStatus("Could not clear the queue: " + message);
        } else {
          worldBsrRequests.clear();
          worldBsrSelectedIndex = -1;
          worldBsrPage = 0;
          SetBsrPanelStatus("All active song requests were cleared.");
        }
        RenderBsrQueuePanel();
      });
}

static void BlockSelectedBsrRequest() {
  if (worldBsrActionInFlight || worldBsrShowingHistory || worldBsrShowingBlocklist ||
      worldBsrSelectedIndex < 0 ||
      worldBsrSelectedIndex >= static_cast<int>(worldBsrRequests.size())) return;
  const auto item = worldBsrRequests[static_cast<size_t>(worldBsrSelectedIndex)];
  if (item.key.empty()) {
    SetBsrPanelStatus("This request does not have a valid BeatSaver key.");
    return;
  }
  worldBsrActionInFlight = true;
  requestInFlight = true;
  SetBsrPanelStatus("Blocking " + item.song + " and removing it from the queue...");
  const auto body = std::string("{\"beatsaverKey\":\"") + BsrEscapeJsonString(item.key) +
      "\",\"songName\":\"" + BsrEscapeJsonString(item.song) +
      "\",\"songRequestId\":\"" + BsrEscapeJsonString(item.id) + "\"}";
  SendBsrControlRequest("POST", "/device/song-requests/blocklist", body,
      [item](bool success, const std::string& message) {
        requestInFlight = false;
        worldBsrActionInFlight = false;
        if (!success) {
          SetBsrPanelStatus("Could not block this song: " + message);
        } else {
          worldBsrRequests.erase(std::remove_if(worldBsrRequests.begin(), worldBsrRequests.end(),
              [&item](const BsrQueueRequest& queued) { return queued.key == item.key; }),
              worldBsrRequests.end());
          BsrQueueRequest blocked = item;
          blocked.status = "blocked";
          const auto existing = std::find_if(worldBsrBlocklistRequests.begin(), worldBsrBlocklistRequests.end(),
              [&blocked](const BsrQueueRequest& entry) { return entry.key == blocked.key; });
          if (existing == worldBsrBlocklistRequests.end()) worldBsrBlocklistRequests.push_back(blocked);
          worldBsrSelectedIndex = -1;
          SetBsrPanelStatus("Song blocked. Future requests for this BeatSaver map will be rejected.");
        }
        RenderBsrQueuePanel();
        worldBsrNextPoll = 0.0f;
      });
}

static void UnblockSelectedBsrSong() {
  if (worldBsrActionInFlight || worldBsrSelectedIndex < 0 ||
      worldBsrSelectedIndex >= static_cast<int>(worldBsrBlocklistRequests.size())) return;
  const auto item = worldBsrBlocklistRequests[static_cast<size_t>(worldBsrSelectedIndex)];
  if (item.key.empty()) return;
  worldBsrActionInFlight = true;
  requestInFlight = true;
  SendBsrControlRequest("DELETE", "/device/song-requests/blocklist/" + item.key, "",
      [item](bool success, const std::string& message) {
        requestInFlight = false;
        worldBsrActionInFlight = false;
        if (success) {
          worldBsrBlocklistRequests.erase(std::remove_if(worldBsrBlocklistRequests.begin(),
              worldBsrBlocklistRequests.end(), [&item](const BsrQueueRequest& entry) {
                return entry.key == item.key;
              }), worldBsrBlocklistRequests.end());
          SetBsrPanelStatus("Song unblocked. Viewers may request it again.");
        } else {
          SetBsrPanelStatus("Could not unblock this song: " + message);
        }
        RenderBsrQueuePanel();
      });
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
  pendingBsrNextRetryAt = pendingBsrLibraryRefreshStartedAt + 3.0f;

  // A successful download writes the song files immediately. SongCore's
  // heavyweight song/pack indexing is postponed until the player is back in
  // the lobby instead of running during active gameplay.
  if (!IsBsrGameplayScene()) {
    if (RequestBsrSongCoreRefresh())
      pendingBsrNextRetryAt = pendingBsrLibraryRefreshStartedAt + 3.0f;
  } else {
    SetBsrPanelStatus("Song installed. SongCore will index it when you return to the lobby.");
    return;
  }
  SetBsrPanelStatus("Song installed. Refreshing your Quest song library...");
}

static void PollBsrLibraryRefresh() {
  if (!pendingBsrLibraryRefresh || IsBsrGameplayScene()) return;
  const float now = UnityEngine::Time::get_realtimeSinceStartup();
  try {
    // If the download happened during gameplay, begin SongCore indexing only
    // now that the lobby is stable. Retry at a low cadence, never every frame.
    if (!pendingBsrSongRefresh.valid() &&
        !SongCore::API::Loading::AreSongsRefreshing() &&
        now >= pendingBsrNextRetryAt) {
      const bool started = RequestBsrSongCoreRefresh();
      pendingBsrNextRetryAt = now + 3.0f;
      if (started && pendingBsrSongRefresh.valid()) return;
      if (SongCore::API::Loading::AreSongsRefreshing()) return;
      return;
    }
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
    // Playlist publication performs one RefreshLevelPacks after the final list is assigned.
    cachedBsrInstalledLevels.clear();
    cachedBsrInstalledLevelsAt = -1000.0f;
    cachedBsrInstalledLevelsInitialized = false;
    pendingBsrLibraryRefresh = false;
    // SongCore refresh may replace its repository and level objects. Recreate
    // the session pack, then resolve every session request against fresh levels.
    worldBsrRequestsPack = nullptr;
    worldBsrPlaylistPackCreated = false;
    worldBsrPlaylistLevels.clear();
    if (AddBsrRequestToPlaylist(pendingBsrLibraryRequest)) {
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
  if (worldBsrClearConfirmation) { CancelClearBsrQueueConfirmation(); return; }
  if (worldBsrShowingBlocklist) { ShowBsrQueueTab(); return; }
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
  if (worldBsrClearConfirmation) { ConfirmClearBsrQueue(); return; }
  if (worldBsrShowingBlocklist) { UnblockSelectedBsrSong(); return; }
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

static bool questMenuRuntimeStarted = false;

static void StartQuestMenuRuntime() {
  if (questMenuRuntimeStarted) { pairingResumePending = false; return; }
  if (!pairingResumePending) return;
  questMenuRuntimeStarted = true;
  try {
    // Register optional Unity types and create the pairing response driver
    // only after the player opens RiftPulse, not during mod-loader startup.
    custom_types::Register::AutoRegister();
    EnsureBsrPanelDriver();
    if (!worldBsrDriverObject) {
      pairingResumePending = false;
      SetStatus("Could not start the RiftPulse device-link service. Reopen the menu to retry.");
      return;
    }
    // A fresh install has no saved pairing challenge to recover. Skipping the
    // resume POST keeps the shared HTTP slot free so Generate works immediately.
    std::string savedCode;
    std::string savedChallengeId;
    if (!LoadPairingState(savedCode, savedChallengeId)) {
      pairingResumePending = false;
      SetStatus("Generate a five-digit code to connect this headset.");
      return;
    }
    ResumePairing();
  } catch (...) {
    pairingResumePending = false;
    SetStatus("The RiftPulse device-link service could not start. The main menu is still available.");
  }
}

static void ShowBsrQueuePanel() {
  if (!moduleInstalledBsr) { SetStatus("The Song Requests module is not installed."); return; }
  if (!moduleInstalledBsr || !bsrEnabled) {
    SetStatus("Install and enable the RiftPulse Song Requests module to open the queue.");
    return;
  }
  try {
    custom_types::Register::AutoRegister();
    worldBsrShowingHistory = false;
    worldBsrPanelReadyAt = 0.0f;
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
  worldBsrPoseBasisCaptured = false;
  if (worldBsrPanel && worldBsrPanel->get_gameObject())
    UnityEngine::Object::Destroy(worldBsrPanel->get_gameObject());
  worldBsrPanel = nullptr;
  worldBsrHeader = nullptr;
  worldBsrDetail = nullptr;
  worldBsrStatus = nullptr;
  worldBsrHandleLabel = nullptr;
  worldBsrSurfaceRect = nullptr;
  worldBsrDetailSurface = nullptr;
  worldBsrQueueViewport = nullptr;
  worldBsrQueueContent = nullptr;
  worldBsrQueueScroll = nullptr;
  worldBsrQueueTab = nullptr;
  worldBsrHistoryTab = nullptr;
  worldBsrClearQueueButton = nullptr;
  worldBsrQueueToggleButton = nullptr;
  worldBsrBlocklistButton = nullptr;
  worldBsrRefresh = nullptr;
  worldBsrPrevious = nullptr;
  worldBsrNext = nullptr;
  worldBsrYes = nullptr;
  worldBsrNo = nullptr;
  worldBsrBlockSelectedButton = nullptr;
  worldBsrRoot = nullptr;
  worldBsrRefresh = nullptr;
  worldBsrPrevious = nullptr;
  worldBsrNext = nullptr;
  worldBsrYes = nullptr;
  worldBsrNo = nullptr;
  worldBsrQueueTab = nullptr;
  worldBsrHistoryTab = nullptr;
  worldBsrClearQueueButton = nullptr;
  worldBsrQueueToggleButton = nullptr;
  worldBsrBlocklistButton = nullptr;
  worldBsrBlockSelectedButton = nullptr;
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

static void EnsureQuestFloatingPanelFonts() {
  auto* font = ResolveWorldChatFont();
  if (!font) return;
  const auto applyFont = [font](TMPro::TextMeshProUGUI* label) {
    if (!label) return;
    label->set_font(font);
    label->set_enabled(true);
    auto object = label->get_gameObject();
    if (object) object->SetActive(true);
  };
  applyFont(worldChatTitleText);
  applyFont(worldChatText);
  applyFont(worldChatHandleLabel);
  applyFont(worldBsrHeader);
  applyFont(worldBsrDetail);
  applyFont(worldBsrStatus);
}
void RiftPulse::BsrPanelDriver::Update() {
  EnsureQuestFloatingPanelFonts();
  if (moduleInstalledBsr && bsrEnabled) SwitchBsrPlacementProfileIfNeeded();
  UpdatePairingAutoPoll();
  // Chat and BSR share the device HTTP client; always drain completed callbacks
  // before either module checks its own in-flight state.
  DispatchPendingHttpResponse(nullptr);

  const float settingsNow = UnityEngine::Time::get_realtimeSinceStartup();
  if (isPaired && questModuleSettingsLoaded && moduleSettingsRetryAt > 0.0f &&
      settingsNow >= moduleSettingsRetryAt && !requestInFlight) {
    moduleSettingsRetryAt = settingsNow + 30.0f;
    LoadModuleSettings();
  }
  if (bsrRulesSavePending && settingsNow >= bsrRulesSaveAt && isPaired && !requestInFlight) {
    bsrRulesSavePending = false;
    SaveBsrSettings(false);
  }

  // The persistent BSR driver also services chat and audio; buttons only set request flags.
  UpdateWorldChatRuntime();
  EnsureQuestFloatingPanelFonts();
  TryScheduleQuestPanelStartup();
  if (!moduleInstalledBsr || !bsrEnabled) return;

  const float now = UnityEngine::Time::get_realtimeSinceStartup();

  // UpdateWorldChatRuntime above owns the shared Chat/Audio feed loop.
  // Do not invoke its stateful Audio poller twice in the same frame.
  if (isPaired) {
    if (worldChatRequestInFlight && worldChatRequestStartedAt > 0.0f &&
        now - worldChatRequestStartedAt > 70.0f) {
      RecoverStaleHttpRequest();
      worldChatRequestInFlight = false;
      worldChatRequestStartedAt = 0.0f;
      worldChatNextPoll = now;
      SetWorldChatText("Chat feed timed out. Reconnecting...");
    }
    if (now >= worldChatNextPoll) {
      worldChatNextPoll = now + 3.0f;
      PollWorldChatPanel();
    }
  }

  PollBsrInstallTask();
  PollBsrLibraryRefresh();
  PollBsrArtworkRequest();
  PollBsrRowArtworkRequests();
  PollBsrMapMetadataQueue();

  // Retry any session collection entries that were not resolvable during the
  // first SongCore index pass (some existing maps appear a little later).
  // Retry song-key resolution only in the lobby. Updating SongCore's level
  // pack model during a running song can cause avoidable frame spikes.
  static float nextPlaylistResolveAt = 0.0f;
  if (!IsBsrGameplayScene() && !worldBsrPlaylistRequests.empty() &&
      now >= nextPlaylistResolveAt) {
    nextPlaylistResolveAt = now + 15.0f;
    RefreshBsrRequestsPlaylistLevels();
  }
  if (!IsBsrGameplayScene() && worldBsrPlaylistSyncPending &&
      SongCore::API::Loading::AreSongsLoaded() &&
      !SongCore::API::Loading::AreSongsRefreshing()) {
    SetBsrRequestsPlaylistLevels(worldBsrPlaylistLevels);
  }

  if (!worldBsrPanelRequested) return;
  // Do not build the large floating queue while Beat Saber is still replacing
  // its song scene and XR camera.
  if (!worldBsrPanel && now < worldBsrPanelReadyAt) return;
  if (!worldBsrPanel && !EnsureBsrQueuePanel()) return;
  if (worldBsrPanel) worldBsrPanel->get_gameObject()->SetActive(bsrEnabled);
  EnsureQuestFloatingPanelFonts();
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

