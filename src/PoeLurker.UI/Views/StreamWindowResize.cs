namespace PoeLurker.UI.Views;

using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using PoeLurker.Core;

internal sealed class StreamWindowResize(Native.Rect original, Point start, Size minimumSize, StreamWindowResize.Edges edges)
{
    [Flags]
    internal enum Edges
    {
        Left = 1,
        Right = 2,
        Top = 4,
        Bottom = 8,
    }

    internal Cursor Cursor => edges switch
    {
        Edges.Left or Edges.Right => Cursors.SizeWE,
        Edges.Top or Edges.Bottom => Cursors.SizeNS,
        Edges.Left | Edges.Top or Edges.Right | Edges.Bottom => Cursors.SizeNWSE,
        _ => Cursors.SizeNESW,
    };

    internal static bool TryGetEdges(int hitTest, out Edges result)
    {
        result = hitTest switch
        {
            10 => Edges.Left,
            11 => Edges.Right,
            12 => Edges.Top,
            13 => Edges.Top | Edges.Left,
            14 => Edges.Top | Edges.Right,
            15 => Edges.Bottom,
            16 => Edges.Bottom | Edges.Left,
            17 => Edges.Bottom | Edges.Right,
            _ => 0,
        };
        return result != 0;
    }

    internal Native.Rect GetBounds(Point cursor)
    {
        var horizontal = (int)Math.Round(cursor.X - start.X);
        var vertical = (int)Math.Round(cursor.Y - start.Y);
        var width = (int)minimumSize.Width;
        var height = (int)minimumSize.Height;
        return new Native.Rect
        {
            Left = edges.HasFlag(Edges.Left) ? Math.Min(original.Left + horizontal, original.Right - width) : original.Left,
            Top = edges.HasFlag(Edges.Top) ? Math.Min(original.Top + vertical, original.Bottom - height) : original.Top,
            Right = edges.HasFlag(Edges.Right) ? Math.Max(original.Right + horizontal, original.Left + width) : original.Right,
            Bottom = edges.HasFlag(Edges.Bottom) ? Math.Max(original.Bottom + vertical, original.Top + height) : original.Bottom,
        };
    }

    internal static void SetBounds(IntPtr handle, Native.Rect bounds, bool showOutline)
    {
        const uint noActivate = 0x0010;
        const uint noZOrder = 0x0004;
        const uint showWindow = 0x0040;
        var insertAfter = showOutline ? new IntPtr(-1) : IntPtr.Zero;
        var flags = noActivate | (showOutline ? showWindow : noZOrder);
        SetWindowPos(handle, insertAfter, bounds.Left, bounds.Top, bounds.Right - bounds.Left, bounds.Bottom - bounds.Top, flags);
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr handle, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
}
