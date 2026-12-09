namespace GlowCare.Core;

/// <summary>Values the specification does not fix. All are configurable.</summary>
public sealed class GlowCareOptions
{
    public string PublicBaseUrl { get; set; } = "http://localhost:5080";
    public int MinPasswordLength { get; set; } = 8;
    public int VerificationLinkHours { get; set; } = 24;
    public long MaxDocumentBytes { get; set; } = 5 * 1024 * 1024;
    public int MaxFilesPerDocumentType { get; set; } = 5;
    /// <summary>Delivery working areas. Supplied by configuration; the specification does not list them.</summary>
    public List<Area> Areas { get; set; } = [];
}

public sealed class Area
{
    public string Code { get; set; } = "";
    public string En { get; set; } = "";
    public string Ar { get; set; } = "";
}
