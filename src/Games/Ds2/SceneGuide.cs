using System.Runtime.InteropServices;

namespace DynamicKeyPrompts;

/// Refreshes the cached "Switch action" widget in FeSceneGuide. The game normally sets its
/// text only when the scene is initialized (Steam 1.0.3 RVA 0x509150).
static unsafe class SceneGuide
{
    const int SwitchActionMessage = 708;
    const int SwitchActionWidget = 0x107AC3;
    const int LayoutOffset = 8;

    // FeSceneGuide::Update (RVA 0x509690) and its text setter (RVA 0x509510).
    const string UpdateSignature =
        "40 53 48 83 EC 70 0F 29 74 24 60 0F 57 F6 48 8B D9 0F 2E CE 7A ? 0F 84 ? ? ? ? 48 8B 49 08 48 85 C9 0F 84 ? ? ? ? 8B 53 18";
    const string SetTextSignature =
        "48 89 5C 24 08 48 89 6C 24 10 48 89 74 24 18 48 89 7C 24 20 41 56 48 83 EC 60 33 DB 45 0F B6 F1 8B EA 48 8B F1 81 FA C2 7A 10 00";

    static delegate* unmanaged<nint, float, void> s_update;
    static delegate* unmanaged<nint, int, char*, byte, void> s_setText;
    static (nint Scene, bool Gamepad, int BindingsGeneration) s_applied;
    static bool s_failed;

    public static void Install()
    {
        nint update = new Signature("SceneGuide.Update", UpdateSignature).FindUnique(Game.Base);
        nint setText = new Signature("SceneGuide.SetText", SetTextSignature).FindUnique(Game.Base);
        if (update == 0 || setText == 0)
        {
            Loader.Log("scene guide: cached prompt refresh unavailable on this build");
            return;
        }

        s_setText = (delegate* unmanaged<nint, int, char*, byte, void>)setText;
        s_update = (delegate* unmanaged<nint, float, void>)Loader.Hook(
            "SceneGuide.Update", update, (nint)(delegate* unmanaged<nint, float, void>)&UpdateDetour);
    }

    [UnmanagedCallersOnly]
    static void UpdateDetour(nint scene, float delta)
    {
        s_update(scene, delta);
        if (s_failed || *(nint*)(scene + LayoutOffset) == 0) return;
        var state = (scene, PromptInput.GamepadActive, Bindings.Generation);
        if (state == s_applied) return;

        try
        {
            char* text = Game.GetMessageOriginal((int)MsgCategory.KeyGuide, SwitchActionMessage);
            if (text == null || *text == '\0') return;
            s_setText(scene, SwitchActionWidget, text, 0);
            s_applied = state;
            if (Config.Diagnostics)
                Loader.Log($"scene guide: refreshed Switch action for {(state.GamepadActive ? "gamepad" : "keyboard/mouse")}");
        }
        catch (Exception e)
        {
            s_failed = true;
            Loader.Log($"scene guide: cached prompt refresh disabled: {e.Message}");
        }
    }
}
