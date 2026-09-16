namespace LightspeedMcp.Server.Models;

public sealed record DataverseTableMetadata(
    string LogicalName,
    string? EntitySetName,
    string? PrimaryIdAttribute,
    DataverseDiagnosticError? Error = null);

public sealed record DataverseDiagnosticError(string Code, string Message, int? StatusCode = null);

public sealed record DataverseDiagnosticResult(
    bool Connected,
    string EnvironmentUrl,
    string ApiVersion,
    IReadOnlyList<DataverseTableMetadata> Tables);
