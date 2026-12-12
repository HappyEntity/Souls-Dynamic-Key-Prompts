using System.Runtime.InteropServices;

namespace DynamicKeyPrompts;

/// Tracks input while the game has focus. A gamepad must be used to select its prompts.
static class PromptInput
{
    const int ControllerCount = 4;
    const int PollIntervalMs = 16, ReconnectIntervalMs = 1000;
    const int LeftStickDeadZone = 7849, RightStickDeadZone = 8689, TriggerThreshold = 30;
    const uint DeviceNotConnected = 1167;
    static volatile bool s_gamepadActive;

    public static bool GamepadActive => s_gamepadActive;

    public static void Start() => new Thread(Loop) { IsBackground = true, Name = "DKP prompt input" }.Start();

    static void Loop()
    {
        try
        {
            Poll();
        }
        catch (Exception e)
        {
            s_gamepadActive = false;
            Loader.Log($"prompt input: automatic switching disabled: {e.Message}");
        }
    }

    static void Poll()
    {
        uint pid = (uint)Environment.ProcessId;
        var controllers = new Controller[ControllerCount];
        var lastInput = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        bool hadFocus = false;
        uint desktopInput = 0;
        while (true)
        {
            GetWindowThreadProcessId(GetForegroundWindow(), out uint foregroundPid);
            if (foregroundPid != pid)
            {
                hadFocus = false;
                Thread.Sleep(PollIntervalMs);
                continue;
            }

            bool oldMode = s_gamepadActive;
            bool gamepadMode = oldMode;
            if (GetLastInputInfo(ref lastInput) != 0)
            {
                if (hadFocus && lastInput.Time != desktopInput)
                    gamepadMode = false;
                desktopInput = lastInput.Time;
            }
            if (!hadFocus)
                Array.Clear(controllers);
            hadFocus = true;

            bool connected = false, gamepadInput = false;
            long now = Environment.TickCount64;
            for (uint i = 0; i < controllers.Length; i++)
            {
                ref var controller = ref controllers[i];
                if (now < controller.RetryAt) continue;
                uint result = XInputGetState(i, out var state);
                if (result != 0)
                {
                    controller = new Controller { RetryAt = now + ReconnectIntervalMs };
                    if (result != DeviceNotConnected)
                        Loader.LogOnce($"prompt input: XInputGetState returned {result}");
                    continue;
                }

                connected = true;
                uint controls = ActiveControls(state);
                gamepadInput |= (controls & ~controller.Controls) != 0;
                controller.Controls = controls;
            }

            s_gamepadActive = connected && (gamepadMode || gamepadInput);
            if (Config.Diagnostics && oldMode != s_gamepadActive)
                Loader.Log(s_gamepadActive ? "prompt input: gamepad" : "prompt input: keyboard/mouse");
            Thread.Sleep(PollIntervalMs);
        }
    }

    static uint ActiveControls(GamepadState state)
    {
        uint controls = state.Buttons;
        if (state.LeftTrigger > TriggerThreshold) controls |= 1u << 16;
        if (state.RightTrigger > TriggerThreshold) controls |= 1u << 17;
        controls |= StickDirections(state.LeftX, state.LeftY, LeftStickDeadZone) << 18;
        controls |= StickDirections(state.RightX, state.RightY, RightStickDeadZone) << 22;
        return controls;
    }

    static uint StickDirections(int x, int y, int deadZone)
    {
        if ((long)x * x + (long)y * y <= deadZone * deadZone) return 0;
        // Ignore a small change on one axis while the stick is held mainly along the other.
        uint directions = 0;
        if (Math.Abs(x) >= Math.Abs(y) / 2 && x != 0) directions |= x > 0 ? 1u : 2u;
        if (Math.Abs(y) >= Math.Abs(x) / 2 && y != 0) directions |= y > 0 ? 4u : 8u;
        return directions;
    }

    struct Controller
    {
        public uint Controls;
        public long RetryAt;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct GamepadState
    {
        public uint Packet;
        public ushort Buttons;
        public byte LeftTrigger, RightTrigger;
        public short LeftX, LeftY, RightX, RightY;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct LastInputInfo
    {
        public uint Size, Time;
    }

    [DllImport("xinput1_4.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern uint XInputGetState(uint controller, out GamepadState state);

    [DllImport("user32.dll")] static extern int GetLastInputInfo(ref LastInputInfo info);
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window, out uint pid);
}
