using Nlock.Platform.Access;
using Nlock.Platform.Attributes;
using Nlock.Platform.Explorer;
using Nlock.Platform.Identity;
using Nlock.Platform.Volume;

namespace Nlock.Platform;

public sealed class PlatformServices
{
    public PlatformServices(
        IAccessControlStore access,
        IAttributeStore attributes,
        IVolumeInspector volumes,
        IFileIdentity identity,
        IExplorerNotifier explorer)
    {
        Access = access;
        Attributes = attributes;
        Volumes = volumes;
        Identity = identity;
        Explorer = explorer;
    }

    public IAccessControlStore Access { get; }
    public IAttributeStore Attributes { get; }
    public IVolumeInspector Volumes { get; }
    public IFileIdentity Identity { get; }
    public IExplorerNotifier Explorer { get; }

    public static PlatformServices CreateDefault() =>
        OperatingSystem.IsWindows() ? CreateWindows() : CreatePortableCore();

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static PlatformServices CreateWindows() => new(
        new WindowsAccessControlStore(),
        new WindowsAttributeStore(),
        new WindowsVolumeInspector(),
        new WindowsFileIdentity(),
        new WindowsExplorerNotifier());

    /// <summary>
    /// Portable host used on Linux so lock/hide/unlock/restore logic can be tested.
    /// This is not the shipping Windows implementation.
    /// </summary>
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public static PlatformServices CreatePortable() => CreatePortableCore();

    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    private static PlatformServices CreatePortableCore() => new(
        new PortableAccessControlStore(),
        new PortableAttributeStore(),
        new PortableVolumeInspector(),
        new PortableFileIdentity(),
        new NoOpExplorerNotifier());
}
