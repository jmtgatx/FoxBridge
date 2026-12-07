using System;
using System.Data;
using System.IO;
using System.Linq;
using System.Text;
using FoxBridge;

internal static class Program
{
    private static void Main()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        string directory = Path.Combine(Path.GetTempPath(), "foxbridge-recno-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string file = Path.Combine(directory, "customers.dbf");
            // Deleted first, middle and last records must still occupy record numbers.
            WriteFixture(file, "custno", new[] { true, false, true, false, true });
            byte[] original = File.ReadAllBytes(file);
            var reader = new SimpleFoxReader();
            DataTable withRec = reader.ReadDBF(file, true);
            Assert(reader.HeaderRecordCount == 5 && withRec.Rows.Count == 2, "deleted records skipped");
            Assert(withRec.Columns[0].ColumnName == "fox_rec", "RECNO column is first");
            Assert(withRec.Columns[0].DataType == typeof(int), "RECNO is an integer");
            Assert((int)withRec.Rows[0]["fox_rec"] == 2 && (int)withRec.Rows[1]["fox_rec"] == 4,
                "physical record numbers preserve deleted gaps");
            Assert((string)withRec.Rows[0]["custno"] == "0002" && (string)withRec.Rows[1]["custno"] == "0004",
                "synthetic column does not consume source bytes");
            Assert(reader.Columns[0].Name == "fox_rec" && reader.Columns[0].Type == 'I', "INT schema available to importer");

            DataTable withoutRec = reader.ReadDBF(file);
            Assert(withoutRec.Columns.Count == 1 && !withoutRec.Columns.Contains("fox_rec"), "legacy overload unchanged");
            Assert(reader.Columns.Count == 1 && withoutRec.Rows.Count == 2, "synthetic schema does not leak between calls");
            Assert((string)withoutRec.Rows[1]["custno"] == "0004", "legacy field values unchanged");
            Assert(!reader.ReadDBF(file, false).Columns.Contains("fox_rec"), "explicit false disables RECNO");
            Assert(original.SequenceEqual(File.ReadAllBytes(file)), "source DBF remains unchanged");

            string empty = Path.Combine(directory, "empty.dbf");
            WriteFixture(empty, "custno", new bool[0]);
            DataTable emptyRows = reader.ReadDBF(empty, true);
            Assert(emptyRows.Rows.Count == 0 && emptyRows.Columns.Contains("fox_rec") && reader.Columns[0].Type == 'I',
                "empty DBF retains synthetic schema");

            string deleted = Path.Combine(directory, "deleted.dbf");
            WriteFixture(deleted, "custno", new[] { true, true });
            Assert(reader.ReadDBF(deleted, true).Rows.Count == 0 && reader.HeaderRecordCount == 2,
                "all deleted DBF produces no rows");

            string collision = Path.Combine(directory, "collision.dbf");
            WriteFixture(collision, "FOX_REC", new[] { false });
            bool rejected = false;
            try { reader.ReadDBF(collision, true); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "existing source fox_rec rejected case-insensitively");
            Assert((string)reader.ReadDBF(collision).Rows[0]["FOX_REC"] == "0001",
                "existing source fox_rec preserved when option omitted");
            Console.WriteLine("All RECNO reader checks passed.");
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    // A minimal independently constructed DBF: one C(4) field and physical slots.
    private static void WriteFixture(string path, string fieldName, bool[] deleted)
    {
        using (var writer = new BinaryWriter(File.Create(path)))
        {
            writer.Write((byte)0x03);
            writer.Write(new byte[3]);
            writer.Write(deleted.Length);
            writer.Write((short)65);
            writer.Write((short)5);
            writer.Write(new byte[20]);
            var name = new byte[11];
            Encoding.ASCII.GetBytes(fieldName).CopyTo(name, 0);
            writer.Write(name);
            writer.Write((byte)'C');
            writer.Write(new byte[4]);
            writer.Write((byte)4);
            writer.Write((byte)0);
            writer.Write(new byte[14]);
            writer.Write((byte)0x0D);
            for (int i = 0; i < deleted.Length; i++)
            {
                writer.Write(deleted[i] ? (byte)0x2A : (byte)0x20);
                writer.Write(Encoding.ASCII.GetBytes((i + 1).ToString("D4")));
            }
            writer.Write((byte)0x1A);
        }
    }

    private static void Assert(bool condition, string description)
    {
        if (!condition) throw new Exception("FAIL: " + description);
        Console.WriteLine("PASS: " + description);
    }
}
