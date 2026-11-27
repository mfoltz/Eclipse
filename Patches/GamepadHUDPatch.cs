using HarmonyLib;
using ProjectM;
using ProjectM.UI;

namespace Eclipse.Patches;

internal static class GamepadHUDPatch
{
    static UICanvasBase _canvasWithoutGamepadPrefabs;

    readonly record struct LayoutState(InputActionSystem Input, ControllerType InputMode,
        ControllerType LastControllerType, bool SelectingGamepadBar);

    internal static void Install(Harmony harmony)
    {
        var initializer = AccessTools.DeclaredMethod(typeof(UIDataSystem), "TryInitializeBottomBar", Type.EmptyTypes);
        if (initializer == null)
        {
            Core.Log.LogWarning("Gamepad HUD initializer is unavailable. Using the stock HUD.");
            return;
        }

        try
        {
            harmony.Patch(initializer,
                prefix: new HarmonyMethod(typeof(GamepadHUDPatch), nameof(BeforeInitialize)) { priority = Priority.Last },
                postfix: new HarmonyMethod(typeof(GamepadHUDPatch), nameof(AfterInitialize)) { priority = Priority.First },
                finalizer: new HarmonyMethod(typeof(GamepadHUDPatch), nameof(RestoreInputMode)));
        }
        catch (Exception ex)
        {
            harmony.Unpatch(initializer, HarmonyPatchType.All, harmony.Id);
            Core.Log.LogWarning($"Could not install the gamepad HUD patch. Using the stock HUD. {ex}");
        }
    }

    static void BeforeInitialize(UIDataSystem __instance, out LayoutState __state)
    {
        __state = default;
        var ui = __instance.UI;
        var canvas = ui?.CanvasBase;
        var input = __instance._InputActionSystem;
        if (canvas == null || input == null)
            return;

        var bottomBar = ui.BottomBar;
        var inputMode = input._ControllerType;
        var lastControllerType = __instance._LastControllerType;
        if (bottomBar != null && bottomBar == __instance._BottomBar_Gamepad && __instance.IsGamepadHUD)
        {
            // Match the initializer's early return to the live layout without changing the input scheme.
            if (lastControllerType != inputMode)
            {
                __state = new LayoutState(input, inputMode, lastControllerType, false);
                __instance._LastControllerType = inputMode;
            }
            return;
        }

        var prefab = canvas.BottomBarParentPrefab_Gamepad;
        if (prefab == null || prefab.FakeTooltip == null || prefab.AbilityTooltip == null
            || prefab.AbilityBar?.ControlsReminder?.CameraReminder == null
            || canvas.AbilityDetailsParentPrefab_Gamepad == null || canvas.BottomBarParent == null || canvas.HUDMenuParent == null)
        {
            if (canvas != _canvasWithoutGamepadPrefabs)
            {
                _canvasWithoutGamepadPrefabs = canvas;
                Core.Log.LogWarning("Gamepad HUD prefab references are missing from the current canvas. Using the stock HUD.");
            }
            return;
        }

        // The stock gamepad path creates both the bar and its linked ability details panel.
        __state = new LayoutState(input, inputMode, lastControllerType, true);
        __instance._LastControllerType = ControllerType.KeyboardAndMouse;
        input._ControllerType = ControllerType.Gamepad;
    }

    static void AfterInitialize(UIDataSystem __instance, ref LayoutState __state)
    {
        var state = __state;
        RestoreInputMode(__instance, ref __state);
        if (state.SelectingGamepadBar && __instance.IsGamepadHUD)
            Core.Log.LogInfo($"Gamepad bottom bar selected. Active input scheme: {state.InputMode}.");
    }

    static void RestoreInputMode(UIDataSystem __instance, ref LayoutState __state)
    {
        if (__state.Input == null)
            return;

        if (__state.SelectingGamepadBar)
            __state.Input._ControllerType = __state.InputMode;

        __instance._LastControllerType = __state.LastControllerType;
        __state = default;
    }

    internal static void Reset() => _canvasWithoutGamepadPrefabs = null;
}
