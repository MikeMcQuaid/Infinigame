// SteamVR owns the keyboard. A private overlay receives its events without
// consuming controller or compositor events from the game's OpenXR session.
#include "openvr_capi.h"
#include <stdio.h>

__declspec(dllimport) uint32_t VR_InitInternal(EVRInitError *, EVRApplicationType);
__declspec(dllimport) intptr_t VR_GetGenericInterface(const char *, EVRInitError *);
__declspec(dllimport) void VR_ShutdownInternal(void);

static struct VR_IVROverlay_FnTable *overlay;
static VROverlayHandle_t handle;
static int opened;

__declspec(dllexport) void CloseKeyboard(void)
{
    if (!overlay) return;
    if (handle) {
        if (opened) overlay->HideKeyboard();
        opened = 0;
        overlay->DestroyOverlay(handle);
        handle = 0;
    }
    overlay = NULL;
    VR_ShutdownInternal();
}

__declspec(dllexport) int OpenKeyboard(char *title, char *initial, int limit)
{
    CloseKeyboard();
    EVRInitError error;
    VR_InitInternal(&error, EVRApplicationType_VRApplication_Overlay);
    if (error) return 0;
    char version[64];
    snprintf(version, sizeof(version), "FnTable:%s", IVROverlay_Version);
    overlay = (void *)VR_GetGenericInterface(version, &error);
    if (error || !overlay) {
        overlay = NULL;
        VR_ShutdownInternal();
        return 0;
    }
    if (overlay->CreateOverlay("com.mikemcquaid.infinigame.keyboard", "Infinigame", &handle) ||
        overlay->ShowKeyboardForOverlay(handle, EGamepadTextInputMode_k_EGamepadTextInputModeNormal,
            EGamepadTextInputLineMode_k_EGamepadTextInputLineModeSingleLine, EKeyboardFlags_KeyboardFlag_Modal, title, limit, initial, 0)) {
        CloseKeyboard();
        return 0;
    }
    opened = 1;
    return 1;
}

__declspec(dllexport) int PollKeyboard(char *text, uint32_t length)
{
    struct VREvent_t event;
    while (handle && overlay->PollNextOverlayEvent(handle, &event, sizeof(event))) {
        if (event.eventType == EVREventType_VREvent_KeyboardDone) {
            overlay->GetKeyboardText(text, length);
            return 1;
        }
        if (event.eventType == EVREventType_VREvent_KeyboardClosed) return -1;
    }
    return 0;
}
