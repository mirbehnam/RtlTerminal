using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace RtlTerminal;

internal static class TabColors
{
    public static readonly (string Name, Color Color)[] Palette =
    [
        ("Red", Color.FromRgb(220, 15, 62)), ("Blue", Color.FromRgb(72, 132, 176)),
        ("Green", Color.FromRgb(54, 178, 112)), ("Orange", Color.FromRgb(255, 140, 0)),
        ("Magenta", Color.FromRgb(190, 15, 126)), ("Bright blue", Color.FromRgb(30, 144, 255)),
        ("Lime green", Color.FromRgb(50, 205, 50)), ("Yellow", Colors.Yellow),
        ("Purple", Color.FromRgb(138, 43, 226)), ("Violet", Color.FromRgb(106, 90, 205)),
        ("Lime", Color.FromRgb(0, 240, 0)), ("Tan", Color.FromRgb(210, 180, 140)),
        ("Pink", Colors.Magenta), ("Cyan", Colors.Cyan),
        ("Sky blue", Color.FromRgb(135, 206, 235)), ("Gray", Color.FromRgb(169, 169, 169))
    ];

    public static Color TextColor(Color background)
    {
        static double Linear(byte value)
        {
            var s = value / 255.0;
            return s <= .04045 ? s / 12.92 : Math.Pow((s + .055) / 1.055, 2.4);
        }
        var luminance = .2126 * Linear(background.R) + .7152 * Linear(background.G) + .0722 * Linear(background.B);
        return (luminance + .05) / .05 >= 1.05 / (luminance + .05) ? Colors.Black : Colors.White;
    }

    public static Color DisplayColor(Color selectedColor, bool active, Color chrome)
    {
        if (active) return selectedColor;
        static byte Mix(byte color, byte backdrop) => (byte)Math.Round(color * .70 + backdrop * .30);
        return Color.FromRgb(Mix(selectedColor.R, chrome.R), Mix(selectedColor.G, chrome.G), Mix(selectedColor.B, chrome.B));
    }

    // The Windows color dialog supplies full RGB selection and custom color slots.
    private static readonly int[] CustomColors = Enumerable.Repeat(0xFFFFFF, 16).ToArray();
    public static Color? ChooseCustom(Window owner, Color initial)
    {
        var colors = Marshal.AllocHGlobal(16 * sizeof(int));
        try
        {
            Marshal.Copy(CustomColors, 0, colors, 16);
            var dialog = new ChooseColorData
            {
                Size = Marshal.SizeOf<ChooseColorData>(), Owner = new WindowInteropHelper(owner).EnsureHandle(),
                Result = (uint)(initial.R | initial.G << 8 | initial.B << 16), CustomColors = colors,
                Flags = 0x1 | 0x2 // CC_RGBINIT | CC_FULLOPEN
            };
            if (!ChooseColor(ref dialog)) return null;
            Marshal.Copy(colors, CustomColors, 0, 16);
            return Color.FromRgb((byte)dialog.Result, (byte)(dialog.Result >> 8), (byte)(dialog.Result >> 16));
        }
        finally { Marshal.FreeHGlobal(colors); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ChooseColorData
    {
        public int Size;
        public IntPtr Owner, Instance;
        public uint Result;
        public IntPtr CustomColors;
        public uint Flags;
        public IntPtr CustomData, Hook, TemplateName;
    }
    [DllImport("comdlg32.dll", EntryPoint = "ChooseColorW", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ChooseColor(ref ChooseColorData data);
}
