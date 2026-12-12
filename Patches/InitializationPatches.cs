using Eclipse.Services;
using HarmonyLib;
using ProjectM;
using ProjectM.UI;

namespace Eclipse.Patches;

[HarmonyPatch]
internal static class InitializationPatches
{
    static readonly bool _shouldInitialize = Plugin.Leveling || Plugin.Expertise || Plugin.Legacies || Plugin.Familiars || Plugin.Quests;
    static bool _setCanvas;

    [HarmonyPatch(typeof(GameDataManager), nameof(GameDataManager.OnUpdate))]
    [HarmonyPostfix]
    static void OnUpdatePostfix(GameDataManager __instance)
    {
        if (!__instance.GameDataInitialized || !__instance.World.IsCreated) return;

        try
        {
            if (_shouldInitialize && !Core._initialized)
            {
                Core.Initialize(__instance);

                if (Core._initialized)
                {
                    Core.Log.LogInfo($"{MyPluginInfo.PLUGIN_NAME}[{MyPluginInfo.PLUGIN_VERSION}] initialized on client!");
                }
            }
        }
        catch (Exception ex)
        {
            Core.Log.LogError($"{MyPluginInfo.PLUGIN_NAME}[{MyPluginInfo.PLUGIN_VERSION}] failed to initialize on client, exiting on try-catch... {ex}");
        }
    }

    [HarmonyPatch(typeof(UICanvasSystem), nameof(UICanvasSystem.UpdateHideIfDisabled))]
    [HarmonyPostfix]
    static void OnUpdatePostfix(UICanvasBase canvas)
    {
        if (!_setCanvas && Core._initialized)
        {
            if (Plugin.UseGamepadHUD && Core.SystemService.UIDataSystem?.UI?.BottomBar == null)
                return;

            _setCanvas = true;
            Core.SetCanvas(canvas);
        }
    }

    public static bool AttributesInitialized => _attributesInitialized;
    static bool _attributesInitialized;

    static InventorySubMenu _inventorySubMenu;

    [HarmonyPatch(typeof(InventorySubMenuMapper), nameof(InventorySubMenuMapper.InitializeUI))]
    [HarmonyPostfix]
    static void InitializeUIPostfix(InventorySubMenu menu)
    {
        _inventorySubMenu ??= menu;
    }
    public static void TryInitializeAttributeValues()
    {
        if (!_attributesInitialized && _inventorySubMenu != null)
        {
            _attributesInitialized = CanvasService.InitializeHUD.InitializeAttributeValues(_inventorySubMenu);
        }
    }

    [HarmonyPatch(typeof(ClientBootstrapSystem), nameof(ClientBootstrapSystem.OnDestroy))]
    [HarmonyPrefix]
    static void OnUpdatePrefix(ClientBootstrapSystem __instance)
    {
        if (CanvasService._shiftRoutine != null)
        {
            CanvasService._shiftRoutine.Stop();
        }

        if (CanvasService._canvasRoutine != null)
        {
            CanvasService._canvasRoutine.Stop();
        }

        CanvasService.DataHUD._killSwitch = true;
        CanvasService._shiftRoutine = null;
        CanvasService._canvasRoutine = null;

        CanvasService.DataHUD._active = false;
        CanvasService.DataHUD._shiftActive = false;
        CanvasService.DataHUD._ready = false;

        ClientChatSystemPatch._userRegistered = false;
        ClientChatSystemPatch._pending = false;

        CanvasService.DataHUD._version = string.Empty;

        _setCanvas = false;

        CanvasService.DataHUD._abilityTooltipData = null;
        CanvasService.DataHUD._dailyQuestIcon = null;
        CanvasService.DataHUD._weeklyQuestIcon = null;

        _attributesInitialized = false;
        _inventorySubMenu = null;

        CanvasService.ResetState();
        GamepadHUDPatch.Reset();
        Core.Reset();
    }
}
