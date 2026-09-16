namespace LightspeedMcp.Server.Data;

public static class DataverseLinkValidator
{
    public static Uri Validate(string link)
    {
        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri)
            || uri.Scheme != "https"
            || !uri.Host.Equals("fredev.crm.dynamics.com", StringComparison.OrdinalIgnoreCase)
            || !uri.IsDefaultPort || uri.UserInfo.Length != 0 || uri.Fragment.Length != 0
            || !uri.AbsolutePath.StartsWith("/api/data/v9.2/", StringComparison.Ordinal)
            || Uri.UnescapeDataString(uri.AbsolutePath).Contains('%')
            || Uri.UnescapeDataString(uri.AbsolutePath).Contains('\\')
            || Uri.UnescapeDataString(uri.AbsolutePath).Split('/').Any(s => s is "." or ".."))
            throw new DataverseException("UntrustedNextLink", "Dataverse returned an untrusted paging link.");
        return uri;
    }
}
