using System.Text;
using ClosedXML.Excel;

namespace TenCases.Api.Services;

public static class ExportService
{
    // ── CSV ───────────────────────────────────────────────────────────────────

    public static byte[] ToCsv<T>(IEnumerable<T> rows, string[] headers, Func<T, object?[]> values)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", headers.Select(CsvEscape)));

        foreach (var row in rows)
            sb.AppendLine(string.Join(",", values(row).Select(v => CsvEscape(v?.ToString() ?? ""))));

        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    private static string CsvEscape(string value)
    {
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n'))
            return $"\"{value.Replace("\"", "\"\"")}\"";
        return value;
    }

    // ── Excel ─────────────────────────────────────────────────────────────────

    public static byte[] ToExcel<T>(
        IEnumerable<T> rows,
        string sheetName,
        string[] headers,
        Func<T, object?[]> values)
    {
        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add(sheetName);

        // Header row
        for (var col = 0; col < headers.Length; col++)
        {
            var cell = ws.Cell(1, col + 1);
            cell.Value = headers[col];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#0F172A");
            cell.Style.Font.FontColor = XLColor.White;
        }

        // Data rows
        var rowIdx = 2;
        foreach (var row in rows)
        {
            var cols = values(row);
            for (var col = 0; col < cols.Length; col++)
            {
                var cell = ws.Cell(rowIdx, col + 1);
                switch (cols[col])
                {
                    case decimal d:   cell.Value = (double)d; break;
                    case int i:       cell.Value = i; break;
                    case DateTime dt: cell.Value = dt; cell.Style.DateFormat.Format = "dd-mm-yyyy hh:mm"; break;
                    case DateOnly d:  cell.Value = d.ToDateTime(TimeOnly.MinValue); cell.Style.DateFormat.Format = "dd-mm-yyyy"; break;
                    default:          cell.Value = cols[col]?.ToString() ?? ""; break;
                }

                if (rowIdx % 2 == 0)
                    cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#F8FAFC");
            }
            rowIdx++;
        }

        ws.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        return ms.ToArray();
    }

    // ── Shared column definitions ─────────────────────────────────────────────

    public static class Columns
    {
        public static readonly string[] HoursByEmployee =
            ["Medarbejder", "Email", "Afdeling", "Periode start", "Periode slut", "Status", "Timer"];

        public static readonly string[] HoursByCase =
            ["Sag", "Periode start", "Periode slut", "Antal poster", "Timer"];

        public static readonly string[] ApprovalStatus =
            ["Medarbejder", "Email", "Afdeling", "Periode start", "Periode slut", "Status", "Timer", "Godkendt dato"];

        public static object?[] HoursByEmployeeValues(HoursByEmployeeRow r) =>
            [r.FullName, r.Email, r.DepartmentName, r.PeriodStart, r.PeriodEnd, r.PeriodStatus.ToString(), r.TotalHours];

        public static object?[] HoursByCaseValues(HoursByCaseRow r) =>
            [r.CaseName, r.PeriodStart, r.PeriodEnd, r.EntryCount, r.TotalHours];

        public static object?[] ApprovalStatusValues(ApprovalStatusRow r) =>
            [r.FullName, r.Email, r.DepartmentName, r.PeriodStart, r.PeriodEnd, r.Status.ToString(), r.TotalHours, r.ApprovedAt];
    }
}
