using System.Text.Json;

namespace Nlock.App.Services;

public sealed class UiSettings
{
    public string Theme { get; set; } = "System";
}

public sealed class UiSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _path;

    public UiSettingsStore(string settingsDirectory)
    {
        System.IO.Directory.CreateDirectory(settingsDirectory);
        _path = System.IO.Path.Combine(settingsDirectory, "ui.json");
    }

    public UiSettings Load()
    {
        if (!System.IO.File.Exists(_path))
        {
            return new UiSettings();
        }

        try
        {
            return JsonSerializer.Deserialize<UiSettings>(System.IO.File.ReadAllText(_path), JsonOptions) ?? new UiSettings();
        }
        catch (Exception)
        {
            return new UiSettings();
        }
    }

    public void Save(UiSettings settings)
    {
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_path)!);
        System.IO.File.WriteAllText(_path, JsonSerializer.Serialize(settings, JsonOptions));
    }
}
