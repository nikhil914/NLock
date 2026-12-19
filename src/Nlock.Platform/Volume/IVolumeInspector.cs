namespace Nlock.Platform.Volume;

public interface IVolumeInspector
{
    VolumeInfo Inspect(string path);
}
