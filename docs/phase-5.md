# Local MCP reporting

The existing package reference is `ModelContextProtocol.AspNetCore` **2.2.0**.
Its installed XML API documentation confirms `McpServerToolAttribute.Name`,
`ReadOnly`, `Destructive`, `UseStructuredContent`, `WithHttpTransport`,
`WithToolsFromAssembly`, and `MapMcp`. The integration test uses the installed
SDK client over Streamable HTTP to discover and invoke the registered tools.

Start the server from the repository root:

```powershell
dotnet run --project LightspeedMcp.Server --launch-profile http
```

The local MCP URL is **http://localhost:5032/mcp**. Use Streamable HTTP in MCP
Inspector. The existing optional HTTPS profile also exposes
`https://localhost:7256/mcp`. No HTTPS redirect is added. The existing launch
profiles bind to localhost and set the Development environment.

`/mcp` is mapped only in Development, and its requests require a loopback peer
and a localhost/loopback Host header. No production authentication or public
MCP endpoint is enabled. Existing health and diagnostic endpoints are preserved.

Exactly two read-only tools are exposed:

- `get_daily_kpis(reportingDate)`: returns the existing `DailyKpiSummary` unchanged.
- `get_store_daily_performance(reportingDate, shopId)`: projects the selected
  `StoreResults` entry into a flat structured response. Unknown shops return
  `found: false`, a safe message, and null metrics rather than invented results.

Dates must be YYYY-MM-DD, from 2020-01-01 through the current Eastern date.
`shopId` must be a positive whole-number Lightspeed business ID. Both tools use
the existing `IDailyKpiService`, support cancellation, and expose no caller-defined
query inputs. Tool failures use a fixed safe message without upstream details.
Serialization explicitly retains null `traffic` and `conversionRate` fields.

The shared service now includes every shop from the Dataverse Shop catalog,
including all 10 current stores, with zero KPIs when a store has no sales. The
repository still loads shops on days with no qualifying sales. Store identifiers
and counts are not hard-coded. Phase 4 formulas are unchanged; both diagnostics
and MCP receive the same complete catalog. This supersedes the Phase 4 behavior
of returning only stores with qualifying sales.

Validation commands:

```powershell
dotnet format
dotnet build
dotnet test
dotnet run --project tests/LightspeedMcp.Diagnostics.Checks --no-build
```
