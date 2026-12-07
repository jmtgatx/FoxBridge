using System;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using MySql.Data.MySqlClient;

namespace FoxBridge
{
    /// <summary>
    /// Imports a DBF directly into an explicitly named MySQL table.
    /// Reference FoxBridge.dll; no executable or CLI configuration is required.
    /// </summary>
    public sealed class FoxBridgeApi
    {
        private readonly string _connectionString;

        public FoxBridgeApi(string connectionString)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new ArgumentException("A MySQL connection string is required.", nameof(connectionString));

            // Validate syntax before any file or database operation.
            new MySqlConnectionStringBuilder(connectionString);
            _connectionString = connectionString;
        }

        /// <summary>
        /// Replaces the contents of targetTable with the non-deleted DBF records.
        /// Creates the table if it does not exist. Uses the exact table name:
        /// no suffix removal, table swap, or stored procedure execution.
        /// </summary>
        /// <remarks>
        /// Existing date and field conversions in FoxImporter are preserved.
        /// An existing table is truncated before insertion; a failed import can
        /// leave it empty. Use an intermediate table such as armast01_update.
        /// Exceptions propagate to the caller. No console output or dialogs.
        /// Each call owns its connection and reader; calls writing the same table
        /// must be serialized by the caller.
        /// </remarks>
        public FoxImportResult Import(string dbfPath, string targetTable)
        {
            return Import(dbfPath, targetTable, false);
        }

        /// <summary>
        /// Imports a DBF, optionally including its physical record number as fox_rec.
        /// Deleted records are skipped without renumbering the remaining records.
        /// </summary>
        /// <param name="rec">True to include fox_rec; false keeps the original import behavior.</param>
        public FoxImportResult Import(string dbfPath, string targetTable, bool rec)
        {
            if (string.IsNullOrWhiteSpace(dbfPath))
                throw new ArgumentException("A DBF path is required.", nameof(dbfPath));

            // Restrict identifiers because the existing importer interpolates them.
            if (string.IsNullOrWhiteSpace(targetTable) || targetTable.Length > 64 ||
                !Regex.IsMatch(targetTable, @"\A[A-Za-z_][A-Za-z0-9_]*\z"))
                throw new ArgumentException(
                    "Use a table name of up to 64 letters, digits or underscores, starting with a letter or underscore.",
                    nameof(targetTable));

            string fullPath = Path.GetFullPath(dbfPath);
            if (!File.Exists(fullPath))
                throw new FileNotFoundException("DBF file not found.", fullPath);

            var watch = Stopwatch.StartNew();
            // A separate importer per call avoids sharing mutable reader state.
            var importer = new FoxImporter(null);
            using (var connection = new MySqlConnection(_connectionString))
            {
                connection.Open();
                int rowsImported = importer.Import(fullPath, targetTable, connection, rec);
                watch.Stop();
                return new FoxImportResult(fullPath, targetTable,
                    importer.LastHeaderCount, rowsImported, watch.Elapsed);
            }
        }
    }

    /// <summary>Counts and timing for a completed import.</summary>
    public sealed class FoxImportResult
    {
        public string SourcePath { get; private set; }
        public string TargetTable { get; private set; }

        /// <summary>The DBF header count, including records marked as deleted.</summary>
        public int HeaderRecordCount { get; private set; }

        public int RowsImported { get; private set; }
        public TimeSpan Duration { get; private set; }

        internal FoxImportResult(string sourcePath, string targetTable,
            int headerRecordCount, int rowsImported, TimeSpan duration)
        {
            SourcePath = sourcePath;
            TargetTable = targetTable;
            HeaderRecordCount = headerRecordCount;
            RowsImported = rowsImported;
            Duration = duration;
        }
    }
}
