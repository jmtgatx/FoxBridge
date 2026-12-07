# Call FoxBridge from a C# project

`FoxBridgeApi` runs the existing managed DBF-to-MySQL importer inside your
application. It does not launch `FoxBridgeRunner.exe` or use ODBC/VFPOLEDB for
this import path.

## Reference

Add a project reference to `FoxBridge/FoxBridge.csproj`, or reference the built
`FoxBridge.dll` and its MySql.Data dependency. The library targets .NET Framework
4.7.2. Use the same MySql.Data.dll as the calling application; the project now
references the DLL in the local timetrack bin directory. Applications targeting
.NET Framework 4.7.2 or 4.8 can reference it. Build the library from this change;
an older deployed DLL will not contain `FoxBridgeApi`.

If an existing DLL reference reports that FoxBridge requires .NET Framework 4.8,
rebuild this library and replace the DLL at the reference's actual path with the
new `FoxBridge/bin/Release/FoxBridge.dll`, then rebuild the calling project.
The separate CLI project still targets .NET Framework 4.8.

Supply the connection string from the calling application. The API does not read
the runner's `.exe.config`, `DbfSourcePath`, or `StagingSuffix` settings.

## Import into an intermediate table

```csharp
using System.Configuration;
using FoxBridge;

string connectionString = ConfigurationManager
    .ConnectionStrings["ArtAppConnection"].ConnectionString;

var bridge = new FoxBridgeApi(connectionString);

FoxImportResult invoices = bridge.Import(
    @"C:\FoxData\armast01.dbf", "armast01_update");

FoxImportResult customers = bridge.Import(
    @"C:\FoxData\arcust01.dbf", "arcust01_update");

// Use your real DBF paths above. Only after both imports return successfully,
// call Update_ARMAST01 and Update_ARCUST01 through your project's database code.
// invoices.RowsImported and customers.RowsImported contain the imported counts.
```

The calls are synchronous and sequential. They return `FoxImportResult` with
`SourcePath`, `TargetTable`, `HeaderRecordCount`, `RowsImported`, and `Duration`.
The header count includes deleted records; the importer skips those records.

The destination name is used exactly as supplied. `armast01_update` stays
`armast01_update`, regardless of the runner's suffix settings. Names must start
with an ASCII letter or underscore and contain at most 64 letters, digits or
underscores; use the connection string to select the database.

## Include the physical record number

To include the physical FoxPro record number, pass `rec: true`:

```csharp
var result = bridge.Import(@"C:\FoxData\arcust01.dbf", "arcust01_update", rec: true);
```

This adds `fox_rec` with the equivalent of `RECNO()` for each imported record.
Deleted records remain skipped, but their physical positions are counted: if
record 2 is deleted, surviving records keep numbers 1 and 3. This is not a
permanent customer identifier; the number describes the current DBF layout.
New MySQL tables include an INT `fox_rec`; an existing destination gets that
column if missing, before truncation. An existing `fox_rec` is populated without
changing its type. A source DBF already containing a field named `fox_rec` is
rejected when this option is enabled to avoid overwriting its data.

Omit `rec`, or pass `rec: false`, to retain the existing behavior. The original
two-argument API and existing Runner calls are preserved. The reader tests run
with `dotnet run --project tests/RecnoReader.Tests` (a .NET 8 SDK is required only
for this test harness; the FoxBridge library remains on .NET Framework 4.7.2).

## Errors and existing import behavior

- The API opens and disposes its own connection for each call. It writes no
  console messages, opens no dialogs, and does not swallow exceptions. In Web
  Forms, allow exceptions to reach your existing error handler, or catch them
  where your application normally handles failures. Do not run the downstream
  stored procedures after a failed import.
- An existing destination table is **truncated**, then loaded. A failed load
  can leave that intermediate table empty. The API does not perform a table
  swap or make the entire replacement transactional. Serialize imports to the
  same destination.
- An empty source can successfully load zero rows. The API reports counts but
  does not apply the runner's swap-specific minimum-row rules or write its
  `fox_sync_log` entry.
- The existing reader, schema creation, date conversions and field handling
  are unchanged. In particular, empty date values currently become
  `1899-12-30` for DateTime destination columns. This API does not establish
  equivalence with an SJA import for every DBF field type.

The runner continues to use its original configuration and console behavior.
