using Windows.Media.Capture;
using Windows.Media.Capture.Frames;

namespace Party.Studio.Capture;

internal sealed record CameraDevice(string Name, MediaFrameSourceGroup Group, string SourceId);

internal static class CameraCatalog
{
    // Enumerating color sources does not open a device. Keep IR and depth sensors out of the picker.
    public static async Task<CameraDevice[]> FindAsync(CancellationToken cancellationToken)
    {
        var groups = await MediaFrameSourceGroup.FindAllAsync().AsTask(cancellationToken);
        var result = new List<CameraDevice>();
        foreach (var group in groups)
        {
            var source = group.SourceInfos
                .Where(s => s.SourceKind == MediaFrameSourceKind.Color &&
                    s.MediaStreamType is MediaStreamType.VideoPreview or MediaStreamType.VideoRecord)
                .OrderByDescending(s => s.MediaStreamType == MediaStreamType.VideoPreview)
                .FirstOrDefault();
            if (source is null)
                continue;
            var label = group.DisplayName;
            if (string.IsNullOrWhiteSpace(label))
                label = source.DeviceInformation?.Name;
            if (string.IsNullOrWhiteSpace(label))
                label = $"カメラ {result.Count + 1}";
            result.Add(new CameraDevice(label, group, source.Id));
        }
        return result.ToArray();
    }
}
