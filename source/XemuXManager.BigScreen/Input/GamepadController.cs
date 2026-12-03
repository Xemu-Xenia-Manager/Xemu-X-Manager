using System.Runtime.InteropServices;

namespace XemuXManager.BigScreen.Input;

internal sealed class GamepadController
{
    public const ushort DpadUp = 0x0001;
    public const ushort DpadDown = 0x0002;
    public const ushort DpadLeft = 0x0004;
    public const ushort DpadRight = 0x0008;
    public const ushort ButtonStart = 0x0010;
    public const ushort ButtonSelect = 0x0020;
    public const ushort ButtonA = 0x1000;
    public const ushort ButtonB = 0x2000;
    public const ushort ButtonX = 0x4000;
    public const ushort ButtonY = 0x8000;

    public bool TryGetInput(
        out ushort buttons,
        out short leftThumbX,
        out short leftThumbY,
        out short rightThumbY)
    {
        if (!OperatingSystem.IsWindows())
        {
            buttons = 0;
            leftThumbX = 0;
            leftThumbY = 0;
            rightThumbY = 0;
            return false;
        }

        int result = XInputGetState(0, out XInputState state);
        buttons = result == 0 ? state.Gamepad.Buttons : (ushort)0;
        leftThumbX = result == 0 ? state.Gamepad.ThumbLX : (short)0;
        leftThumbY = result == 0 ? state.Gamepad.ThumbLY : (short)0;
        rightThumbY = result == 0 ? state.Gamepad.ThumbRY : (short)0;
        return result == 0;
    }

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    private static extern int XInputGetState(uint userIndex, out XInputState state);

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputState
    {
        public uint PacketNumber;
        public XInputGamepad Gamepad;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputGamepad
    {
        public ushort Buttons;
        public byte LeftTrigger;
        public byte RightTrigger;
        public short ThumbLX;
        public short ThumbLY;
        public short ThumbRX;
        public short ThumbRY;
    }
}