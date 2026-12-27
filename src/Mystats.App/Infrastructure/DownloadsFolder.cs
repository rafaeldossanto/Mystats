using System.Runtime.InteropServices;

namespace Mystats.App.Infrastructure;

/// <summary>Where the browser saves files: the Downloads folder of Windows, also when the person moved it.</summary>
internal static class DownloadsFolder
{
    private static readonly Guid Id = new("374DE290-123F-4565-9164-39C4925E467B");

    /// <summary>The folder, or <c>null</c> when Windows does not say.</summary>
    public static string? Find()
    {
        try
        {
            return SHGetKnownFolderPath(Id, 0, 0) is { Length: > 0 } folder ? folder : null;
        }
        catch (Exception ex) when (ex is COMException or System.IO.IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, PreserveSig = false)]
    private static extern string SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, nint token);
}
