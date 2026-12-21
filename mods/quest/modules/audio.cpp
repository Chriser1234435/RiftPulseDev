#include "scotland2/shared/modloader.h"
#include <dlfcn.h>
#include <android/log.h>

namespace {
constexpr const char* kModuleId = "riftpulse-audio";
constexpr const char* kModuleVersion = "0.7.0";
constexpr const char* kCoreId = "riftpulse";
using RegisterFunction = bool (*)(const char*) noexcept;
}
extern "C" __attribute__((visibility("default")))
void setup(CModInfo* info) noexcept {
  if (!info) return;
  info->id = kModuleId;
  info->version = kModuleVersion;
  info->version_long = 0;
}
extern "C" __attribute__((visibility("default")))
void late_load() noexcept {
  CModInfo coreInfo{kCoreId, kModuleVersion, 0};
  const auto core = modloader_get_mod(&coreInfo, MatchType_IdOnly);
  if (!core.handle) {
    __android_log_print(ANDROID_LOG_ERROR, "RiftPulse", "%s could not find RiftPulse Core.", kModuleId);
    return;
  }
  auto registerModule = reinterpret_cast<RegisterFunction>(
      dlsym(core.handle, "RiftPulseCoreRegisterModule"));
  if (!registerModule || !registerModule("audio")) {
    __android_log_print(ANDROID_LOG_ERROR, "RiftPulse", "%s could not register with RiftPulse Core.", kModuleId);
    return;
  }
  __android_log_print(ANDROID_LOG_INFO, "RiftPulse", "%s registered with RiftPulse Core.", kModuleId);
}