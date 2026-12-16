namespace GameHub.Core.Domain;

public sealed class Platform
{
    private Platform() { }

    public Platform(string id, string name)
    {
        Id = id.Trim().ToLowerInvariant();
        Name = name.Trim();
    }

    public string Id { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string? InstallPath { get; private set; }
    public bool IsAvailable { get; private set; }
    public DateTimeOffset? LastScannedAtUtc { get; private set; }

    public void UpdateDetection(string? installPath, bool available, DateTimeOffset scannedAtUtc)
    {
        InstallPath = installPath;
        IsAvailable = available;
        LastScannedAtUtc = scannedAtUtc;
    }
}
