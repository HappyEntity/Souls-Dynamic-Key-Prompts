using System.Runtime.InteropServices;

namespace DynamicKeyPrompts;

/// Refreshes the two tab prompts that FeSceneInGameMenu normally fills only during setup.
static unsafe class MenuTabPrompts
{
    public const int LeftMessage = 2101005, RightMessage = 2101006;
    const int LayoutOffset = 8;
    const int TabBar = 2010025, LeftWidget = 2010181, RightWidget = 2010182;
    const int TextWidgetType = 99990002;

    // Steam 1.0.3: scene update (0x9B940), layout lookup (0xAFDA00), text widget setter (0x41060).
    const string UpdateSignature =
        "48 89 5C 24 08 48 89 6C 24 10 48 89 74 24 18 57 48 83 EC 30 48 8B 05 ? ? ? ? 48 8B F1 48 8B 49 18 0F 29 74 24 20 0F 28 F1 48 8B 90 E0 22 00 00";
    const string FindWidgetSignature =
        "48 83 EC 58 48 8B 05 ? ? ? ? 48 33 C4 48 89 44 24 48 8B 84 24 80 00 00 00 4C 8B D1 44 89 44 24 24 89 44 24 2C 8B 84 24 88 00 00 00";
    const string SetMessageSignature =
        "48 83 EC 38 48 89 4C 24 20 89 54 24 28 48 8D 4C 24 20 49 8B D1 44 89 44 24 2C E8 ? ? ? ? 48 83 C4 38 C3";

    static delegate* unmanaged<nint, float, nint> s_update;
    static delegate* unmanaged<nint, int, int, int, int, int, int, int, int, int, int, nint> s_findWidget;
    static delegate* unmanaged<nint, int, int, nint, void> s_setMessage;
    static (nint Layout, bool Gamepad, int BindingsGeneration) s_applied;
    static bool s_failed;

    public static void Install()
    {
        nint update = new Signature("MenuTabPrompts.Update", UpdateSignature).FindUnique(Game.Base);
        nint findWidget = new Signature("MenuTabPrompts.FindWidget", FindWidgetSignature).FindUnique(Game.Base);
        nint setMessage = new Signature("MenuTabPrompts.SetMessage", SetMessageSignature).FindUnique(Game.Base);
        if (update == 0 || findWidget == 0 || setMessage == 0)
        {
            Loader.Log("menu tabs: cached prompt refresh unavailable on this build");
            return;
        }

        s_findWidget = (delegate* unmanaged<nint, int, int, int, int, int, int, int, int, int, int, nint>)findWidget;
        s_setMessage = (delegate* unmanaged<nint, int, int, nint, void>)setMessage;
        s_update = (delegate* unmanaged<nint, float, nint>)Loader.Hook(
            "MenuTabPrompts.Update", update, (nint)(delegate* unmanaged<nint, float, nint>)&UpdateDetour);
    }

    [UnmanagedCallersOnly]
    static nint UpdateDetour(nint scene, float delta)
    {
        nint result = s_update(scene, delta);
        if (s_failed) return result;

        nint layout = *(nint*)(scene + LayoutOffset);
        var state = (layout, PromptInput.GamepadActive, Bindings.Generation);
        if (state == s_applied) return result;

        try
        {
            if (layout != 0)
            {
                SetTabMessage(layout, LeftWidget, LeftMessage);
                SetTabMessage(layout, RightWidget, RightMessage);
            }
            s_applied = state;
        }
        catch (Exception e)
        {
            s_failed = true;
            Loader.Log($"menu tabs: cached prompt refresh disabled: {e.Message}");
        }
        return result;
    }

    static void SetTabMessage(nint layout, int widgetId, int messageId)
    {
        nint widget = s_findWidget(layout, TabBar, widgetId, TextWidgetType, 0, 0, 0, 0, 0, 0, 0);
        if (widget != 0)
            s_setMessage(widget, (int)MsgCategory.IngameMenu, messageId, 0);
    }
}
