using System;
using System.Runtime.InteropServices;
using static BraviaTheatre.UI.Services.NativeMethods;

namespace BraviaTheatre.UI.Services;

/// <summary>
/// Reports the wheel while the pointer is over the tray icon. The shell passes an icon clicks and
/// moves but not the wheel, so raw mouse input fills in, only for as long as the pointer stays there.
/// </summary>
internal sealed class TrayWheelListener
{
    internal const int WmInput = 0x00FF;

    private const ushort GenericDesktopPage = 0x01;
    private const ushort MouseUsage = 0x02;
    private const uint RidevRemove = 0x00000001;
    private const uint RidevInputSink = 0x00000100;
    private const uint RidInput = 0x10000003;
    private const uint RimTypeMouse = 0;
    private const ushort RiMouseWheel = 0x0400;

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputDevice
    {
        public ushort UsagePage;
        public ushort Usage;
        public uint Flags;
        public IntPtr Target;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RawInputHeader
    {
        public uint Type;
        public uint Size;
        public IntPtr Device;
        public IntPtr WParam;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RawMouseInput
    {
        public RawInputHeader Header;
        public ushort Flags;
        // The buttons are a 32-bit union, so they start on a 4-byte boundary.
        public ushort Padding;
        public ushort ButtonFlags;
        public ushort ButtonData;
        public uint RawButtons;
        public int LastX;
        public int LastY;
        public uint ExtraInformation;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterRawInputDevices(ref RawInputDevice device, uint count, uint size);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputData(IntPtr rawInput, uint command, out RawMouseInput data, ref uint size, uint headerSize);

    private readonly IntPtr _hwnd;
    private readonly Func<PixelRect?> _iconBounds;
    private readonly Action<int> _stepped;
    private readonly WheelStepCounter _wheel = new();
    private PixelRect _bounds;
    private bool _isListening;

    public TrayWheelListener(IntPtr hwnd, Func<PixelRect?> iconBounds, Action<int> stepped)
    {
        _hwnd = hwnd;
        _iconBounds = iconBounds;
        _stepped = stepped;
    }

    /// <summary>The shell says the pointer moved over the icon.</summary>
    public void PointerOverIcon()
    {
        if (_isListening || _iconBounds() is not { } bounds) return;
        _bounds = bounds;
        _isListening = Register(RidevInputSink, _hwnd);
    }

    /// <summary>Takes one <see cref="WmInput"/> message.</summary>
    public void HandleInput(IntPtr rawInput)
    {
        if (!_isListening) return;
        if (!GetCursorPos(out var cursor) || !_bounds.Contains(new PixelPoint(cursor.X, cursor.Y)))
        {
            Stop();
            return;
        }

        var size = (uint)Marshal.SizeOf<RawMouseInput>();
        if (GetRawInputData(rawInput, RidInput, out var input, ref size, (uint)Marshal.SizeOf<RawInputHeader>()) == uint.MaxValue ||
            input.Header.Type != RimTypeMouse ||
            (input.ButtonFlags & RiMouseWheel) == 0)
        {
            return;
        }

        var steps = _wheel.Add(unchecked((short)input.ButtonData));
        if (steps != 0) _stepped(steps);
    }

    public void Stop()
    {
        if (!_isListening) return;
        _isListening = false;
        // Removing takes no window; with one, the call fails and the input keeps coming.
        Register(RidevRemove, IntPtr.Zero);
    }

    private static bool Register(uint flags, IntPtr target)
    {
        var device = new RawInputDevice { UsagePage = GenericDesktopPage, Usage = MouseUsage, Flags = flags, Target = target };
        return RegisterRawInputDevices(ref device, 1, (uint)Marshal.SizeOf<RawInputDevice>());
    }
}
