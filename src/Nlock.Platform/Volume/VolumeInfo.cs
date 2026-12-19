namespace Nlock.Platform.Volume;

public sealed record VolumeInfo(
    string Root,
    string Format,
    bool SupportsAcls,
    uint Serial);
