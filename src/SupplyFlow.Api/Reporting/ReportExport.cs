using ClosedXML.Excel;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace SupplyFlow.Api.Reporting;

public sealed record ReportTable(
    string Title,
    IReadOnlyList<string> Columns,
    IReadOnlyList<IReadOnlyList<object?>> Rows);

// Turns the same tabular report into Excel (ClosedXML) or PDF (QuestPDF) so every
// report endpoint supports ?format=json|excel|pdf with identical data.
public static class ReportExport
{
    public static byte[] ToExcel(ReportTable table)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(SanitizeSheetName(table.Title));

        sheet.Cell(1, 1).Value = table.Title;
        sheet.Cell(1, 1).Style.Font.Bold = true;
        sheet.Cell(1, 1).Style.Font.FontSize = 14;

        const int headerRow = 3;
        for (var c = 0; c < table.Columns.Count; c++)
        {
            var cell = sheet.Cell(headerRow, c + 1);
            cell.Value = table.Columns[c];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.LightGray;
        }

        for (var r = 0; r < table.Rows.Count; r++)
        {
            for (var c = 0; c < table.Rows[r].Count; c++)
            {
                var value = table.Rows[r][c];
                var cell = sheet.Cell(headerRow + 1 + r, c + 1);
                cell.Value = value switch
                {
                    null => Blank.Value,
                    DateTime date => date.ToString("yyyy-MM-dd HH:mm"),
                    bool flag => flag ? "Yes" : "No",
                    _ => value.ToString()
                };
            }
        }

        sheet.Columns().AdjustToContents();
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    public static byte[] ToPdf(ReportTable table)
    {
        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(24);
                page.DefaultTextStyle(style => style.FontSize(8));

                page.Header().Column(header =>
                {
                    header.Item().Text(table.Title).Bold().FontSize(14);
                    header.Item().Text($"Generated {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC")
                        .FontSize(7).FontColor(Colors.Grey.Darken1);
                });

                page.Content().PaddingTop(8).Table(grid =>
                {
                    grid.ColumnsDefinition(columns =>
                    {
                        foreach (var _ in table.Columns)
                        {
                            columns.RelativeColumn();
                        }
                    });

                    grid.Header(headerRow =>
                    {
                        foreach (var column in table.Columns)
                        {
                            headerRow.Cell().Background(Colors.Grey.Lighten2).Padding(3)
                                .Text(column).SemiBold();
                        }
                    });

                    foreach (var row in table.Rows)
                    {
                        foreach (var value in row)
                        {
                            grid.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2)
                                .Padding(3)
                                .Text(value switch
                                {
                                    null => string.Empty,
                                    DateTime date => date.ToString("yyyy-MM-dd HH:mm"),
                                    bool flag => flag ? "Yes" : "No",
                                    _ => value.ToString() ?? string.Empty
                                });
                        }
                    }
                });

                page.Footer().AlignRight().Text(text =>
                {
                    text.CurrentPageNumber();
                    text.Span(" / ");
                    text.TotalPages();
                });
            });
        }).GeneratePdf();
    }

    private static string SanitizeSheetName(string name)
    {
        var invalid = new[] { ':', '\\', '/', '?', '*', '[', ']' };
        var clean = new string(name.Where(ch => !invalid.Contains(ch)).ToArray());
        return clean.Length > 31 ? clean[..31] : string.IsNullOrWhiteSpace(clean) ? "Report" : clean;
    }
}
