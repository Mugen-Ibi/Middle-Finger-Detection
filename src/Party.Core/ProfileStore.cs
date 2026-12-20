using System.Text.Json;
using System.Text.Json.Serialization;

namespace Party.Core;

public sealed class ProfileStore(string path)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        MaxDepth = 8,
        Converters =
        {
            new JsonStringEnumConverter<Gesture>(),
            new JsonStringEnumConverter<Effect>(),
            new JsonStringEnumConverter<FingerStyle>(),
            new JsonStringEnumConverter<Tint>(),
        },
    };

    public bool Recovered { get; private set; }

    public StudioProfile Read()
    {
        Recovered = false;
        try
        {
            using var stream = File.OpenRead(path);
            if (stream.Length > 64 * 1024)
                throw new InvalidDataException("Settings file is too large.");
            return JsonSerializer.Deserialize<StudioProfile>(stream, Options)?.Validated()
                ?? throw new JsonException("Empty settings.");
        }
        catch (IOException e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return new();
        }
        catch (JsonException)
        {
            // Do not replace malformed user data with new preferences.
            File.Move(path, path + "." + Guid.NewGuid().ToString("N") + ".bak");
            Recovered = true;
            return new();
        }
    }

    public void Write(StudioProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        string directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(directory);
        AtomicFile.Write(path, stream => JsonSerializer.Serialize(stream, profile.Validated(), Options));
    }
}
