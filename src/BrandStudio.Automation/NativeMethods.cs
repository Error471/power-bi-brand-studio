using System.Runtime.InteropServices;
using System.Text;

namespace BrandStudio.Automation;

/// <summary>Llamadas Win32 utilizadas para el cuadro de diálogo común «Guardar como» (#32770), cuyos controles no exponen patrones UIA gestionados.</summary>
internal static partial class NativeMethods
{
    public const int WM_SETTEXT = 0x000C;
    public const int WM_GETTEXT = 0x000D;
    public const int WM_GETTEXTLENGTH = 0x000E;
    public const int WM_COMMAND = 0x0111;
    public const int BM_CLICK = 0x00F5;
    public const int CB_GETCOUNT = 0x0146;
    public const int CB_GETLBTEXT = 0x0148;
    public const int CB_GETLBTEXTLEN = 0x0149;
    public const int CB_SETCURSEL = 0x014E;
    public const int CB_GETCURSEL = 0x0147;
    public const int CBN_SELCHANGE = 1;
    public const int CBN_SELENDOK = 9;

    public delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool EnumChildWindows(IntPtr parent, EnumProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern int GetDlgCtrlID(IntPtr hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageW")]
    public static extern IntPtr SendMessageString(IntPtr hwnd, int msg, IntPtr wParam, string lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageW")]
    public static extern IntPtr SendMessageBuilder(IntPtr hwnd, int msg, IntPtr wParam, StringBuilder lParam);

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    public static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern IntPtr GetParent(IntPtr hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsWindow(IntPtr hwnd);

    public static List<IntPtr> Children(IntPtr parent)
    {
        var list = new List<IntPtr>();
        EnumChildWindows(parent, (h, _) => { list.Add(h); return true; }, IntPtr.Zero);
        return list;
    }

    public static string ClassOf(IntPtr h)
    {
        var sb = new StringBuilder(256);
        GetClassName(h, sb, sb.Capacity);
        return sb.ToString();
    }

    public static string GetText(IntPtr h)
    {
        var len = (int)SendMessage(h, WM_GETTEXTLENGTH, IntPtr.Zero, IntPtr.Zero);
        var sb = new StringBuilder(Math.Max(len + 1, 16));
        SendMessageBuilder(h, WM_GETTEXT, sb.Capacity, sb);
        return sb.ToString();
    }

    public static List<string> ComboItems(IntPtr combo)
    {
        var n = (int)SendMessage(combo, CB_GETCOUNT, IntPtr.Zero, IntPtr.Zero);
        var items = new List<string>();
        for (var i = 0; i < n; i++)
        {
            var len = (int)SendMessage(combo, CB_GETLBTEXTLEN, i, IntPtr.Zero);
            var sb = new StringBuilder(Math.Max(len + 1, 16));
            SendMessageBuilder(combo, CB_GETLBTEXT, i, sb);
            items.Add(sb.ToString());
        }
        return items;
    }
}
