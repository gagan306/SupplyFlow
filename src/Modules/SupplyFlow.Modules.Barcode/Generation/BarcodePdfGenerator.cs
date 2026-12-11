using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace SupplyFlow.Modules.Barcode.Generation;

public sealed record LabelData(string Code, string Title, string Subtitle, string Svg);

public sealed record IdCardData(
    string FullName,
    string Role,
    string UnitName,
    string OrganizationName,
    string Code,
    string Svg);

public sealed class BarcodePdfGenerator
{
    public byte[] RenderLabelSheet(IReadOnlyList<LabelData> labels)
    {
        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(18);
                page.DefaultTextStyle(style => style.FontSize(8));

                page.Content().Table(table =>
                {
                    table.ColumnsDefinition(columns =>
                    {
                        columns.RelativeColumn();
                        columns.RelativeColumn();
                        columns.RelativeColumn();
                    });

                    foreach (var label in labels)
                    {
                        table.Cell()
                            .Border(0.5f)
                            .BorderColor(Colors.Grey.Lighten2)
                            .Padding(6)
                            .Column(column =>
                            {
                                column.Item().Text(label.Title).SemiBold().FontSize(9);
                                column.Item().Text(label.Subtitle).FontSize(7).FontColor(Colors.Grey.Darken1);
                                column.Item().Height(44).Svg(label.Svg).FitArea();
                                column.Item().Text(label.Code).FontSize(7);
                            });
                    }
                });
            });
        }).GeneratePdf();
    }

    public byte[] RenderIdCard(IdCardData card)
    {
        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(new PageSize(240, 150));
                page.Margin(10);
                page.DefaultTextStyle(style => style.FontSize(8));

                page.Content().Border(1).BorderColor(Colors.Teal.Darken2).Padding(10).Row(row =>
                {
                    row.RelativeItem().Column(column =>
                    {
                        column.Item().Text(card.OrganizationName).FontSize(7).FontColor(Colors.Grey.Darken1);
                        column.Item().PaddingTop(2).Text(card.FullName).Bold().FontSize(11);
                        column.Item().PaddingTop(1).Text(card.Role).FontSize(8).FontColor(Colors.Teal.Darken2);
                        column.Item().PaddingTop(1).Text(card.UnitName).FontSize(7);
                        column.Item().PaddingTop(6).Text(card.Code).FontSize(6).FontColor(Colors.Grey.Darken1);
                    });

                    row.ConstantItem(72).Svg(card.Svg).FitArea();
                });
            });
        }).GeneratePdf();
    }
}
