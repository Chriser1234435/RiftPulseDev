#include "scotland2/shared/modloader.h"
#include <dlfcn.h>
#include <cstdio>
#include <cstring>
#include <string>

namespace {
using RegisterModuleFn = bool (*)(char const*);
using RequireModFn = CLoadResultEnum (*)(CModInfo*, CMatchType);
using GetModFn = CModResult (*)(CModInfo*, CMatchType);

void* FindScotland2Handle() noexcept {
    // Scotland2 is already loaded before late_load. Resolve its C API dynamically
    // so optional module DSOs do not contain unresolved direct loader imports.
    void* handle = dlopen("libsl2.so", RTLD_NOW | RTLD_NOLOAD);
    if (handle) return handle;

    handle = dlopen("libsl2.so", RTLD_NOW);
    if (handle) return handle;

    // Some Android linker namespaces do not search the loader's private directory
    // by basename. Recover the exact mapped path and reopen that same DSO.
    FILE* maps = std::fopen("/proc/self/maps", "r");
    if (!maps) return nullptr;
    char line[4096];
    while (std::fgets(line, sizeof(line), maps)) {
        if (!std::strstr(line, "libsl2.so")) continue;
        char* path = std::strchr(line, '/');
        if (!path) continue;
        std::string fullPath(path);
        while (!fullPath.empty() &&
               (fullPath.back() == '\n' || fullPath.back() == '\r' || fullPath.back() == ' '))
            fullPath.pop_back();
        handle = dlopen(fullPath.c_str(), RTLD_NOW);
        if (handle) break;
    }
    std::fclose(maps);
    return handle;
}

void RegisterWithCore(char const* moduleId) noexcept {
    void* loader = FindScotland2Handle();
    if (!loader) return;

    auto requireMod = reinterpret_cast<RequireModFn>(
        dlsym(loader, "modloader_require_mod"));
    auto getMod = reinterpret_cast<GetModFn>(
        dlsym(loader, "modloader_get_mod"));
    if (!getMod) return;

    CModInfo coreInfo{"riftpulse", "0.7.9", 0};
    if (requireMod) (void)requireMod(&coreInfo, MatchType_IdOnly);

    CModResult core = getMod(&coreInfo, MatchType_IdOnly);
    if (!core.handle) return;

    auto registerModule = reinterpret_cast<RegisterModuleFn>(
        dlsym(core.handle, "RiftPulseCoreRegisterModule"));
    if (registerModule) (void)registerModule(moduleId);
}
}

extern "C" __attribute__((visibility("default")))
void setup(CModInfo* info) noexcept {
    if (info) *info = CModInfo{"riftpulse-audio", "0.7.9", 700009};
}

extern "C" __attribute__((visibility("default")))
void late_load() noexcept {
    RegisterWithCore("audio");
}
