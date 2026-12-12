using HarmonyLib;
using ProjectM;
using ProjectM.UI;
using UnityEngine;

namespace Eclipse.Patches;

internal static class GamepadHUDPatch
{
    const float UpperRowLift = 12f;
    // The raised ability row and Familiar heading reach 252 HUD units from the bottom.
    const float CraftingClearanceY = 264f;

    static UICanvasBase _canvasWithoutGamepadPrefabs;
    static BottomBarParent _barWithKeyboardLayout;
    static PromptVisibility _shortcutStrip;
    static PromptVisibility _holdLabel;
    static RowPosition _upperItemRow;
    static RowPosition _upperAbilityRow;
    static RowPosition _chatParent;
    static RowPosition _keyboardCrafting;

    readonly record struct LayoutState(InputActionSystem Input, ControllerType InputMode,
        ControllerType LastControllerType, bool SelectingGamepadBar);

    readonly record struct PromptVisibility(GameObject Target, bool WasActive)
    {
        internal static PromptVisibility Capture(GameObject target) => new(target, target != null && target.activeSelf);

        internal void Hide()
        {
            if (Target != null && Target.activeSelf)
                Target.SetActive(false);
        }

        internal void Restore()
        {
            if (Target != null && Target.activeSelf != WasActive)
                Target.SetActive(WasActive);
        }
    }

    readonly record struct RowPosition(RectTransform Target, float OriginalY)
    {
        internal void SetOffset(float offset)
        {
            if (Target == null)
                return;

            Vector2 position = Target.anchoredPosition;
            float y = OriginalY + offset;
            if (position.y != y)
                Target.anchoredPosition = new Vector2(position.x, y);
        }
    }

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

        var bar = __instance.UI?.BottomBar;
        bool keyboardGamepadHUD = bar != null && bar == __instance._BottomBar_Gamepad && __instance.IsGamepadHUD
            && __instance._InputActionSystem?.ControllerType == ControllerType.KeyboardAndMouse;
        if (keyboardGamepadHUD)
            ApplyKeyboardLayout(bar, __instance.UI.CanvasBase);
        else
            RestoreKeyboardLayout();

        // The controller Hold prompt occupies the same gap as the split progress bars.
        Core.CanvasService?.SetGamepadSecondaryProgressVisible(keyboardGamepadHUD);
    }

    static void ApplyKeyboardLayout(BottomBarParent bar, UICanvasBase canvas)
    {
        if (_barWithKeyboardLayout != bar)
        {
            RestoreKeyboardLayout();
            _barWithKeyboardLayout = bar;

            var strip = bar.AbilityBar?.ControlsReminder;
            _shortcutStrip = PromptVisibility.Capture(strip != null ? strip.gameObject : null);
            if (strip == null)
                Core.Log.LogWarning("Gamepad bottom bar shortcut strip is missing.");

            // Slots 5–8 are siblings of KeybindBackground under BottomRow, inside HoldActions.
            var label = bar.ActionBar?.transform.Find("SlotContainerObject/BottomRow/KeybindBackground/InteractionText");
            if (label != null && label.childCount == 0)
                _holdLabel = PromptVisibility.Capture(label.gameObject);
            else
                Core.Log.LogWarning("Gamepad hotbar modifier label is missing or is no longer a leaf.");

            var items = bar.ActionBar?.transform.Find("SlotContainerObject/TopRow")?.GetComponent<RectTransform>();
            var abilities = bar.AbilityBar?.transform.Find("Abilities/TopLayout")?.GetComponent<RectTransform>();
            if (items != null && abilities != null)
            {
                _upperItemRow = new RowPosition(items, items.anchoredPosition.y);
                _upperAbilityRow = new RowPosition(abilities, abilities.anchoredPosition.y);
            }
            else
                Core.Log.LogWarning("Both gamepad upper rows are required to adjust their spacing.");
        }

        _shortcutStrip.Hide();
        _holdLabel.Hide();
        _upperItemRow.SetOffset(UpperRowLift);
        _upperAbilityRow.SetOffset(UpperRowLift);

        if (canvas == null)
            return;

        // Move only the in-world chat parent. The clan menu hosts the same window separately.
        if (_chatParent.Target == null && canvas.HUDChatParent != null)
        {
            var chat = canvas.HUDChatParent;
            _chatParent = new RowPosition(chat, chat.anchoredPosition.y);
        }
        if (canvas.ChatGamepadPos != null)
            _chatParent.SetOffset(canvas.ChatGamepadPos.anchoredPosition.y);

        // The crafting system creates its own view and still switches on the actual input device.
        if (_keyboardCrafting.Target == null && canvas.ScreenCraftingParent != null)
        {
            var view = canvas.ScreenCraftingParent.GetComponentInChildren<ScreenCraftingParent>(true);
            var crafting = view?.Crafting_Keyboard?.GetComponent<RectTransform>();
            if (crafting != null)
                _keyboardCrafting = new RowPosition(crafting, crafting.anchoredPosition.y);
        }
        _keyboardCrafting.SetOffset(Mathf.Max(0f, CraftingClearanceY - _keyboardCrafting.OriginalY));
    }

    static void RestoreKeyboardLayout()
    {
        if (_barWithKeyboardLayout is null)
            return;

        _shortcutStrip.Restore();
        _holdLabel.Restore();
        _upperItemRow.SetOffset(0f);
        _upperAbilityRow.SetOffset(0f);
        _chatParent.SetOffset(0f);
        _keyboardCrafting.SetOffset(0f);
        _barWithKeyboardLayout = null;
        _shortcutStrip = default;
        _holdLabel = default;
        _upperItemRow = default;
        _upperAbilityRow = default;
        _chatParent = default;
        _keyboardCrafting = default;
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

    internal static void Reset()
    {
        RestoreKeyboardLayout();
        _canvasWithoutGamepadPrefabs = null;
    }
}
