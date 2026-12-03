// The overlay owns an OpenVR session in its own process, separate from Unity's OpenXR session.
#include <windows.h>
#undef EXTERN_C
#include "openvr_capi.h"
#include <stdio.h>
#include <string.h>

__declspec(dllimport) uint32_t VR_InitInternal(EVRInitError *, EVRApplicationType);
__declspec(dllimport) intptr_t VR_GetGenericInterface(const char *, EVRInitError *);
__declspec(dllimport) void VR_ShutdownInternal(void);

int main(int argc, char **argv)
{
    char text[128] = "", previous[128] = "", version[64];
    if (!fgets(text, sizeof(text), stdin)) return 1;
    text[strcspn(text, "\r\n")] = 0;
    strcpy(previous, text);
    int address = argc == 2 && !strcmp(argv[1], "address");
    EVRInitError error;
    VR_InitInternal(&error, EVRApplicationType_VRApplication_Overlay);
    if (error) return 1;
    snprintf(version, sizeof(version), "FnTable:%s", IVROverlay_Version);
    struct VR_IVROverlay_FnTable *overlay = (void *)VR_GetGenericInterface(version, &error);
    snprintf(version, sizeof(version), "FnTable:%s", IVRSystem_Version);
    EVRInitError systemError;
    struct VR_IVRSystem_FnTable *system = (void *)VR_GetGenericInterface(version, &systemError);
    VROverlayHandle_t handle = 0;
    int accepted = 0, closed = 0;
    ULONGLONG closedAt = 0;
    if (!error && overlay && !overlay->CreateOverlay("com.mikemcquaid.infinigame.keyboard", "Infinigame", &handle) &&
        !overlay->ShowKeyboardForOverlay(handle, EGamepadTextInputMode_k_EGamepadTextInputModeNormal,
            EGamepadTextInputLineMode_k_EGamepadTextInputLineModeSingleLine, EKeyboardFlags_KeyboardFlag_Modal,
            address ? "Join by address" : "Player name", address ? 15 : 24, text, 0)) {
        while (!accepted && PeekNamedPipe(GetStdHandle(STD_INPUT_HANDLE), NULL, 0, NULL, NULL, NULL)) {
            struct VREvent_t event;
            while (overlay->PollNextOverlayEvent(handle, &event, sizeof(event))) {
                if (event.eventType == EVREventType_VREvent_KeyboardClosed) closed = 1;
                if (event.eventType == EVREventType_VREvent_KeyboardDone) accepted = 1;
                if (event.eventType == EVREventType_VREvent_KeyboardCharInput) {
                    char key = event.data.keyboard.cNewInput[0];
                    if (key == '\r' || key == '\n') accepted = 1;
                }
            }
            // Newer runtimes broadcast dismissal to each process instead of the overlay queue.
            while (!systemError && system && system->PollNextEvent(&event, sizeof(event))) {
                if (event.eventType == EVREventType_VREvent_KeyboardClosed_Global && event.data.keyboard.overlayHandle == handle) closed = 1;
                if (event.eventType == EVREventType_VREvent_Quit) closed = 1;
            }
            if (!closed || accepted) {
                char current[sizeof(text)] = "";
                if (overlay->GetKeyboardText(current, sizeof(current)) || (!closed && !accepted)) {
                    size_t end = strcspn(current, "\r\n");
                    if (current[end]) accepted = 1;
                    current[end] = 0;
                    strcpy(text, current);
                }
                if (!accepted && strcmp(previous, text)) {
                    printf("=%s\n", text); fflush(stdout);
                    strcpy(previous, text);
                }
            }
            // Some runtimes deliver Done just after Closed. Give the completion event a few frames.
            if (closed && !closedAt) closedAt = GetTickCount64();
            if (closed && GetTickCount64() - closedAt >= 100) break;
            if (!accepted) Sleep(16);
        }
        overlay->HideKeyboard();
        printf("%c%s\n", accepted ? '+' : '-', accepted ? text : ""); fflush(stdout);
    }
    if (handle) overlay->DestroyOverlay(handle);
    VR_ShutdownInternal();
    return 0;
}
