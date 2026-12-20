using System.IO;

namespace Party.Studio.Capture;

internal static class LocalMedia
{
    public static string PathForRead(string path)
    {
        string fullPath = Path.GetFullPath(path);
        // Reject UNC paths, device namespaces and alternate data streams before opening anything.
        if (fullPath.Length < 4 || !char.IsAsciiLetter(fullPath[0]) || fullPath[1] != ':' ||
            fullPath.AsSpan(2).Contains(':') || new DriveInfo(fullPath[..3]).DriveType == DriveType.Network)
            throw new InvalidDataException("Only local files are supported.");
        return fullPath;
    }
}
