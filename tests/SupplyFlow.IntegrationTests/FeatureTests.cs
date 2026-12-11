using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Infrastructure;
using SupplyFlow.Api.Persistence;
using SupplyFlow.Api.Reporting;
using SupplyFlow.BuildingBlocks.Application.Events;
using SupplyFlow.Modules.Barcode.Domain;
using SupplyFlow.Modules.Barcode.Generation;
using SupplyFlow.Modules.Loans.Domain;
using SupplyFlow.Modules.Loans.Infrastructure;
using ZXing;

namespace SupplyFlow.IntegrationTests;

public class FeatureTests
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    public FeatureTests()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    [Fact]
    public void Qr_And_Code128_Generators_Produce_Svg()
    {
        var generator = new BarcodeImageGenerator();

        var qr = generator.RenderSvg("ITEM-1", BarcodeSymbology.QR);
        var code128 = generator.RenderSvg("ITEM-1", BarcodeSymbology.Code128);

        Assert.StartsWith("<svg", qr);
        Assert.StartsWith("<svg", code128);
        Assert.Contains("<rect", code128);
    }

    [Fact]
    public void Qr_Png_Starts_With_Png_Signature()
    {
        var png = new BarcodeImageGenerator().RenderPng("ITEM-1", BarcodeSymbology.QR);

        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, png.Take(4).ToArray());
    }

    [Fact]
    public void Qr_Png_Can_Be_Read_Back_And_Decoded()
    {
        var generator = new BarcodeImageGenerator();
        var png = generator.RenderPng("ROUND-TRIP-42", BarcodeSymbology.QR);

        using var stream = new MemoryStream(png);
        var image = PngReader.Read(stream);

        Assert.True(image.Width > 0);
        Assert.True(image.Height > 0);
        Assert.Equal(image.Width * image.Height * 4, image.Pixels.Length);

        var result = new BarcodeReaderGeneric().Decode(
            image.Pixels, image.Width, image.Height, RGBLuminanceSource.BitmapFormat.RGBA32);

        Assert.NotNull(result);
        Assert.Equal("ROUND-TRIP-42", result.Text);
    }

    [Fact]
    public void Label_Sheet_And_Id_Card_Are_Pdf()
    {
        var generator = new BarcodeImageGenerator();
        var pdf = new BarcodePdfGenerator();

        var sheet = pdf.RenderLabelSheet(
        [
            new LabelData("ITM-1", "A4 Paper", "Item", generator.RenderSvg("ITM-1", BarcodeSymbology.QR)),
            new LabelData("AST-1", "Laptop", "Asset", generator.RenderSvg("AST-1", BarcodeSymbology.Code128))
        ]);
        var card = pdf.RenderIdCard(new IdCardData(
            "Test User", "Staff", "Head Office", "SupplyFlow",
            "USR-1", generator.RenderSvg("USR-1", BarcodeSymbology.QR)));

        Assert.Equal("%PDF", Encoding.ASCII.GetString(sheet.Take(4).ToArray()));
        Assert.Equal("%PDF", Encoding.ASCII.GetString(card.Take(4).ToArray()));
    }

    [Fact]
    public void Report_Export_Produces_Excel_And_Pdf()
    {
        var table = new ReportTable(
            "Test report",
            ["Name", "Count"],
            [
                new object?[] { "alpha", 1 },
                new object?[] { "beta", 2 }
            ]);

        var excel = ReportExport.ToExcel(table);
        var pdf = ReportExport.ToPdf(table);

        Assert.Equal(new byte[] { 0x50, 0x4B }, excel.Take(2).ToArray()); // XLSX is a zip
        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf.Take(4).ToArray()));
    }

    [Fact]
    public void Outbox_RoundTrips_A_Shared_Event()
    {
        var original = new LoanOverdueEvent(1, 2, 3, 4, "AST-1", DateTime.UtcNow, DateTime.UtcNow);
        var payload = JsonSerializer.Serialize(original, original.GetType(), WebJson);

        var type = ModuleEventCatalog.Resolve(typeof(LoanOverdueEvent).FullName!);
        Assert.NotNull(type);

        var restored = Assert.IsType<LoanOverdueEvent>(JsonSerializer.Deserialize(payload, type!, WebJson));
        Assert.Equal(original.LoanId, restored.LoanId);
        Assert.Equal(original.AssetTag, restored.AssetTag);
        Assert.Equal(original.BorrowerUserId, restored.BorrowerUserId);
    }

    [Fact]
    public async Task Audit_Collector_Records_Generated_Ids_After_Save()
    {
        var collector = new AuditCollector();
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<LoanDbContext>()
            .UseSqlite(connection)
            .Options;

        await using var db = new LoanDbContext(options, tenantContext: null, auditCollector: collector);
        await db.Database.EnsureCreatedAsync();

        var loan = new Loan
        {
            OrganizationId = 1,
            AssetId = 10,
            BorrowerUserId = 2,
            IssuedBy = 2,
            IssuedAt = DateTime.UtcNow,
            DueAt = DateTime.UtcNow.AddDays(7),
            ConditionOut = "Good",
            Status = LoanStatus.Open,
            Note = "audit test",
            CreatedBy = "tester"
        };
        db.Loans.Add(loan);
        await db.SaveChangesAsync();

        var entries = collector.Drain();
        var added = Assert.Single(entries, entry => entry.Action == "Loan.Added");

        Assert.Equal(loan.Id.ToString(), added.EntityId);
        Assert.Contains($"\"Id\":{loan.Id}", added.NewValues);
    }

    [Fact]
    public void Every_Shared_Module_Event_Is_In_The_Catalog()
    {
        var eventTypes = typeof(IModuleEvent).Assembly.GetTypes()
            .Where(t => typeof(IModuleEvent).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);

        Assert.All(eventTypes, t => Assert.True(ModuleEventCatalog.ByName.ContainsKey(t.FullName!)));
    }
}
