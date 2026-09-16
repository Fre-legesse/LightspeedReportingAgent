# Daily KPI diagnostic

`GET /diagnostics/daily-kpis?date=YYYY-MM-DD` returns daily totals and store results.
Dates range from 2020-01-01 through today in America/New_York. Invalid dates return
400 ProblemDetails. Dataverse authentication, API, schema, paging, and ambiguous
join failures return sanitized 503 ProblemDetails. Cancellation propagates.

## Metadata verification

Before implementation, the existing `/diagnostics/dataverse` service returned
`connected: true` for all six configured tables. Because Phase 3 only exposed
table metadata, read-only attribute metadata requests were used to verify every
supplied column. No logical-name mismatches were found. The metadata service now
performs these checks for every report and resolves the entity-set names and MVP
choice value dynamically; it does not pluralize logical names.

Verified entity sets: `cr9b1_sales`, `cr9b1_salelines`, `cr9b1_products`,
`cr9b1_shops`, `cr9b1_employees`, and `cr9b1_employeecheckins`.

`cr9b1_saledateandtime` has DateOnly display format but **UserLocal** behavior.
Reports therefore use Eastern midnight through the following Eastern midnight,
converted to UTC with daylight-saving rules, as a half-open server-side filter.
This assumes stored values follow Dataverse's UserLocal semantics; no alternative
interpretation of imported timestamps is inferred from the display label.

`cr9b1_salescategory` is a picklist; the verified MVP choice value is `0`.
The service resolves that value from the exact localized label `MVP` at runtime.
Sale and Product business identifiers are Integer; SaleLine join identifiers
are String.

## Calculation and data-quality decisions

- Revenue sums every qualifying Sale record, while transactions count distinct
  non-null sale identifiers. Repeated sale identifiers do not multiply lines.
- Numeric text joins allow surrounding whitespace, signs and leading zeros;
  fractional, exponential, nonnumeric and overflowing identifiers are rejected.
  Warnings never include the malformed raw values.
- Malformed sale identifiers prevent line inclusion. Malformed item identifiers
  prevent the product/MVP join but do not remove units from an otherwise valid sale.
- Null money and quantities contribute zero. Missing sale identifiers do not count
  as transactions; qualifying Sale revenue is retained with a warning.
- Duplicate sale identifiers across stores or conflicting product categories fail
  the report instead of multiplying or assigning ambiguous contributions.
- Store `shopId` is the Shop business identifier, not the Dataverse row GUID.
  Phase 5 includes the full Shop catalog with zero totals for stores without sales.
  Missing shop metadata produces a null
  shop name; a missing shop identifier uses a null-ID store group.
- Missing products contribute no MVP amount and produce a warning.
- Traffic and conversionRate are always null. Ratios are decimals without rounding.

Sale date/status filters run in Dataverse. All requests select only the required
columns. SaleLine, Product and Shop pages are read in full when there are sales:
exact text filters would omit numeric-equivalent line identifiers such as `00123`.
This favors correct joins for this diagnostic but may be expensive on large tables.
All next links are checked for HTTPS, the exact environment host, default port,
API path, absence of credentials/fragments and unsafe paths before authentication.
Redirects are disabled. Every page requests at most 5000 rows.

## Validation

Run `dotnet format`, `dotnet build`, and `dotnet test` at the repository root.
The existing Phase 3 checks remain runnable with
`dotnet run --project tests/LightspeedMcp.Diagnostics.Checks`.

Local live calls require an Azure CLI session with Dataverse read permissions.
No token, credential, or Dataverse row payload is stored in this repository.
