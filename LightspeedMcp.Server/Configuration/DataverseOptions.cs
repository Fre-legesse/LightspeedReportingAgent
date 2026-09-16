using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace LightspeedMcp.Server.Configuration;

public sealed class DataverseOptions : IValidatableObject
{
    public const string SectionName = "Dataverse";

    [Required]
    public string EnvironmentUrl { get; set; } = string.Empty;

    [Required]
    public string ApiVersion { get; set; } = string.Empty;

    public Dictionary<string, string> Tables { get; set; } = new();

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!Uri.TryCreate(EnvironmentUrl, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps || uri.AbsolutePath != "/"
            || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment) || !uri.IsDefaultPort)
        {
            yield return new ValidationResult("Dataverse:EnvironmentUrl must be an HTTPS origin without credentials, path, query, or fragment.");
        }

        if (ApiVersion != "v9.2")
            yield return new ValidationResult("Dataverse:ApiVersion must be v9.2.");

        string[] requiredTables = ["Sale", "SaleLine", "Shop", "Product", "Employee", "EmployeeCheckIn"];
        if (Tables is null || Tables.Count != requiredTables.Length
            || requiredTables.Any(key => !Tables.TryGetValue(key, out var name)
                || string.IsNullOrWhiteSpace(name)
                || !Regex.IsMatch(name, @"\A[a-z][a-z0-9_]{0,127}\z"))
            || Tables.Values.Distinct(StringComparer.Ordinal).Count() != requiredTables.Length)
        {
            yield return new ValidationResult("Dataverse:Tables must contain six distinct valid logical names for Sale, SaleLine, Shop, Product, Employee, and EmployeeCheckIn.");
        }
    }
}
